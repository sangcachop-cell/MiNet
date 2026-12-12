import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';

class _Storage extends MemoryTokenStorage {
  @override
  Future<int> nextDeviceRegistrationSequence() async =>
      throw StateError('A remote DELETE must not consume this installation counter.');
}

class _Adapter implements HttpClientAdapter {
  final requests = <RequestOptions>[];

  @override
  Future<ResponseBody> fetch(RequestOptions options,
      Stream<Uint8List>? requestStream, Future<void>? cancelFuture) async {
    requests.add(options);
    return ResponseBody.fromString('', 204);
  }

  @override
  void close({bool force = false}) {}
}

void main() {
  test('remote device deletion omits unrelated local registration counter', () async {
    final storage = _Storage();
    final adapter = _Adapter();
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example.invalid'))
      ..httpClientAdapter = adapter;
    final api = ApiClient(tokenStorage: storage, dio: dio);
    addTearDown(() => dio.close(force: true));
    final repository = SocialRepository(apiClient: api, tokenStorage: storage);

    await repository.deleteDevice(42, isSessionCurrent: () => true);

    final request = adapter.requests.single;
    expect(request.method, 'DELETE');
    expect(request.path, '/api/devices/42');
    expect(request.queryParameters, isEmpty);
  });

  test('superseded session cannot issue a remote device deletion', () async {
    final storage = _Storage();
    final adapter = _Adapter();
    final dio = Dio(BaseOptions(baseUrl: 'https://api.example.invalid'))
      ..httpClientAdapter = adapter;
    final api = ApiClient(tokenStorage: storage, dio: dio);
    addTearDown(() => dio.close(force: true));
    final repository = SocialRepository(apiClient: api, tokenStorage: storage);

    await repository.deleteDevice(42, isSessionCurrent: () => false);

    expect(adapter.requests, isEmpty);
  });
}
