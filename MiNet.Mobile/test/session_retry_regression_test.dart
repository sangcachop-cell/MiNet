import 'dart:async';
import 'dart:convert';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/config/app_config.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/network/api_exception.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';

class _BarrierAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions) respond;
  _BarrierAdapter(this.respond);
  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (requestStream != null) {
      await for (final _ in requestStream) {}
    }
    return respond(options);
  }

  @override
  void close({bool force = false}) {}
}

class _HeldAccessStorage extends MemoryTokenStorage {
  final int holdRead;
  final started = Completer<void>();
  final release = Completer<void>();
  int reads = 0;
  _HeldAccessStorage(this.holdRead);

  @override
  Future<String?> readAccessToken() async {
    if (++reads == holdRead) {
      started.complete();
      await release.future;
    }
    return super.readAccessToken();
  }
}

ResponseBody _response(int status) => ResponseBody.fromString(
  jsonEncode(
    status == 401 ? {'title': 'Unauthorized', 'status': 401} : {'id': 1},
  ),
  status,
  headers: {
    Headers.contentTypeHeader: ['application/json'],
  },
);

void main() {
  test('refresh response from previous session cannot replay or expire the next session', () async {
    final originalBase = AppConfig.baseUrl;
    final server = await HttpServer.bind(InternetAddress.loopbackIPv4, 0);
    final started = Completer<void>();
    final release = Completer<void>();
    var refreshCalls = 0;
    final listener = server.listen((request) async {
      await request.drain<void>();
      refreshCalls++;
      started.complete();
      await release.future;
      request.response.headers.contentType = ContentType.json;
      request.response.write(
        jsonEncode({
          'accessToken': 'rotated-a',
          'refreshToken': 'rotated-refresh-a',
        }),
      );
      await request.response.close();
    });
    addTearDown(() async {
      AppConfig.setBaseUrl(originalBase);
      await server.close(force: true);
      await listener.cancel();
    });
    final storage = MemoryTokenStorage();
    await storage.saveTokens(
      accessToken: 'account-a',
      refreshToken: 'refresh-a',
    );
    var mutationCalls = 0;
    var expiredCalls = 0;
    final dio = Dio();
    dio.httpClientAdapter = _BarrierAdapter((_) async {
      mutationCalls++;
      return _response(401);
    });
    final api = ApiClient(
      tokenStorage: storage,
      dio: dio,
      onSessionExpired: () async {
        expiredCalls++;
      },
    );
    api.updateBaseUrl('http://127.0.0.1:${server.port}');
    addTearDown(() => dio.close(force: true));
    final pending = api.post<Map<String, dynamic>>(
      '/api/posts',
      data: {'content': 'private draft A'},
    );
    await started.future;
    api.invalidateSession();
    await storage.saveTokens(
      accessToken: 'account-b',
      refreshToken: 'refresh-b',
    );
    final rejected = expectLater(pending, throwsA(isA<ApiException>()));
    release.complete();
    await rejected;
    expect(refreshCalls, 1);
    expect(mutationCalls, 1);
    expect(expiredCalls, 0);
    expect(await storage.readAccessToken(), 'account-b');
    expect(await storage.readRefreshToken(), 'refresh-b');
  });

  for (final holdRead in [1, 2]) {
    test(
      'session boundary cancels request while access-token read $holdRead is pending',
      () async {
        final storage = _HeldAccessStorage(holdRead);
        await storage.saveTokens(
          accessToken: 'account-a',
          refreshToken: 'refresh-a',
        );
        final attempts = <String?>[];
        final dio = Dio();
        dio.httpClientAdapter = _BarrierAdapter((options) async {
          attempts.add(options.headers['Authorization']?.toString());
          return _response(attempts.length == 1 ? 401 : 200);
        });
        final api = ApiClient(tokenStorage: storage, dio: dio);
        addTearDown(() => dio.close(force: true));
        final pending = api.post<Map<String, dynamic>>(
          '/api/posts',
          data: {'content': 'draft A'},
        );
        await storage.started.future;
        api.invalidateSession();
        await storage.saveTokens(
          accessToken: 'account-b',
          refreshToken: 'refresh-b',
        );
        final rejected = expectLater(pending, throwsA(isA<ApiException>()));
        storage.release.complete();
        await rejected;
        expect(attempts, holdRead == 1 ? isEmpty : ['Bearer account-a']);
        expect(await storage.readAccessToken(), 'account-b');
      },
    );
  }

  for (final multipart in [false, true]) {
    test(
      'late401 cannot replay ${multipart ? 'multipart' : 'JSON'} under next account',
      () async {
        final storage = MemoryTokenStorage();
        await storage.saveTokens(
          accessToken: 'account-a',
          refreshToken: 'refresh-a',
        );
        final started = Completer<void>();
        final release = Completer<ResponseBody>();
        final attempts = <String?>[];
        final dio = Dio();
        dio.httpClientAdapter = _BarrierAdapter((options) async {
          attempts.add(options.headers['Authorization']?.toString());
          if (attempts.length == 1) {
            started.complete();
            return release.future;
          }
          return _response(200);
        });
        final api = ApiClient(tokenStorage: storage, dio: dio);
        addTearDown(() => dio.close(force: true));
        final Object data = multipart
            ? FormData.fromMap({
                'content': 'private draft A',
                'image': MultipartFile.fromBytes([1, 2], filename: 'draft.png'),
              })
            : {'content': 'private draft A'};
        final pending = api.post<Map<String, dynamic>>(
          '/api/posts',
          data: data,
        );
        await started.future;
        api.invalidateSession();
        await storage.saveTokens(
          accessToken: 'account-b',
          refreshToken: 'refresh-b',
        );
        final rejected = expectLater(pending, throwsA(isA<ApiException>()));
        release.complete(_response(401));
        await rejected;
        expect(attempts, ['Bearer account-a']);
        expect(await storage.readAccessToken(), 'account-b');
      },
    );
  }

  test(
    'server change prevents delayed mutation retry at a different server',
    () async {
      final originalBase = AppConfig.baseUrl;
      addTearDown(() => AppConfig.setBaseUrl(originalBase));
      final storage = MemoryTokenStorage();
      await storage.saveTokens(
        accessToken: 'old-server-token',
        refreshToken: 'old-refresh',
      );
      final started = Completer<void>();
      final release = Completer<ResponseBody>();
      final attempts = <String>[];
      final dio = Dio();
      dio.httpClientAdapter = _BarrierAdapter((options) async {
        attempts.add(options.baseUrl);
        if (attempts.length == 1) {
          started.complete();
          return release.future;
        }
        return _response(200);
      });
      final api = ApiClient(tokenStorage: storage, dio: dio);
      addTearDown(() => dio.close(force: true));
      final pending = api.post<Map<String, dynamic>>(
        '/api/posts',
        data: {'content': 'old server draft'},
      );
      await started.future;
      api.updateBaseUrl('http://new-server.example.test');
      await storage.saveTokens(
        accessToken: 'new-server-token',
        refreshToken: 'new-refresh',
      );
      final rejected = expectLater(pending, throwsA(isA<ApiException>()));
      release.complete(_response(401));
      await rejected;
      expect(attempts, [originalBase]);
      expect(await storage.readAccessToken(), 'new-server-token');
    },
  );
}
