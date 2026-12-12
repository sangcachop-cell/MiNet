import 'dart:async';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_secure_storage/test/test_flutter_secure_storage_platform.dart';
// ignore: depend_on_referenced_packages
import 'package:flutter_secure_storage_platform_interface/flutter_secure_storage_platform_interface.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';

class _GatedStoragePlatform extends TestFlutterSecureStoragePlatform {
  _GatedStoragePlatform(super.data, {this.holdWriteKey, this.holdDeleteKey});

  final String? holdWriteKey;
  final String? holdDeleteKey;
  final entered = Completer<void>();
  final release = Completer<void>();
  final operations = <String>[];
  bool _held = false;

  Future<void> _waitAtGate(String operation, String key) async {
    if (!_held &&
        ((operation == 'write' && key == holdWriteKey) ||
            (operation == 'delete' && key == holdDeleteKey))) {
      _held = true;
      entered.complete();
      await release.future;
    }
  }

  @override
  Future<void> write({
    required String key,
    required String value,
    required Map<String, String> options,
  }) async {
    operations.add('write:start:$key');
    await _waitAtGate('write', key);
    await super.write(key: key, value: value, options: options);
    operations.add('write:end:$key');
  }

  @override
  Future<void> delete({
    required String key,
    required Map<String, String> options,
  }) async {
    operations.add('delete:start:$key');
    await _waitAtGate('delete', key);
    await super.delete(key: key, options: options);
    operations.add('delete:end:$key');
  }
}

void main() {
  late FlutterSecureStoragePlatform previousPlatform;
  setUp(() {
    previousPlatform = FlutterSecureStoragePlatform.instance;
  });
  tearDown(() {
    FlutterSecureStoragePlatform.instance = previousPlatform;
  });

  test(
    'clear waits for a held token save and leaves no mixed session',
    () async {
      final platform = _GatedStoragePlatform(
        <String, String>{},
        holdWriteKey: 'minet_access_token',
      );
      FlutterSecureStoragePlatform.instance = platform;
      final storage = SecureTokenStorage(storage: const FlutterSecureStorage());

      final save = storage.saveTokens(
        accessToken: 'access-A',
        refreshToken: 'refresh-A',
      );
      await platform.entered.future;
      final clear = storage.clearTokens();

      expect(platform.operations, ['write:start:minet_access_token']);
      platform.release.complete();
      await Future.wait([save, clear]);

      expect(await storage.readAccessToken(), isNull);
      expect(await storage.readRefreshToken(), isNull);
      expect(platform.operations, [
        'write:start:minet_access_token',
        'write:end:minet_access_token',
        'write:start:minet_refresh_token',
        'write:end:minet_refresh_token',
        'delete:start:minet_access_token',
        'delete:end:minet_access_token',
        'delete:start:minet_refresh_token',
        'delete:end:minet_refresh_token',
      ]);
    },
  );

  test('a held clear completes before a newer token pair is saved', () async {
    final platform = _GatedStoragePlatform(<String, String>{
      'minet_access_token': 'access-A',
      'minet_refresh_token': 'refresh-A',
    }, holdDeleteKey: 'minet_access_token');
    FlutterSecureStoragePlatform.instance = platform;
    final storage = SecureTokenStorage(storage: const FlutterSecureStorage());

    final clear = storage.clearTokens();
    await platform.entered.future;
    final save = storage.saveTokens(
      accessToken: 'access-B',
      refreshToken: 'refresh-B',
    );

    expect(platform.operations, ['delete:start:minet_access_token']);
    platform.release.complete();
    await Future.wait([clear, save]);

    expect(await storage.readAccessToken(), 'access-B');
    expect(await storage.readRefreshToken(), 'refresh-B');
    expect(platform.operations, [
      'delete:start:minet_access_token',
      'delete:end:minet_access_token',
      'delete:start:minet_refresh_token',
      'delete:end:minet_refresh_token',
      'write:start:minet_access_token',
      'write:end:minet_access_token',
      'write:start:minet_refresh_token',
      'write:end:minet_refresh_token',
    ]);
  });
}
