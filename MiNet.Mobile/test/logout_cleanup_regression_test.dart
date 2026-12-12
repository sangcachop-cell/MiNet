import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/auth/models/auth_models.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';

class _Realtime extends SignalRService {
  _Realtime(TokenStorage storage) : super(tokenStorage: storage);
  @override
  Future<void> connect() async {}
  @override
  Future<void> disconnect() async {}
}

class _Repository extends AuthRepository {
  _Repository(ApiClient api) : super(apiClient: api);
  String account = 'A';
  int logins = 0;
  final revokedRefreshTokens = <String>[];
  Completer<void>? logoutStarted;
  Completer<void>? logoutRelease;

  @override
  Future<AuthResponse> login({
    required String email,
    required String password,
  }) async {
    account = email;
    logins++;
    return AuthResponse(
      accessToken: 'access-$account-$logins',
      refreshToken: 'refresh-$account-$logins',
      expiresIn: 3600,
      expiresAt: DateTime.now().add(const Duration(hours: 1)),
      user: ApiUserSummary(id: account == 'A' ? 1 : 2, name: account),
    );
  }

  @override
  Future<UserProfile> getMe() async =>
      UserProfile(id: account == 'A' ? 1 : 2, name: account);

  @override
  Future<void> logout({required String refreshToken}) async {
    final started = logoutStarted;
    final release = logoutRelease;
    if (started != null && release != null) {
      started.complete();
      await release.future;
    }
    revokedRefreshTokens.add(refreshToken);
  }
}

void main() {
  late MemoryTokenStorage storage;
  late ApiClient api;
  late _Repository repository;
  late _Realtime realtime;
  late AuthProvider auth;
  setUp(() async {
    storage = MemoryTokenStorage();
    api = ApiClient(tokenStorage: storage);
    repository = _Repository(api);
    realtime = _Realtime(storage);
    auth = AuthProvider(
      repository: repository,
      tokenStorage: storage,
      apiClient: api,
      signalRService: realtime,
    );
    expect(await auth.login('A', 'password'), isTrue);
  });
  tearDown(() async {
    auth.dispose();
    await realtime.dispose();
    api.rawDio.close(force: true);
  });

  test(
    'pending HTTP logout cannot clear a session created after expiry',
    () async {
      final started = Completer<void>();
      final release = Completer<void>();
      repository
        ..logoutStarted = started
        ..logoutRelease = release;

      final signout = auth.logoutAfterCleanup(() async => true);
      await started.future;

      await auth.handleSessionExpired();
      expect(auth.status, AuthStatus.unauthenticated);
      expect(await auth.login('B', 'password'), isTrue);
      final newAccessToken = await storage.readAccessToken();
      final newRefreshToken = await storage.readRefreshToken();

      release.complete();
      expect(await signout, isFalse);

      expect(auth.isAuthenticated, isTrue);
      expect(auth.currentUser!.name, 'B');
      expect(await storage.readAccessToken(), newAccessToken);
      expect(await storage.readRefreshToken(), newRefreshToken);
      expect(repository.revokedRefreshTokens, ['refresh-A-1']);
    },
  );

  for (final nextAccount in ['B', 'A']) {
    test('old cleanup cannot sign out a later $nextAccount session', () async {
      final entered = Completer<void>();
      final release = Completer<bool>();
      final signout = auth.logoutAfterCleanup(() {
        entered.complete();
        return release.future;
      });
      await entered.future;
      await auth.handleSessionExpired();
      expect(await auth.login(nextAccount, 'password'), isTrue);
      final newAccessToken = await storage.readAccessToken();
      release.complete(true);
      expect(
        await signout,
        isFalse,
        reason:
            'The shell must also skip provider resets for the later session',
      );
      expect(auth.isAuthenticated, isTrue);
      expect(auth.currentUser!.name, nextAccount);
      expect(await storage.readAccessToken(), newAccessToken);
      expect(repository.revokedRefreshTokens, isEmpty);
    });
  }

  test(
    'cleanup retries once with the same session and accepts token rotation',
    () async {
      var calls = 0;
      final signedOut = await auth.logoutAfterCleanup(() async {
        expect(auth.isAuthenticated, isTrue);
        calls++;
        if (calls == 1) {
          await storage.saveTokens(
            accessToken: 'rotated-access',
            refreshToken: 'rotated-refresh',
          );
          return false;
        }
        return true;
      });
      expect(signedOut, isTrue);
      expect(calls, 2);
      expect(repository.revokedRefreshTokens, ['rotated-refresh']);
      expect(auth.status, AuthStatus.unauthenticated);
      expect(await storage.readAccessToken(), isNull);
      expect(await storage.readRefreshToken(), isNull);
    },
  );

  test(
    'unconfirmed cleanup retains bounded best effort signout behavior',
    () async {
      var calls = 0;
      expect(
        await auth.logoutAfterCleanup(() async {
          calls++;
          return false;
        }),
        isTrue,
      );
      expect(
        calls,
        2,
        reason:
            'Do not retry without a bound or trap an offline user in signout',
      );
      expect(repository.revokedRefreshTokens, ['refresh-A-1']);
      expect(auth.status, AuthStatus.unauthenticated);
      expect(await storage.readAccessToken(), isNull);
    },
  );
}
