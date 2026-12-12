import 'dart:async';

import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_exception.dart';
import 'package:minet_mobile/core/realtime/push_notification_service.dart';

class _Messaging extends Fake implements FirebaseMessaging {
  final tokens = StreamController<String>.broadcast(sync: true);
  String nextToken = 'token-1';
  final initialBurst = <String>[];
  Completer<void>? registerRelease;

  @override
  Stream<String> get onRegistered => tokens.stream;

  @override
  Future<NotificationSettings> requestPermission({
    bool alert = true,
    bool announcement = false,
    bool badge = true,
    bool carPlay = false,
    bool criticalAlert = false,
    bool provisional = false,
    bool sound = true,
    bool providesAppNotificationSettings = false,
  }) async => const NotificationSettings(
    alert: AppleNotificationSetting.enabled,
    announcement: AppleNotificationSetting.disabled,
    authorizationStatus: AuthorizationStatus.authorized,
    badge: AppleNotificationSetting.enabled,
    carPlay: AppleNotificationSetting.disabled,
    criticalAlert: AppleNotificationSetting.disabled,
    lockScreen: AppleNotificationSetting.enabled,
    notificationCenter: AppleNotificationSetting.enabled,
    showPreviews: AppleShowPreviewSetting.always,
    sound: AppleNotificationSetting.enabled,
    timeSensitive: AppleNotificationSetting.enabled,
    providesAppNotificationSettings: AppleNotificationSetting.disabled,
  );

  @override
  Future<void> register({
    String? vapidKey,
    String? serviceWorkerScriptPath,
  }) async {
    tokens.add(nextToken);
    for (final token in initialBurst) {
      tokens.add(token);
    }
    await registerRelease?.future;
  }
}

class _Service extends PushNotificationService {
  _Service({
    required super.registerToken,
    required super.unregisterToken,
    required super.messaging,
  });

  // Only Firebase/platform availability is substituted; lifecycle code is real.
  @override
  Future<bool> initialize() async => true;
}

class _Registration {
  final String token;
  final String account;
  final commit = Completer<void>();
  final response = Completer<void>();
  _Registration(this.token, this.account);
}

class _Server {
  String account = 'A';
  final owners = <String, String>{};
  final calls = <_Registration>[];
  final cleanup = <({String account, String token})>[];
  String? heldToken;
  bool failHeldResponse = false;
  Completer<void>? entered;
  final cleanupFailures = <String, int>{};
  Completer<void>? cleanupEntered;
  Completer<void>? cleanupRelease;

  Future<void> register(String token, String _, String? deviceName) async {
    final call = _Registration(token, account);
    calls.add(call);
    if (heldToken == token) {
      entered?.complete();
      await call.commit.future;
      owners[token] = call.account;
      await call.response.future;
      if (failHeldResponse) throw StateError('Response lost after commit');
    } else {
      owners[token] = call.account;
    }
  }

  Future<void> unregister(String token) async {
    final cleanupAccount = account;
    cleanup.add((account: cleanupAccount, token: token));
    final entered = cleanupEntered;
    if (entered != null && !entered.isCompleted) entered.complete();
    await cleanupRelease?.future;
    final failures = cleanupFailures[token] ?? 0;
    if (failures > 0) {
      cleanupFailures[token] = failures - 1;
      throw StateError('Temporary cleanup failure');
    }
    if (owners[token] == cleanupAccount) owners.remove(token);
  }

  void releaseCommit() => calls.last.commit.complete();
  void releaseResponse() => calls.last.response.complete();
}

Future<void> _flush() async {
  for (var i = 0; i < 20; i++) {
    await Future<void>.delayed(Duration.zero);
  }
}

void main() {
  test(
    'initial token and early rotations keep event order before SDK completion',
    () async {
      final messaging = _Messaging()
        ..initialBurst.addAll(['token-2', 'token-3', 'token-3'])
        ..registerRelease = Completer<void>();
      final server = _Server()
        ..heldToken = 'token-1'
        ..entered = Completer<void>();
      final service = _Service(
        registerToken: server.register,
        unregisterToken: server.unregister,
        messaging: messaging,
      );
      addTearDown(() async {
        await service.dispose();
        await messaging.tokens.close();
      });
      final sync = service.syncDeviceTokenForCurrentUser();
      await server.entered!.future;
      expect(server.calls.map((c) => c.token), ['token-1']);
      server.releaseCommit();
      server.releaseResponse();
      messaging.registerRelease!.complete();
      expect(await sync, 'token-1');
      await _flush();
      expect(server.calls.map((c) => c.token), [
        'token-1',
        'token-2',
        'token-3',
      ]);
      expect(service.activeToken, 'token-3');
      expect(server.owners, {'token-3': 'A'});
      await service.unregisterCurrentDevice();
      expect(server.owners, isEmpty);
    },
  );

  test('new session sync waits for expired account cleanup instead of being dropped', () async {
    final messaging = _Messaging();
    final server = _Server();
    final service = _Service(
      registerToken: server.register,
      unregisterToken: server.unregister,
      messaging: messaging,
    );
    addTearDown(() async {
      await service.dispose();
      await messaging.tokens.close();
    });
    expect(await service.syncDeviceTokenForCurrentUser(), 'token-1');
    server.cleanupEntered = Completer<void>();
    server.cleanupRelease = Completer<void>();
    final unregisterA = service.unregisterCurrentDevice();
    await server.cleanupEntered!.future;
    expect(
      await service.syncDeviceTokenForCurrentUser(),
      isNull,
      reason: 'Do not re-register A while signing out',
    );
    await service.clearLocalTokenState();
    server.account = 'B';
    final syncB = service.syncDeviceTokenForCurrentUser();
    await _flush();
    expect(
      server.calls.length,
      1,
      reason: 'B must wait for the already-sent A cleanup',
    );
    server.cleanupRelease!.complete();
    await unregisterA;
    expect(
      await syncB,
      'token-1',
      reason: 'The one auto-sync triggered by B login must eventually run',
    );
    expect(server.calls.map((c) => c.account), ['A', 'B']);
    expect(server.cleanup.map((c) => c.account), ['A']);
    expect(server.owners, {'token-1': 'B'});
    messaging.tokens.add('token-2');
    await _flush();
    expect(service.activeToken, 'token-2');
    expect(server.owners, {'token-2': 'B'});
  });

  test('failed cleanup keeps only the failed token available for retry', () async {
    final messaging = _Messaging();
    final server = _Server()..cleanupFailures['token-1'] = 2;
    final service = _Service(
      registerToken: server.register,
      unregisterToken: server.unregister,
      messaging: messaging,
    );
    addTearDown(() async {
      await service.dispose();
      await messaging.tokens.close();
    });
    expect(await service.syncDeviceTokenForCurrentUser(), 'token-1');
    messaging.tokens.add('token-2');
    await _flush();
    expect(server.owners, {'token-1': 'A', 'token-2': 'A'});
    expect(await service.unregisterCurrentDevice(), isFalse);
    expect(server.owners, {'token-1': 'A'});
    expect(await service.unregisterCurrentDevice(), isTrue);
    expect(
      server.owners,
      isEmpty,
      reason:
          'Retry must retain the failed token while A credentials still exist',
    );
    expect(server.cleanup.map((c) => c.token), [
      'token-1',
      'token-1',
      'token-2',
      'token-1',
    ]);
    expect(server.cleanup.every((c) => c.account == 'A'), isTrue);
  });

  test(
    'unregister404 is already clean and concurrent callers share the drain',
    () async {
      final messaging = _Messaging();
      var cleanupCalls = 0;
      final entered = Completer<void>();
      final release = Completer<void>();
      final service = _Service(
        registerToken: (_, _, _) async {},
        unregisterToken: (_) async {
          cleanupCalls++;
          entered.complete();
          await release.future;
          throw const ApiException(
            statusCode: 404,
            title: 'Not Found',
            message: 'Device token was not found.',
          );
        },
        messaging: messaging,
      );
      addTearDown(() async {
        await service.dispose();
        await messaging.tokens.close();
      });
      expect(await service.syncDeviceTokenForCurrentUser(), 'token-1');
      final first = service.unregisterCurrentDevice();
      expect(identical(service.unregisterCurrentDevice(), first), isTrue);
      await entered.future;
      release.complete();
      expect(await first, isTrue);
      expect(await service.unregisterCurrentDevice(), isTrue);
      expect(cleanupCalls, 1);
    },
  );

  test(
    'new session signout cancels its queued sync while old cleanup is pending',
    () async {
      final messaging = _Messaging();
      final server = _Server();
      final service = _Service(
        registerToken: server.register,
        unregisterToken: server.unregister,
        messaging: messaging,
      );
      addTearDown(() async {
        await service.dispose();
        await messaging.tokens.close();
      });
      expect(await service.syncDeviceTokenForCurrentUser(), 'token-1');
      server.cleanupEntered = Completer<void>();
      server.cleanupRelease = Completer<void>();
      final unregisterA = service.unregisterCurrentDevice();
      await server.cleanupEntered!.future;
      await service.clearLocalTokenState();
      server.account = 'B';
      final syncB = service.syncDeviceTokenForCurrentUser();
      final unregisterB = service.unregisterCurrentDevice();
      final sharedOldCleanup = identical(unregisterA, unregisterB);
      server.cleanupRelease!.complete();
      await unregisterA;
      await unregisterB;
      final syncedB = await syncB;
      await _flush();
      expect(
        sharedOldCleanup,
        isFalse,
        reason: 'A cleanup cannot stand in for a different session signout',
      );
      expect(syncedB, isNull);
      expect(server.calls.map((c) => c.account), [
        'A',
      ], reason: 'Queued B sync must be invalidated before B logout');
      expect(service.activeToken, isNull);
      expect(server.owners, isEmpty);
    },
  );

  for (final rotation in [false, true]) {
    test(
      '${rotation ? 'rotated' : 'initial'} registration drains before logout and account B login',
      () async {
        final messaging = _Messaging();
        final server = _Server();
        final service = _Service(
          registerToken: server.register,
          unregisterToken: server.unregister,
          messaging: messaging,
        );
        addTearDown(() async {
          await service.dispose();
          await messaging.tokens.close();
        });
        if (rotation) {
          expect(await service.syncDeviceTokenForCurrentUser(), 'token-1');
          expect(server.owners, {'token-1': 'A'});
        }
        final pendingToken = rotation ? 'token-2' : 'token-1';
        server.heldToken = pendingToken;
        server.entered = Completer<void>();
        Future<String?>? initial;
        if (rotation) {
          messaging.tokens.add(pendingToken);
        } else {
          initial = service.syncDeviceTokenForCurrentUser();
        }
        await server.entered!.future;
        var signedOut = false;
        final signout = () async {
          await service.unregisterCurrentDevice();
          // This is MainShell's existing unregister -> auth.logout ordering.
          signedOut = true;
          server.account = 'B';
        }();
        await _flush();
        final returnedBeforeCommit = signedOut;
        server.releaseCommit();
        await _flush();
        final returnedBeforeResponse = signedOut;
        server.releaseResponse();
        await signout;
        if (initial != null) expect(await initial, isNull);
        await _flush();
        expect(
          returnedBeforeCommit,
          isFalse,
          reason: 'Logout must retain A credentials until pending registration drains',
        );
        expect(
          returnedBeforeResponse,
          isFalse,
          reason:
              'A server commit alone is not a completed registration request',
        );
        expect(
          server.owners,
          isEmpty,
          reason: 'No delayed A registration may survive signout',
        );
        expect(server.cleanup.map((c) => c.account).toSet(), {'A'});
        expect(server.cleanup.map((c) => c.token), contains(pendingToken));
        server.heldToken = null;
        messaging.nextToken = pendingToken;
        expect(await service.syncDeviceTokenForCurrentUser(), pendingToken);
        expect(server.owners, {pendingToken: 'B'});
        await _flush();
        expect(server.owners, {
          pendingToken: 'B',
        }, reason: 'Stale cleanup must not remove B registration');
      },
    );
  }

  test(
    'registration with a lost response still gets cleaned before logout',
    () async {
      final messaging = _Messaging();
      final server = _Server()
        ..heldToken = 'token-1'
        ..failHeldResponse = true
        ..entered = Completer<void>();
      final service = _Service(
        registerToken: server.register,
        unregisterToken: server.unregister,
        messaging: messaging,
      );
      addTearDown(() async {
        await service.dispose();
        await messaging.tokens.close();
      });
      final sync = service.syncDeviceTokenForCurrentUser();
      await server.entered!.future;
      final logout = service.unregisterCurrentDevice();
      server.releaseCommit();
      server.releaseResponse();
      await logout;
      expect(await sync, isNull);
      expect(server.owners, isEmpty);
      expect(server.cleanup, [(account: 'A', token: 'token-1')]);
    },
  );
}
