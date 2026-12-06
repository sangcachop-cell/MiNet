import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';

class _StubAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions options) handler;

  _StubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (requestStream != null) {
      await for (final _ in requestStream) {}
    }
    return handler(options);
  }

  @override
  void close({bool force = false}) {}
}

class _ThrowingTokenStorage implements TokenStorage {
  final bool throwOnBaseUrl;
  final bool throwOnAccessToken;
  final bool throwOnRefreshToken;

  _ThrowingTokenStorage({
    this.throwOnBaseUrl = true,
    this.throwOnAccessToken = true,
    this.throwOnRefreshToken = true,
  });

  Never _fail() => throw Exception('Keystore unavailable');

  @override
  Future<String?> readBaseUrl() async {
    if (throwOnBaseUrl) _fail();
    return null;
  }

  @override
  Future<String?> readAccessToken() async {
    if (throwOnAccessToken) _fail();
    return null;
  }

  @override
  Future<String?> readRefreshToken() async {
    if (throwOnRefreshToken) _fail();
    return null;
  }

  @override
  Future<void> saveTokens({
    required String accessToken,
    required String refreshToken,
  }) async =>
      _fail();

  @override
  Future<void> clearTokens() async => _fail();

  @override
  Future<int> nextDeviceRegistrationSequence() async => _fail();

  @override
  Future<void> saveBaseUrl(String url) async => _fail();

  @override
  Future<String?> readThemeMode() async => _fail();

  @override
  Future<void> saveThemeMode(String? mode) async => _fail();

  @override
  Future<void> savePendingPkce({
    required String verifier,
    required String state,
    required DateTime expiresAt,
  }) async =>
      _fail();

  @override
  Future<({String verifier, String state, DateTime expiresAt})?>
      readPendingPkce() async => _fail();

  @override
  Future<void> clearPendingPkce() async => _fail();
}

void main() {
  group('MemoryTokenStorage PKCE persistence', () {
    test('persists, reads, and clears pending PKCE state', () async {
      final storage = MemoryTokenStorage();
      final expiresAt = DateTime(2026, 11, 30, 12, 30);

      expect(await storage.readPendingPkce(), isNull);
      await storage.savePendingPkce(
        verifier: 'verifier-123',
        state: 'state-456',
        expiresAt: expiresAt,
      );

      final loaded = await storage.readPendingPkce();
      expect(loaded, isNotNull);
      expect(loaded!.verifier, 'verifier-123');
      expect(loaded.state, 'state-456');
      expect(loaded.expiresAt, expiresAt);

      await storage.clearPendingPkce();
      expect(await storage.readPendingPkce(), isNull);
    });
  });

  group('MemoryTokenStorage device registration fencing', () {
    test('keeps sequence monotonic across token clear and concurrent calls', () async {
      final storage = MemoryTokenStorage();
      expect(await storage.nextDeviceRegistrationSequence(), 1);
      await storage.saveTokens(accessToken: 'access-A', refreshToken: 'refresh-A');
      await storage.clearTokens();

      final sequences = await Future.wait(
        List.generate(16, (_) => storage.nextDeviceRegistrationSequence()),
      );
      expect(sequences.toSet(), hasLength(16));
      expect(sequences.toSet(), unorderedEquals(List.generate(16, (i) => i + 2)));
      expect(await storage.nextDeviceRegistrationSequence(), 18);
    });
  });

  group('ApiClient retry & FormData safety', () {
    test('retries finalized FormData with newer stored token after staggered 401',
        () async {
      final storage = MemoryTokenStorage();
      await storage.saveTokens(
        accessToken: 'old-token',
        refreshToken: 'rt-1',
      );

      var attempts = 0;
      final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5223'));
      dio.httpClientAdapter = _StubAdapter((options) async {
        attempts++;
        final authHeader = options.headers['Authorization']?.toString();
        if (attempts == 1) {
          expect(authHeader, 'Bearer old-token');
          // Simulate another concurrent request already rotating stored tokens
          await storage.saveTokens(
            accessToken: 'rotated-token',
            refreshToken: 'rt-2',
          );
          return ResponseBody.fromString(
            jsonEncode({'title': 'Unauthorized', 'status': 401}),
            401,
            headers: {
              Headers.contentTypeHeader: ['application/problem+json'],
            },
          );
        }

        expect(authHeader, 'Bearer rotated-token');
        return ResponseBody.fromString(
          jsonEncode({'url': '/images/posts/ok.png'}),
          200,
          headers: {
            Headers.contentTypeHeader: ['application/json'],
          },
        );
      });

      final apiClient = ApiClient(tokenStorage: storage, dio: dio);
      final form = FormData.fromMap({
        'content': 'Hello with attachment',
        'image': MultipartFile.fromBytes(
          [137, 80, 78, 71],
          filename: 'pixel.png',
        ),
      });

      final res = await apiClient.post<Map<String, dynamic>>(
        '/api/posts',
        data: form,
      );
      expect(attempts, 2);
      expect(res['url'], '/images/posts/ok.png');
    });
  });

  group('AuthProvider OAuth callback state verification', () {
    test('ignores unsolicited error callbacks and validates state strictly',
        () async {
      final storage = MemoryTokenStorage();
      final apiClient = ApiClient(tokenStorage: storage);
      final signalR = SignalRService(
        tokenStorage: storage,
        onTokenRefresh: apiClient.refreshSessionIfNeeded,
      );
      final authProvider = AuthProvider(
        repository: AuthRepository(apiClient: apiClient),
        tokenStorage: storage,
        apiClient: apiClient,
        signalRService: signalR,
      );

      addTearDown(() async {
        authProvider.dispose();
        await signalR.dispose();
      });

      // Unsolicited error callback before any sign-in started is ignored
      final ignored = await authProvider.handleOAuthCallbackUri(
        Uri.parse('minet://auth/callback?error=access_denied'),
      );
      expect(ignored, isFalse);
      expect(authProvider.errorMessage, isNull);

      // Start GitHub OAuth flow -> persists PKCE state
      final startUri = await authProvider.beginGitHubSignIn();
      final expectedState = startUri.queryParameters['state'];
      expect(expectedState, isNotNull);
      expect(await storage.readPendingPkce(), isNotNull);

      // Mismatched state on error must NOT clear pending PKCE or show error
      final wrongState = await authProvider.handleOAuthCallbackUri(
        Uri.parse('minet://auth/callback?error=access_denied&state=forged'),
      );
      expect(wrongState, isFalse);
      expect(authProvider.errorMessage, isNull);
      expect(await storage.readPendingPkce(), isNotNull);

      // Matching state on error consumes pending PKCE and surfaces mapped message
      final validError = await authProvider.handleOAuthCallbackUri(
        Uri.parse(
          'minet://auth/callback?error=access_denied&state=$expectedState',
        ),
      );
      expect(validError, isFalse);
      expect(authProvider.errorMessage, 'GitHub sign-in was canceled.');
      expect(await storage.readPendingPkce(), isNull);
    });
  });

  group('AuthProvider initialize storage fault tolerance', () {
    test(
        'falls back to unauthenticated when readBaseUrl and readAccessToken throw',
        () async {
      final storage = _ThrowingTokenStorage();
      final apiClient = ApiClient(tokenStorage: storage);
      final signalR = SignalRService(
        tokenStorage: storage,
        onTokenRefresh: apiClient.refreshSessionIfNeeded,
      );
      final authProvider = AuthProvider(
        repository: AuthRepository(apiClient: apiClient),
        tokenStorage: storage,
        apiClient: apiClient,
        signalRService: signalR,
      );

      addTearDown(() async {
        authProvider.dispose();
        await signalR.dispose();
      });

      await authProvider.initialize();

      expect(authProvider.status, AuthStatus.unauthenticated);
      expect(authProvider.currentUser, isNull);
      expect(authProvider.errorMessage, isNull);
    });

    test('falls back to unauthenticated when readAccessToken throws alone',
        () async {
      final storage = _ThrowingTokenStorage(
        throwOnBaseUrl: false,
        throwOnAccessToken: true,
        throwOnRefreshToken: false,
      );
      final apiClient = ApiClient(tokenStorage: storage);
      final signalR = SignalRService(
        tokenStorage: storage,
        onTokenRefresh: apiClient.refreshSessionIfNeeded,
      );
      final authProvider = AuthProvider(
        repository: AuthRepository(apiClient: apiClient),
        tokenStorage: storage,
        apiClient: apiClient,
        signalRService: signalR,
      );

      addTearDown(() async {
        authProvider.dispose();
        await signalR.dispose();
      });

      await authProvider.initialize();

      expect(authProvider.status, AuthStatus.unauthenticated);
      expect(authProvider.currentUser, isNull);
      expect(authProvider.errorMessage, isNull);
    });
  });
}
