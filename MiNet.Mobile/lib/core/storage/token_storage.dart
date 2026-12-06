import 'dart:convert';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

const int _maxSafeDeviceRegistrationSequence = 0x1fffffffffffff;

abstract class TokenStorage {
  Future<String?> readAccessToken();
  Future<String?> readRefreshToken();
  Future<void> saveTokens({required String accessToken, required String refreshToken});
  Future<void> clearTokens();
  Future<int> nextDeviceRegistrationSequence();
  Future<String?> readBaseUrl();
  Future<void> saveBaseUrl(String url);
  Future<String?> readThemeMode();
  Future<void> saveThemeMode(String? mode);
  Future<void> savePendingPkce({
    required String verifier,
    required String state,
    required DateTime expiresAt,
  });
  Future<({String verifier, String state, DateTime expiresAt})?> readPendingPkce();
  Future<void> clearPendingPkce();
}

class SecureTokenStorage implements TokenStorage {
  static const _accessKey = 'minet_access_token';
  static const _refreshKey = 'minet_refresh_token';
  static const _baseUrlKey = 'minet_api_base_url';
  static const _themeModeKey = 'minet_theme_mode';
  static const _pendingPkceKey = 'minet_pending_pkce';
  static const _deviceRegistrationSequenceKey = 'minet_device_registration_sequence';

  final FlutterSecureStorage _storage;
  Future<void> _writeQueue = Future<void>.value();

  SecureTokenStorage({FlutterSecureStorage? storage})
      : _storage = storage ?? const FlutterSecureStorage();

  Future<T> _enqueueWrite<T>(Future<T> Function() operation) {
    final result = _writeQueue.then((_) => operation());
    _writeQueue = result.then<void>((_) {}, onError: (Object _, StackTrace __) {});
    return result;
  }

  @override
  Future<String?> readAccessToken() => _storage.read(key: _accessKey);

  @override
  Future<String?> readRefreshToken() => _storage.read(key: _refreshKey);

  @override
  Future<void> saveTokens({required String accessToken, required String refreshToken}) =>
      _enqueueWrite(() async {
        await _storage.write(key: _accessKey, value: accessToken);
        await _storage.write(key: _refreshKey, value: refreshToken);
      });

  @override
  Future<void> clearTokens() => _enqueueWrite(() async {
        await _storage.delete(key: _accessKey);
        await _storage.delete(key: _refreshKey);
      });

  @override
  Future<int> nextDeviceRegistrationSequence() => _enqueueWrite(() async {
        final raw = await _storage.read(key: _deviceRegistrationSequenceKey);
        final current = int.tryParse(raw ?? '') ?? 0;
        if (current >= _maxSafeDeviceRegistrationSequence) {
          throw StateError('Device registration sequence is exhausted.');
        }
        final next = current + 1;
        await _storage.write(
          key: _deviceRegistrationSequenceKey,
          value: next.toString(),
        );
        return next;
      });

  @override
  Future<String?> readBaseUrl() => _storage.read(key: _baseUrlKey);

  @override
  Future<void> saveBaseUrl(String url) => _storage.write(key: _baseUrlKey, value: url);

  @override
  Future<String?> readThemeMode() => _storage.read(key: _themeModeKey);

  @override
  Future<void> saveThemeMode(String? mode) => mode == null
      ? _storage.delete(key: _themeModeKey)
      : _storage.write(key: _themeModeKey, value: mode);

  @override
  Future<void> savePendingPkce({
    required String verifier,
    required String state,
    required DateTime expiresAt,
  }) async {
    final encoded = jsonEncode({
      'verifier': verifier,
      'state': state,
      'expiresAt': expiresAt.toIso8601String(),
    });
    await _storage.write(key: _pendingPkceKey, value: encoded);
  }

  @override
  Future<({String verifier, String state, DateTime expiresAt})?>
      readPendingPkce() async {
    final raw = await _storage.read(key: _pendingPkceKey);
    if (raw == null || raw.isEmpty) return null;
    try {
      final decoded = jsonDecode(raw);
      if (decoded is! Map) return null;
      final verifier = decoded['verifier'];
      final state = decoded['state'];
      final expiresAtRaw = decoded['expiresAt'];
      if (verifier is! String ||
          verifier.isEmpty ||
          state is! String ||
          state.isEmpty ||
          expiresAtRaw is! String) {
        return null;
      }
      final expiresAt = DateTime.tryParse(expiresAtRaw);
      if (expiresAt == null) return null;
      return (verifier: verifier, state: state, expiresAt: expiresAt);
    } catch (_) {
      return null;
    }
  }

  @override
  Future<void> clearPendingPkce() => _storage.delete(key: _pendingPkceKey);
}

/// Lightweight in-memory implementation for unit and widget tests.
class MemoryTokenStorage implements TokenStorage {
  String? _access;
  String? _refresh;
  String? _baseUrl;
  String? _themeMode;
  int _deviceRegistrationSequence = 0;
  ({String verifier, String state, DateTime expiresAt})? _pendingPkce;

  @override
  Future<String?> readAccessToken() async => _access;

  @override
  Future<String?> readRefreshToken() async => _refresh;

  @override
  Future<void> saveTokens({required String accessToken, required String refreshToken}) async {
    _access = accessToken;
    _refresh = refreshToken;
  }

  @override
  Future<void> clearTokens() async {
    _access = null;
    _refresh = null;
  }

  @override
  Future<int> nextDeviceRegistrationSequence() async {
    if (_deviceRegistrationSequence >= _maxSafeDeviceRegistrationSequence) {
      throw StateError('Device registration sequence is exhausted.');
    }
    return ++_deviceRegistrationSequence;
  }

  @override
  Future<String?> readBaseUrl() async => _baseUrl;

  @override
  Future<void> saveBaseUrl(String url) async {
    _baseUrl = url;
  }

  @override
  Future<String?> readThemeMode() async => _themeMode;

  @override
  Future<void> saveThemeMode(String? mode) async {
    _themeMode = mode;
  }

  @override
  Future<void> savePendingPkce({
    required String verifier,
    required String state,
    required DateTime expiresAt,
  }) async {
    _pendingPkce = (verifier: verifier, state: state, expiresAt: expiresAt);
  }

  @override
  Future<({String verifier, String state, DateTime expiresAt})?>
      readPendingPkce() async => _pendingPkce;

  @override
  Future<void> clearPendingPkce() async {
    _pendingPkce = null;
  }
}
