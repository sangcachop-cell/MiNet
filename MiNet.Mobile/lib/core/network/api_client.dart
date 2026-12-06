import 'dart:async';

import 'package:dio/dio.dart';

import '../config/app_config.dart';
import '../storage/token_storage.dart';
import 'api_exception.dart';

typedef SessionExpiredCallback = Future<void> Function();

/// Centralized HTTP client for MiNet API with Bearer injection and
/// single-flight refresh token rotation on 401 responses.
class ApiClient {
  final TokenStorage _tokenStorage;
  final Dio _dio;
  SessionExpiredCallback? onSessionExpired;

  Completer<bool>? _refreshCompleter;
  int _sessionEpoch = 0;

  ApiClient({required this._tokenStorage, Dio? dio, this.onSessionExpired})
    : _dio =
          dio ??
          Dio(
            BaseOptions(
              baseUrl: AppConfig.baseUrl,
              connectTimeout: const Duration(seconds: 15),
              receiveTimeout: const Duration(seconds: 20),
              headers: const {
                'Accept': 'application/json, application/problem+json',
              },
            ),
          ) {
    _dio.interceptors.add(
      InterceptorsWrapper(onRequest: _onRequest, onError: _onError),
    );
  }

  Dio get rawDio => _dio;
  int get sessionEpoch => _sessionEpoch;

  /// Invalidates any in-flight refresh so stale responses cannot overwrite
  /// cleared or newly logged-in session tokens.
  void invalidateSession() {
    _sessionEpoch++;
    _refreshCompleter = null;
  }

  /// Refreshes the active session using the single-flight refresh lock.
  Future<bool> refreshSessionIfNeeded() => _tryRefreshTokens();

  static const _requestSessionKey = '_minetSessionEpoch';

  void updateBaseUrl(String newBaseUrl) {
    final previousBaseUrl = AppConfig.baseUrl;
    AppConfig.setBaseUrl(newBaseUrl);
    if (AppConfig.baseUrl != previousBaseUrl) invalidateSession();
    _dio.options.baseUrl = AppConfig.baseUrl;
  }

  bool _isCurrentRequest(RequestOptions options) =>
      options.extra[_requestSessionKey] == _sessionEpoch;

  static bool _isPublicAuthPath(String path) {
    final normalized = path.toLowerCase();
    return normalized.startsWith('/api/auth/login') ||
        normalized.startsWith('/api/auth/register') ||
        normalized.startsWith('/api/auth/refresh') ||
        normalized.startsWith('/api/auth/github/') ||
        normalized.startsWith('/api/auth/forgot-password') ||
        normalized.startsWith('/api/auth/reset-password') ||
        normalized.startsWith('/api/auth/email/confirmation') ||
        normalized.startsWith('/api/auth/confirm-email');
  }

  static bool _shouldSkipAutoRefresh(String path) {
    return _isPublicAuthPath(path) ||
        path.toLowerCase().startsWith('/api/auth/logout');
  }

  static String? _extractBearerToken(Map<String, dynamic> headers) {
    for (final entry in headers.entries) {
      if (entry.key.toLowerCase() == 'authorization') {
        final raw = entry.value?.toString().trim();
        if (raw != null &&
            raw.length > 7 &&
            raw.substring(0, 7).toLowerCase() == 'bearer ') {
          final token = raw.substring(7).trim();
          return token.isEmpty ? null : token;
        }
      }
    }
    return null;
  }

  Future<void> _onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    options.extra.putIfAbsent(_requestSessionKey, () => _sessionEpoch);
    if (!_isCurrentRequest(options)) {
      handler.reject(
        DioException(
          requestOptions: options,
          type: DioExceptionType.cancel,
          error:
              'The authentication session changed before sending the request.',
        ),
      );
      return;
    }
    options.baseUrl = AppConfig.baseUrl;
    if (!_isPublicAuthPath(options.path)) {
      final token = await _tokenStorage.readAccessToken();
      if (!_isCurrentRequest(options)) {
        handler.reject(
          DioException(
            requestOptions: options,
            type: DioExceptionType.cancel,
            error: 'The authentication session changed before sending the request.',
          ),
        );
        return;
      }
      if (token != null && token.isNotEmpty) {
        options.headers['Authorization'] = 'Bearer $token';
      }
    }
    handler.next(options);
  }

  Future<void> _onError(
    DioException err,
    ErrorInterceptorHandler handler,
  ) async {
    final statusCode = err.response?.statusCode;
    final requestOptions = err.requestOptions;
    final alreadyRetried = requestOptions.extra['_retried'] == true;

    if (statusCode == 401 &&
        !alreadyRetried &&
        _isCurrentRequest(requestOptions) &&
        !_shouldSkipAutoRefresh(requestOptions.path)) {
      final failedToken = _extractBearerToken(requestOptions.headers);
      final currentStoredToken = await _tokenStorage.readAccessToken();
      if (!_isCurrentRequest(requestOptions)) return handler.next(err);

      String? retryToken;
      if (currentStoredToken != null &&
          currentStoredToken.isNotEmpty &&
          currentStoredToken != failedToken) {
        // Another concurrent request already rotated the tokens while this request was in flight.
        retryToken = currentStoredToken;
      } else {
        final refreshed = await _tryRefreshTokens();
        if (refreshed) {
          final newToken = await _tokenStorage.readAccessToken();
          if (newToken != null && newToken.isNotEmpty) {
            retryToken = newToken;
          }
        }
      }

      if (!_isCurrentRequest(requestOptions)) return handler.next(err);
      if (retryToken != null) {
        requestOptions.extra['_retried'] = true;
        requestOptions.headers['Authorization'] = 'Bearer $retryToken';
        if (requestOptions.data is FormData) {
          requestOptions.data = (requestOptions.data as FormData).clone();
        }
        try {
          final response = await _dio.fetch<dynamic>(requestOptions);
          return handler.resolve(response);
        } on DioException catch (retryErr) {
          return handler.next(retryErr);
        }
      }
    }

    handler.next(err);
  }

  /// Single-flight refresh: concurrent 401s share one POST /api/auth/refresh call
  /// so rotated refresh tokens are never replayed (which would trigger server reuse revocation).
  Future<bool> _tryRefreshTokens() async {
    if (_refreshCompleter != null) {
      return _refreshCompleter!.future;
    }

    final completer = Completer<bool>();
    _refreshCompleter = completer;
    final epochAtStart = _sessionEpoch;
    final refreshBaseUrl = AppConfig.baseUrl;
    Dio? refreshDio;

    try {
      final refreshToken = await _tokenStorage.readRefreshToken();
      if (epochAtStart != _sessionEpoch) {
        completer.complete(false);
        return false;
      }
      if (refreshToken == null || refreshToken.isEmpty) {
        if (epochAtStart == _sessionEpoch) {
          await _handleExpired();
        }
        completer.complete(false);
        return false;
      }

      refreshDio = Dio(
        BaseOptions(
          baseUrl: refreshBaseUrl,
          connectTimeout: const Duration(seconds: 15),
          receiveTimeout: const Duration(seconds: 15),
          headers: const {
            'Content-Type': 'application/json',
            'Accept': 'application/json, application/problem+json',
          },
        ),
      );

      final resp = await refreshDio.post<Map<String, dynamic>>(
        '/api/auth/refresh',
        data: {'refreshToken': refreshToken},
      );

      if (epochAtStart != _sessionEpoch) {
        completer.complete(false);
        return false;
      }

      final data = resp.data;
      final newAccess = data?['accessToken']?.toString();
      final newRefresh = data?['refreshToken']?.toString();

      if (newAccess != null &&
          newAccess.isNotEmpty &&
          newRefresh != null &&
          newRefresh.isNotEmpty) {
        await _tokenStorage.saveTokens(
          accessToken: newAccess,
          refreshToken: newRefresh,
        );
        completer.complete(true);
        return true;
      }

      if (epochAtStart == _sessionEpoch) {
        await _handleExpired();
      }
      completer.complete(false);
      return false;
    } on DioException catch (e) {
      final code = e.response?.statusCode;
      if ((code == 401 || code == 403) && epochAtStart == _sessionEpoch) {
        await _handleExpired();
      }
      if (!completer.isCompleted) {
        completer.complete(false);
      }
      return false;
    } catch (_) {
      // Transient or unexpected non-auth failure: keep stored tokens intact.
      if (!completer.isCompleted) {
        completer.complete(false);
      }
      return false;
    } finally {
      refreshDio?.close();
      if (identical(_refreshCompleter, completer)) {
        _refreshCompleter = null;
      }
    }
  }

  Future<void> _handleExpired() async {
    await _tokenStorage.clearTokens();
    if (onSessionExpired != null) {
      await onSessionExpired!();
    }
  }

  Future<T> get<T>(String path, {Map<String, dynamic>? queryParameters}) async {
    try {
      final resp = await _dio.get<T>(path, queryParameters: queryParameters);
      return resp.data as T;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<T> post<T>(
    String path, {
    Object? data,
    Map<String, dynamic>? queryParameters,
    Options? options,
  }) async {
    try {
      final resp = await _dio.post<T>(
        path,
        data: data,
        queryParameters: queryParameters,
        options: options,
      );
      return resp.data as T;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<void> postVoid(
    String path, {
    Object? data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      await _dio.post<void>(path, data: data, queryParameters: queryParameters);
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<T> put<T>(
    String path, {
    Object? data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      final resp = await _dio.put<T>(
        path,
        data: data,
        queryParameters: queryParameters,
      );
      return resp.data as T;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<T> deleteJson<T>(String path) async {
    try {
      final response = await _dio.delete<T>(path);
      return response.data as T;
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }

  Future<void> delete(
    String path, {
    Object? data,
    Map<String, dynamic>? queryParameters,
  }) async {
    try {
      await _dio.delete<void>(
        path,
        data: data,
        queryParameters: queryParameters,
      );
    } on DioException catch (e) {
      throw ApiException.fromDio(e);
    }
  }
}
