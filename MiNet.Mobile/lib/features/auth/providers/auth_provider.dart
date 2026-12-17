import 'dart:convert';

import 'package:flutter/foundation.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/realtime/signalr_service.dart';
import '../../../core/storage/token_storage.dart';
import '../../../core/utils/pkce_helper.dart';
import '../models/auth_models.dart';
import '../services/auth_repository.dart';

enum AuthStatus { initializing, unauthenticated, authenticated }

class AuthProvider extends ChangeNotifier {
  final AuthRepository _repository;
  final TokenStorage _tokenStorage;
  final ApiClient _apiClient;
  final SignalRService _signalRService;

  AuthStatus _status = AuthStatus.initializing;
  UserProfile? _currentUser;
  bool _isBusy = false;
  bool _isLoggingOut = false;
  bool _disposed = false;
  String? _errorMessage;
  PkcePair? _pendingPkce;
  DateTime? _pendingPkceExpiresAt;

  AuthProvider({
    required this._repository,
    required this._tokenStorage,
    required this._apiClient,
    required this._signalRService,
  });

  AuthStatus get status => _status;
  UserProfile? get currentUser => _currentUser;
  bool get isBusy => _isBusy;
  String? get errorMessage => _errorMessage;
  bool get isAuthenticated => _status == AuthStatus.authenticated;

  void _safeNotify() {
    if (!_disposed) {
      notifyListeners();
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _apiClient.onSessionExpired = null;
    super.dispose();
  }

  static bool _isJwtExpired(String token) {
    final parts = token.split('.');
    if (parts.length != 3) return false;
    try {
      final normalized = base64Url.normalize(parts[1]);
      final payloadBytes = base64Url.decode(normalized);
      final payload = jsonDecode(utf8.decode(payloadBytes));
      if (payload is! Map) return false;
      final expRaw = payload['exp'];
      final int? expSeconds = switch (expRaw) {
        int v => v,
        num v => v.toInt(),
        String v => int.tryParse(v),
        _ => null,
      };
      if (expSeconds == null) return false;
      final expiry = DateTime.fromMillisecondsSinceEpoch(
        expSeconds * 1000,
        isUtc: true,
      );
      final threshold = DateTime.now().toUtc().add(const Duration(seconds: 30));
      return !expiry.isAfter(threshold);
    } catch (_) {
      return false;
    }
  }

  static String? validateServerUrl(String? raw) {
    final value = (raw ?? '').trim();
    if (value.isEmpty) {
      return 'Enter a server URL.';
    }
    final normalized = value.replaceFirst(RegExp(r'/+$'), '');
    final parsed = Uri.tryParse(normalized);
    if (parsed == null ||
        (parsed.scheme != 'http' && parsed.scheme != 'https') ||
        parsed.host.isEmpty) {
      return 'Enter a valid http:// or https:// URL.';
    }
    if (kReleaseMode && parsed.scheme == 'http') {
      final host = parsed.host.toLowerCase();
      final isLoopback = host == 'localhost' ||
          host == '127.0.0.1' ||
          host == '::1' ||
          host == '10.0.2.2';
      if (!isLoopback) {
        return 'Release builds require https:// for remote servers.';
      }
    }
    return null;
  }

  Future<void> initialize() async {
    if (_status != AuthStatus.initializing) {
      _status = AuthStatus.initializing;
      _errorMessage = null;
      _safeNotify();
    }

    _apiClient.onSessionExpired = handleSessionExpired;

    String? accessToken;
    try {
      final savedBaseUrl = await _tokenStorage.readBaseUrl();
      if (savedBaseUrl != null && savedBaseUrl.trim().isNotEmpty) {
        _apiClient.updateBaseUrl(savedBaseUrl);
      }

      accessToken = await _tokenStorage.readAccessToken();
      if (accessToken == null || accessToken.isEmpty) {
        final refreshToken = await _tokenStorage.readRefreshToken();
        if (refreshToken != null && refreshToken.isNotEmpty) {
          final refreshed = await _apiClient.refreshSessionIfNeeded();
          if (refreshed) {
            accessToken = await _tokenStorage.readAccessToken();
          }
        }
      }
    } catch (e) {
      debugPrint('Auth storage initialization failed: $e');
      accessToken = null;
    }

    if (accessToken == null || accessToken.isEmpty) {
      if (_status == AuthStatus.authenticated) return;
      _currentUser = null;
      _status = AuthStatus.unauthenticated;
      _safeNotify();
      return;
    }

    try {
      final profile = await _repository.getMe();
      _currentUser = profile;
      _errorMessage = null;
      _status = AuthStatus.authenticated;
      _safeNotify();
      await _connectSignalRBestEffort();
    } on ApiException catch (e) {
      if (e.statusCode == 401 || e.statusCode == 403) {
        try {
          await _tokenStorage.clearTokens();
        } catch (clearError) {
          debugPrint('Token cleanup failed: $clearError');
        }
      }
      if (_status == AuthStatus.authenticated) return;
      _currentUser = null;
      _status = AuthStatus.unauthenticated;
      if (e.statusCode != 401) {
        _errorMessage = e.message;
      }
      _safeNotify();
    } catch (_) {
      if (_status == AuthStatus.authenticated) return;
      _currentUser = null;
      _status = AuthStatus.unauthenticated;
      _safeNotify();
    }
  }

  Future<void> handleSessionExpired() async {
    final wasAuthenticated = _status == AuthStatus.authenticated;
    _apiClient.invalidateSession();
    final cleanupEpoch = _apiClient.sessionEpoch;
    await _disconnectSignalRBestEffort();
    if (_apiClient.sessionEpoch != cleanupEpoch) return;
    await _tokenStorage.clearTokens();
    if (_apiClient.sessionEpoch != cleanupEpoch) return;
    if (wasAuthenticated) {
      _pendingPkce = null;
      _pendingPkceExpiresAt = null;
      await _tokenStorage.clearPendingPkce();
      if (_apiClient.sessionEpoch != cleanupEpoch) return;
    }
    _currentUser = null;
    _isBusy = false;
    _status = AuthStatus.unauthenticated;
    if (wasAuthenticated && !_isLoggingOut) {
      _errorMessage = 'Your session expired. Sign in again to continue.';
    }
    _safeNotify();
  }

  Future<bool> login(String email, String password) async {
    if (_isBusy) return false;
    _isBusy = true;
    _errorMessage = null;
    _safeNotify();

    try {
      final auth = await _repository.login(email: email, password: password);
      await _completeAuthSession(auth);
      return true;
    } on ApiException catch (e) {
      _errorMessage = e.message;
      _isBusy = false;
      _safeNotify();
      return false;
    } catch (_) {
      _errorMessage = 'Unable to sign in right now. Try again.';
      _isBusy = false;
      _safeNotify();
      return false;
    }
  }

  Future<bool> register({
    required String firstName,
    required String lastName,
    required String email,
    required String password,
  }) async {
    if (_isBusy) return false;
    _isBusy = true;
    _errorMessage = null;
    _safeNotify();

    try {
      final auth = await _repository.register(
        firstName: firstName,
        lastName: lastName,
        email: email,
        password: password,
      );
      await _completeAuthSession(auth);
      return true;
    } on ApiException catch (e) {
      _errorMessage = e.message;
      _isBusy = false;
      _safeNotify();
      return false;
    } catch (_) {
      _errorMessage = 'Unable to create your account right now. Try again.';
      _isBusy = false;
      _safeNotify();
      return false;
    }
  }

  /// Keeps device cleanup bound to the session that requested sign-out.
  /// A later login must not be logged out by an older cleanup completion.
  Future<bool> logoutAfterCleanup(Future<bool> Function() cleanup) async {
    if (!isAuthenticated || _isLoggingOut) return false;
    final session = _apiClient.sessionEpoch;
    var confirmed = await cleanup();
    if (session != _apiClient.sessionEpoch || !isAuthenticated) return false;
    if (!confirmed) {
      confirmed = await cleanup();
      if (session != _apiClient.sessionEpoch || !isAuthenticated) return false;
    }
    if (!confirmed) {
      debugPrint('Push device cleanup could not be confirmed before sign-out.');
    }
    return _logoutForSession(session);
  }

  Future<void> logout() async {
    await _logoutForSession(_apiClient.sessionEpoch);
  }

  Future<String> forgotPassword(String email) =>
      _repository.forgotPassword(email: email);

  Future<void> resetPassword({
    required String email,
    required String token,
    required String newPassword,
    required String confirmPassword,
  }) => _repository.resetPassword(
    email: email,
    token: token,
    newPassword: newPassword,
    confirmPassword: confirmPassword,
  );

  Future<String> requestEmailConfirmation(String email) =>
      _repository.requestEmailConfirmation(email: email);

  Future<void> confirmEmail({required int userId, required String token}) =>
      _repository.confirmEmail(userId: userId, token: token);

  Future<void> logoutAll() async {
    await _repository.logoutAll();
    await completeAccountDeleted();
  }

  /// Clears local auth state after server-side session revocation or account deletion.
  Future<void> completeAccountDeleted() async {
    _isLoggingOut = true;
    try {
      await handleSessionExpired();
    } finally {
      _isLoggingOut = false;
    }
  }

  Future<bool> _logoutForSession(int session) async {
    if (_isLoggingOut ||
        session != _apiClient.sessionEpoch ||
        !isAuthenticated) {
      return false;
    }
    _isLoggingOut = true;
    _isBusy = true;
    _errorMessage = null;
    _safeNotify();
    var signedOut = false;

    try {
      var refreshToken = await _tokenStorage.readRefreshToken();
      if (session != _apiClient.sessionEpoch || !isAuthenticated) return false;
      if (refreshToken != null && refreshToken.isNotEmpty) {
        final accessToken = await _tokenStorage.readAccessToken();
        if (session != _apiClient.sessionEpoch || !isAuthenticated) {
          return false;
        }
        if (accessToken == null ||
            accessToken.isEmpty ||
            _isJwtExpired(accessToken)) {
          try {
            await _apiClient.refreshSessionIfNeeded();
          } catch (e) {
            debugPrint('Pre-logout token refresh failed: $e');
          }
          if (session != _apiClient.sessionEpoch || !isAuthenticated) {
            return false;
          }
          refreshToken = await _tokenStorage.readRefreshToken();
          if (session != _apiClient.sessionEpoch || !isAuthenticated) {
            return false;
          }
        }
      }

      if (refreshToken != null && refreshToken.isNotEmpty) {
        try {
          await _repository.logout(refreshToken: refreshToken);
        } catch (e) {
          debugPrint('Best-effort server logout failed: $e');
        }
        if (session != _apiClient.sessionEpoch || !isAuthenticated) {
          return false;
        }
      }
    } finally {
      if (session == _apiClient.sessionEpoch) {
        _apiClient.invalidateSession();
        final cleanupEpoch = _apiClient.sessionEpoch;
        try {
          await _tokenStorage.clearTokens();
          if (cleanupEpoch == _apiClient.sessionEpoch) {
            await _tokenStorage.clearPendingPkce();
          }
          if (cleanupEpoch == _apiClient.sessionEpoch) {
            await _disconnectSignalRBestEffort();
          }
          if (cleanupEpoch == _apiClient.sessionEpoch) {
            _currentUser = null;
            _pendingPkce = null;
            _pendingPkceExpiresAt = null;
            _errorMessage = null;
            _status = AuthStatus.unauthenticated;
            _isBusy = false;
            signedOut = true;
            _safeNotify();
          }
        } finally {
          _isLoggingOut = false;
        }
      } else {
        // An expiry or a newer login owns the session now; only release this
        // operation's lock and leave the newer authentication state untouched.
        _isLoggingOut = false;
      }
    }
    return signedOut;
  }

  void applyProfile(UserProfile profile) {
    if (_status != AuthStatus.authenticated || _currentUser?.id != profile.id) {
      return;
    }
    _currentUser = profile;
    _safeNotify();
  }

  Future<void> refreshProfile() async {
    if (_status != AuthStatus.authenticated) return;
    final userId = _currentUser?.id;
    try {
      final profile = await _repository.getMe();
      if (_status != AuthStatus.authenticated || _currentUser?.id != userId) {
        return;
      }
      _currentUser = profile;
      _safeNotify();
    } on ApiException catch (e) {
      debugPrint('Profile refresh failed: ${e.message}');
    } catch (e) {
      debugPrint('Profile refresh failed: $e');
    }
  }

  Future<Uri> beginGitHubSignIn() async {
    _errorMessage = null;
    final pkce = PkceHelper.generate();
    final expiresAt = DateTime.now().add(const Duration(minutes: 10));
    _pendingPkce = pkce;
    _pendingPkceExpiresAt = expiresAt;
    await _tokenStorage.savePendingPkce(
      verifier: pkce.codeVerifier,
      state: pkce.state,
      expiresAt: expiresAt,
    );
    _safeNotify();
    return _repository.buildGitHubOAuthStartUri(pkce);
  }

  Future<void> cancelPendingGitHubSignIn() async {
    _pendingPkce = null;
    _pendingPkceExpiresAt = null;
    await _tokenStorage.clearPendingPkce();
  }

  Future<bool> handleOAuthCallbackUri(Uri uri) async {
    if (uri.scheme != 'minet' ||
        uri.host != 'auth' ||
        uri.path != '/callback') {
      return false;
    }

    if (_status == AuthStatus.authenticated) {
      return false;
    }

    String? verifier;
    String? expectedState;

    final inMemory = _pendingPkce;
    if (inMemory != null) {
      final inMemoryExpiry = _pendingPkceExpiresAt;
      if (inMemoryExpiry != null && inMemoryExpiry.isBefore(DateTime.now())) {
        _pendingPkce = null;
        _pendingPkceExpiresAt = null;
        await _tokenStorage.clearPendingPkce();
      } else {
        verifier = inMemory.codeVerifier;
        expectedState = inMemory.state;
      }
    } else {
      final persisted = await _tokenStorage.readPendingPkce();
      if (persisted != null) {
        if (persisted.expiresAt.isBefore(DateTime.now())) {
          await _tokenStorage.clearPendingPkce();
        } else {
          verifier = persisted.verifier;
          expectedState = persisted.state;
        }
      }
    }

    final state = uri.queryParameters['state'];
    if (verifier == null ||
        expectedState == null ||
        state == null ||
        state != expectedState) {
      // Ignore unsolicited or mismatched-state callbacks without clearing pending PKCE.
      return false;
    }

    _pendingPkce = null;
    _pendingPkceExpiresAt = null;
    await _tokenStorage.clearPendingPkce();

    final error = uri.queryParameters['error'];
    if (error != null && error.isNotEmpty) {
      _errorMessage = _mapOAuthError(error);
      _safeNotify();
      return false;
    }

    final code = uri.queryParameters['code']?.trim();
    if (code == null || code.isEmpty) {
      _errorMessage = 'GitHub sign-in did not return an authorization code.';
      _safeNotify();
      return false;
    }

    _isBusy = true;
    _errorMessage = null;
    _safeNotify();

    try {
      final auth = await _repository.exchangeGitHubCode(
        code: code,
        codeVerifier: verifier,
        state: state,
      );
      await _completeAuthSession(auth);
      return true;
    } on ApiException catch (e) {
      _errorMessage = e.message;
      _isBusy = false;
      _safeNotify();
      return false;
    } catch (_) {
      _errorMessage = 'Unable to complete GitHub sign-in. Try again.';
      _isBusy = false;
      _safeNotify();
      return false;
    }
  }

  Future<void> updateServerUrl(String url) async {
    final validationError = validateServerUrl(url);
    if (validationError != null) {
      throw FormatException(validationError);
    }

    final normalized = AppConfig.normalizeBaseUrl(
      url.trim().replaceFirst(RegExp(r'/+$'), ''),
    );
    final changed = normalized != AppConfig.baseUrl;
    await _tokenStorage.saveBaseUrl(normalized);
    _apiClient.updateBaseUrl(normalized);
    if (changed) {
      _apiClient.invalidateSession();
      _pendingPkce = null;
      _pendingPkceExpiresAt = null;
      await _tokenStorage.clearTokens();
      await _tokenStorage.clearPendingPkce();
    }
    _errorMessage = null;
    _safeNotify();
  }

  void clearError() {
    if (_errorMessage != null) {
      _errorMessage = null;
      _safeNotify();
    }
  }

  Future<void> _completeAuthSession(AuthResponse auth) async {
    _apiClient.invalidateSession();
    await _tokenStorage.saveTokens(
      accessToken: auth.accessToken,
      refreshToken: auth.refreshToken,
    );

    try {
      _currentUser = await _repository.getMe();
    } on ApiException catch (e) {
      if (e.statusCode == 401 || e.statusCode == 403) {
        await _tokenStorage.clearTokens();
        rethrow;
      }
      _currentUser = UserProfile.fromSummary(auth.user);
    } catch (_) {
      _currentUser = UserProfile.fromSummary(auth.user);
    }

    _status = AuthStatus.authenticated;
    _errorMessage = null;
    _isBusy = false;
    _safeNotify();

    await _connectSignalRBestEffort();
  }

  Future<void> _connectSignalRBestEffort() async {
    try {
      await _signalRService.connect();
    } catch (e) {
      debugPrint('Best-effort SignalR connect failed: $e');
    }
  }

  Future<void> _disconnectSignalRBestEffort() async {
    try {
      await _signalRService.disconnect();
    } catch (e) {
      debugPrint('Best-effort SignalR disconnect failed: $e');
    }
  }

  static String _mapOAuthError(String code) {
    return switch (code) {
      'access_denied' => 'GitHub sign-in was canceled.',
      'verified_email_required' =>
        'Your GitHub account needs a verified primary email address.',
      'account_unavailable' =>
        'This account is currently locked or unavailable.',
      'account_link_required' =>
        'Sign in with email and password first, then link GitHub in settings.',
      'missing_github_login' =>
        'Could not read your GitHub username. Try again.',
      'registration_failed' =>
        'Unable to create your MiNet account from GitHub.',
      _ => 'GitHub sign-in failed. Try again.',
    };
  }
}
