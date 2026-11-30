import 'dart:async';
import 'dart:io' show Platform;

import 'package:firebase_core/firebase_core.dart';
import 'package:firebase_messaging/firebase_messaging.dart';
import 'package:flutter/foundation.dart';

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

  const PushNotificationPayload({
    this.title,
    this.body,
    required this.type,
    this.notificationId,
    this.postId,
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

  Future<bool>? _initFuture;
  Future<String?>? _syncFuture;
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

      final initialMessage =
          await FirebaseMessaging.instance.getInitialMessage();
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

  /// Requests notification permission (Android 13+ / iOS), registers with FCM,
  /// sends the token to `POST /api/devices/register`, and listens for token
  /// rotation. Safe no-op when FCM is unavailable; guarded by session generation
  /// so logout/user-switch never leaks stale tokens or listeners.
  Future<String?> syncDeviceTokenForCurrentUser() {
    if (_disposed) return Future<String?>.value(null);
    final inFlight = _syncFuture;
    if (inFlight != null) return inFlight;

    final future = _syncDeviceTokenInternal(_sessionGeneration);
    _syncFuture = future;
    future.whenComplete(() {
      if (identical(_syncFuture, future)) {
        _syncFuture = null;
      }
    });
    return future;
  }

  Future<String?> _syncDeviceTokenInternal(int gen) async {
    final available = await initialize();
    if (!available || _disposed || gen != _sessionGeneration) return null;

    try {
      final messaging = FirebaseMessaging.instance;
      final settings = await messaging.requestPermission(
        alert: true,
        badge: true,
        sound: true,
      );
      if (_disposed || gen != _sessionGeneration) return null;

      final authorized =
          settings.authorizationStatus == AuthorizationStatus.authorized ||
              settings.authorizationStatus == AuthorizationStatus.provisional;
      if (!authorized) {
        return null;
      }

      await _registeredSub?.cancel();
      _registeredSub = null;
      if (_disposed || gen != _sessionGeneration) return null;

      final firstTokenCompleter = Completer<String?>();
      _registeredSub = messaging.onRegistered.listen((rawToken) {
        final nextToken = rawToken.trim();
        if (nextToken.isEmpty || _disposed || gen != _sessionGeneration) return;

        if (!firstTokenCompleter.isCompleted) {
          firstTokenCompleter.complete(nextToken);
          return;
        }

        unawaited(_registerRotatedToken(nextToken, gen));
      });

      await messaging.register();
      if (_disposed || gen != _sessionGeneration) {
        await _registeredSub?.cancel();
        _registeredSub = null;
        return null;
      }

      final token = await firstTokenCompleter.future.timeout(
        const Duration(seconds: 10),
        onTimeout: () => null,
      );
      if (token == null ||
          token.isEmpty ||
          _disposed ||
          gen != _sessionGeneration) {
        return null;
      }

      await _registerToken(token, _detectPlatform(), _defaultDeviceName());
      if (_disposed || gen != _sessionGeneration) return null;
      _activeToken = token;
      return token;
    } catch (e) {
      debugPrint('FCM device token sync failed: $e');
      return null;
    }
  }

  Future<void> _registerRotatedToken(String nextToken, int gen) async {
    if (_disposed || gen != _sessionGeneration || nextToken == _activeToken) {
      return;
    }
    final previous = _activeToken;
    try {
      await _registerToken(nextToken, _detectPlatform(), _defaultDeviceName());
      if (_disposed || gen != _sessionGeneration) return;
      _activeToken = nextToken;
      if (previous != null && previous.isNotEmpty && previous != nextToken) {
        try {
          await _unregisterToken(previous);
        } catch (e) {
          debugPrint('Previous FCM token cleanup failed: $e');
        }
      }
    } catch (e) {
      debugPrint('FCM token refresh registration failed: $e');
    }
  }

  /// Unregisters the active device token via `POST /api/devices/unregister`
  /// (call before `AuthProvider.logout()` while the Bearer token is valid).
  Future<void> unregisterCurrentDevice() async {
    _sessionGeneration++;
    await _registeredSub?.cancel();
    _registeredSub = null;

    final token = _activeToken;
    _activeToken = null;
    if (token == null || token.isEmpty) return;

    try {
      await _unregisterToken(token);
    } catch (e) {
      debugPrint('Best-effort FCM device unregister failed: $e');
    }
  }

  /// Clears local token tracking without making an API request (e.g. after session expiry).
  Future<void> clearLocalTokenState() async {
    _sessionGeneration++;
    await _registeredSub?.cancel();
    _registeredSub = null;
    _activeToken = null;
    _pendingOpenedPayload = null;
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
    _sessionGeneration++;
    await _registeredSub?.cancel();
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
