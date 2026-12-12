import 'dart:async';
import 'dart:io' show Platform;

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';

import '../network/api_exception.dart';

typedef RegisterPushTokenCallback = Future<void> Function(
  String token,
  String platform,
  String? deviceName,
);
typedef UnregisterPushTokenCallback = Future<void> Function(String token);

/// Background FCM entry point required by firebase_messaging on Android/iOS.
@pragma('vm:entry-point')
Future<void> minetFirebaseBackgroundHandler(RemoteMessage message) async {
  try {
    if (Firebase.apps.isEmpty) {
      await Firebase.initializeApp();
    }
  } catch (e) {
    debugPrint('Background Firebase initialization skipped: $e');
  }
}

/// Normalized push notification payload matching MiNet's FcmPushNotificationService data keys.
class PushNotificationPayload {
  final String? title;
  final String? body;
  final String type;
  final int? notificationId;
  final int? postId;
  final int? conversationId;

  const PushNotificationPayload({
    this.title,
    this.body,
    required this.type,
    this.notificationId,
    this.postId,
    this.conversationId,
  });

  factory PushNotificationPayload.fromRemoteMessage(RemoteMessage message) {
    return PushNotificationPayload.fromData(
      message.data,
      title: message.notification?.title,
      body: message.notification?.body,
    );
  }

  factory PushNotificationPayload.fromData(
    Map<String, dynamic> data, {
    String? title,
    String? body,
  }) {
    int? parseOptionalInt(dynamic raw) {
      if (raw == null) return null;
      if (raw is int) return raw;
      return int.tryParse(raw.toString().trim());
    }

    return PushNotificationPayload(
      title: title,
      body: body,
      type: (data['type'] ?? '').toString().trim(),
      notificationId: parseOptionalInt(data['notificationId']),
      postId: parseOptionalInt(data['postId']),
      conversationId: parseOptionalInt(data['conversationId']),
    );
  }
}

/// Manages Firebase Cloud Messaging (FCM) initialization, permission request,
/// token registration/refresh/unregistration with MiNet's `/api/devices/*` API,
/// and foreground/tap notification streams.
///
/// Degrades gracefully to a safe no-op when `google-services.json` (Android)
/// or `GoogleService-Info.plist` (iOS) is not configured yet, or on Web/tests.
class PushNotificationService {
  final RegisterPushTokenCallback _registerToken;
  final UnregisterPushTokenCallback _unregisterToken;
  final bool _enabled;
  final FirebaseMessaging? _messaging;

  Future<bool>? _initFuture;
  Future<String?>? _syncFuture;
  Future<void> _tokenOperations = Future<void>.value();
  Future<bool>? _unregisterFuture;
  int? _unregisterGeneration;
  Completer<String?>? _firstToken;
  final Set<String> _tokensToUnregister = {};
  bool _isAvailable = false;
  bool _disposed = false;
  int _sessionGeneration = 0;
  String? _activeToken;
  PushNotificationPayload? _pendingOpenedPayload;

  StreamSubscription<RemoteMessage>? _foregroundSub;
  StreamSubscription<RemoteMessage>? _openedAppSub;
  StreamSubscription<String>? _registeredSub;

  final StreamController<PushNotificationPayload> _foregroundController =
      StreamController<PushNotificationPayload>.broadcast();
  final StreamController<PushNotificationPayload> _openedController =
      StreamController<PushNotificationPayload>.broadcast();

  PushNotificationService({
    required this._registerToken,
    required this._unregisterToken,
    this._enabled = true,
    this._messaging,
  });

  bool get isAvailable => _isAvailable;
  String? get activeToken => _activeToken;

  Stream<PushNotificationPayload> get onForegroundMessage =>
      _foregroundController.stream;
  Stream<PushNotificationPayload> get onNotificationOpened =>
      _openedController.stream;

  /// Consumes a cold-start or pre-mount opened notification payload once the UI
  /// shell has mounted and subscribed to [onNotificationOpened].
  PushNotificationPayload? consumePendingOpenedNotification() {
    final pending = _pendingOpenedPayload;
    _pendingOpenedPayload = null;
    return pending;
  }

  /// Buffers [payload] if no UI subscriber is attached yet; otherwise emits it immediately.
  @visibleForTesting
  void dispatchOpenedPayload(PushNotificationPayload payload) {
    if (_disposed || _openedController.isClosed) return;
    if (_openedController.hasListener) {
      _openedController.add(payload);
    } else {
      _pendingOpenedPayload = payload;
    }
  }

  /// Initializes Firebase Core and FCM listeners. Returns `true` when FCM is
  /// configured and ready on this platform, or `false` on graceful no-op.
  /// Concurrent callers share the same in-flight initialization future.
  Future<bool> initialize() {
    if (_disposed) return Future<bool>.value(false);
    return _initFuture ??= _initializeInternal();
  }

  Future<bool> _initializeInternal() async {
    if (!_enabled || kIsWeb) {
      return false;
    }

    try {
      if (!Platform.isAndroid && !Platform.isIOS) {
        return false;
      }
    } catch (_) {
      return false;
    }

    try {
      if (Firebase.apps.isEmpty) {
        await Firebase.initializeApp();
      }
    } catch (e) {
      // Expected when google-services.json / GoogleService-Info.plist is not added yet.
      debugPrint('Firebase not configured on this build; FCM disabled ($e)');
      _isAvailable = false;
      return false;
    }

    if (_disposed) return false;

    try {
      FirebaseMessaging.onBackgroundMessage(minetFirebaseBackgroundHandler);

      _foregroundSub = FirebaseMessaging.onMessage.listen((message) {
        if (!_foregroundController.isClosed) {
          _foregroundController.add(
            PushNotificationPayload.fromRemoteMessage(message),
          );
        }
      });

      _openedAppSub = FirebaseMessaging.onMessageOpenedApp.listen((message) {
        dispatchOpenedPayload(
          PushNotificationPayload.fromRemoteMessage(message),
        );
      });

      final initialMessage = await FirebaseMessaging.instance
          .getInitialMessage();
      if (_disposed) return false;
      if (initialMessage != null) {
        dispatchOpenedPayload(
          PushNotificationPayload.fromRemoteMessage(initialMessage),
        );
      }

      _isAvailable = true;
      return true;
    } catch (e) {
      debugPrint('Firebase Messaging listener setup failed: $e');
      _isAvailable = false;
      return false;
    }
  }

  /// Requests notification permission and registers the current device. Token
  /// writes run in event order; logout drains them before removing credentials.
  Future<String?> syncDeviceTokenForCurrentUser() {
    if (_disposed ||
        (_unregisterFuture != null &&
            _unregisterGeneration == _sessionGeneration)) {
      return Future<String?>.value(null);
    }
    final inFlight = _syncFuture;
    if (inFlight != null) return inFlight;

    final future = _syncDeviceTokenInternal(_sessionGeneration);
    _syncFuture = future;
    future.then((_) {
      if (identical(_syncFuture, future)) _syncFuture = null;
    });
    return future;
  }

  bool _isCurrent(int gen) => !_disposed && gen == _sessionGeneration;

  Future<T> _enqueueTokenOperation<T>(Future<T> Function() operation) {
    final future = _tokenOperations.then((_) => operation());
    // Keep the queue usable even when a callback fails.
    _tokenOperations = future.then<void>(
      (_) {},
      onError: (Object _, StackTrace _) {},
    );
    return future;
  }

  Future<String?> _syncDeviceTokenInternal(int gen) async {
    Completer<String?>? firstToken;
    try {
      // An expired session may still have an already-sent registration request.
      // New credentials must not overtake that request on the same device token.
      await _tokenOperations;
      if (!_isCurrent(gen)) return null;
      final available = await initialize();
      if (!available || !_isCurrent(gen)) return null;

      final messaging = _messaging ?? FirebaseMessaging.instance;
      final settings = await messaging.requestPermission(
        alert: true,
        badge: true,
        sound: true,
      );
      if (!_isCurrent(gen)) return null;
      final authorized =
          settings.authorizationStatus == AuthorizationStatus.authorized ||
          settings.authorizationStatus == AuthorizationStatus.provisional;
      if (!authorized) return null;

      final previousSubscription = _registeredSub;
      _registeredSub = null;
      await previousSubscription?.cancel();
      if (!_isCurrent(gen)) return null;

      final waiting = Completer<String?>();
      firstToken = waiting;
      _firstToken = waiting;
      Future<String?>? firstRegistration;
      final subscription = messaging.onRegistered.listen((rawToken) {
        final token = rawToken.trim();
        if (token.isEmpty || !_isCurrent(gen)) return;
        // Queue the initial token immediately as well, so a rotation emitted
        // before register() completes cannot be overtaken by the initial token.
        final registration = _registerDeviceToken(token, gen);
        if (!waiting.isCompleted) {
          firstRegistration = registration;
          waiting.complete(token);
        } else {
          unawaited(registration);
        }
      });
      _registeredSub = subscription;

      await messaging.register();
      if (!_isCurrent(gen)) {
        await subscription.cancel();
        if (identical(_registeredSub, subscription)) _registeredSub = null;
        return null;
      }
      final token = await waiting.future.timeout(
        const Duration(seconds: 10),
        onTimeout: () => null,
      );
      if (token == null || !_isCurrent(gen)) return null;
      final registered = await firstRegistration;
      return _isCurrent(gen) ? registered : null;
    } catch (e) {
      debugPrint('FCM device token sync failed: $e');
      return null;
    } finally {
      if (identical(_firstToken, firstToken)) _firstToken = null;
    }
  }

  Future<String?> _registerDeviceToken(String token, int gen) {
    return _enqueueTokenOperation(() async {
      if (!_isCurrent(gen)) return null;
      if (token == _activeToken) return token;
      final previous = _activeToken;
      // The server may commit even when the response is lost. Retain every
      // attempted token until cleanup succeeds or the session is discarded.
      _tokensToUnregister.add(token);
      try {
        await _registerToken(token, _detectPlatform(), _defaultDeviceName());
        if (!_isCurrent(gen)) return null;
        _activeToken = token;
        if (previous != null && previous != token) {
          await _unregisterDeviceToken(previous, gen);
        }
        return _isCurrent(gen) ? token : null;
      } catch (e) {
        debugPrint('FCM token registration failed: $e');
        return null;
      }
    });
  }

  Future<bool> _unregisterDeviceToken(String token, int gen) async {
    if (!_isCurrent(gen)) return false;
    try {
      await _unregisterToken(token);
      _tokensToUnregister.remove(token);
      return true;
    } catch (e) {
      if (e is ApiException && e.statusCode == 404) {
        _tokensToUnregister.remove(token);
        return true;
      }
      debugPrint('Best-effort FCM device unregister failed: $e');
      return false;
    }
  }

  void _cancelFirstTokenWait() {
    final waiting = _firstToken;
    _firstToken = null;
    if (waiting != null && !waiting.isCompleted) waiting.complete(null);
  }

  /// Drains already-sent registrations, then unregisters every attempted token.
  /// Call before AuthProvider.logout() while this account's credentials exist.
  /// Concurrent callers share cleanup; same-session sync is ignored meanwhile.
  /// Returns false on unconfirmed cleanup, retaining failed tokens for a retry
  /// while this account's credentials remain. Expiry discards that retry state.
  Future<bool> unregisterCurrentDevice() {
    final inFlight = _unregisterFuture;
    if (inFlight != null && _unregisterGeneration == _sessionGeneration) {
      return inFlight;
    }
    final gen = ++_sessionGeneration;
    _unregisterGeneration = gen;
    _syncFuture = null;
    _cancelFirstTokenWait();
    _activeToken = null;
    _pendingOpenedPayload = null;
    final subscription = _registeredSub;
    _registeredSub = null;
    final cancellation = subscription?.cancel();
    final future = _enqueueTokenOperation(() async {
      try {
        await cancellation;
      } catch (e) {
        debugPrint('FCM token listener cancellation failed: $e');
      }
      for (final token in _tokensToUnregister.toList()) {
        // Expiry can invalidate credentials while a callback is pending. Do
        // not start another cleanup request under a later account's session.
        if (!_isCurrent(gen)) break;
        await _unregisterDeviceToken(token, gen);
      }
      return _isCurrent(gen) && _tokensToUnregister.isEmpty;
    });
    _unregisterFuture = future;
    future.then((_) {
      if (identical(_unregisterFuture, future)) {
        _unregisterFuture = null;
        _unregisterGeneration = null;
      }
    });
    return future;
  }

  /// Discards expired-session state without an authenticated cleanup request.
  /// A later sync still waits for already-sent token operations to settle.
  Future<void> clearLocalTokenState() async {
    _sessionGeneration++;
    _syncFuture = null;
    _cancelFirstTokenWait();
    final subscription = _registeredSub;
    _registeredSub = null;
    _activeToken = null;
    _tokensToUnregister.clear();
    _pendingOpenedPayload = null;
    await subscription?.cancel();
  }

  static String _detectPlatform() {
    if (kIsWeb) return 'web';
    try {
      if (Platform.isAndroid) return 'android';
      if (Platform.isIOS) return 'ios';
    } catch (_) {}
    return 'android';
  }

  static String _defaultDeviceName() {
    if (kIsWeb) return 'MiNet Web';
    try {
      if (Platform.isAndroid) return 'Android Device';
      if (Platform.isIOS) return 'iOS Device';
    } catch (_) {}
    return 'Mobile Device';
  }

  Future<void> dispose() async {
    _disposed = true;
    await clearLocalTokenState();
    await _foregroundSub?.cancel();
    await _openedAppSub?.cancel();
    _registeredSub = null;
    _foregroundSub = null;
    _openedAppSub = null;
    _activeToken = null;
    _pendingOpenedPayload = null;
    if (!_foregroundController.isClosed) {
      await _foregroundController.close();
    }
    if (!_openedController.isClosed) {
      await _openedController.close();
    }
  }
}
