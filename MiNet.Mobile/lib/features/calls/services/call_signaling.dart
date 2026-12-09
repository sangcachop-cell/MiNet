import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../models/call_models.dart';

abstract interface class CallSignaling {
  Stream<CallEvent> get events;
  Stream<CallConnectionStatus> get connectionChanges;
  Future<void> connect();
  Future<Object?> invoke(String method, List<Object> arguments);
  Future<void> dispose();
}

class SignalRCallSignaling implements CallSignaling {
  final Future<String> Function() readToken;
  final Future<bool> Function() refreshToken;
  final bool Function() isSessionCurrent;
  final HubConnection Function()? createHub;
  final _events = StreamController<CallEvent>.broadcast();
  // Socket closure cancels pending invocations before onreconnecting returns.
  // Invalidate controller operations synchronously before those errors resume.
  final _connections = StreamController<CallConnectionStatus>.broadcast(sync: true);
  HubConnection? _hub;
  Future<void>? _connecting;
  bool _disposed = false;
  static const _eventNames = ['IncomingCall', 'CallStateChanged', 'CallSignal'];

  SignalRCallSignaling({
    required this.readToken,
    required this.refreshToken,
    required this.isSessionCurrent,
    this.createHub,
  });

  @override
  Stream<CallEvent> get events => _events.stream;
  @override
  Stream<CallConnectionStatus> get connectionChanges => _connections.stream;

  void _status(CallConnectionStatus value) {
    if (!_disposed && !_connections.isClosed) _connections.add(value);
  }

  @override
  Future<void> connect() {
    if (_disposed || !isSessionCurrent()) {
      return Future.error(StateError('Call signaling session is no longer active.'));
    }
    final pending = _connecting;
    if (pending != null) return pending;
    final hub = _hub ??= _buildHub();
    if (hub.state == HubConnectionState.Connected) return Future<void>.value();
    if (hub.state != HubConnectionState.Disconnected) {
      return Future.error(StateError('Call signaling is reconnecting.'));
    }
    final future = _start(hub);
    _connecting = future;
    return future.whenComplete(() {
      if (identical(_connecting, future)) _connecting = null;
    });
  }

  HubConnection _buildHub() {
    final hub = createHub?.call() ?? HubConnectionBuilder()
        .withUrl('${AppConfig.baseUrl}/callHub',
            options: HttpConnectionOptions(accessTokenFactory: _readCurrentToken))
        .withAutomaticReconnect(retryDelays: [0, 2000, 5000])
        .build();
    for (final name in _eventNames) {
      hub.on(name, (args) {
        if (_disposed || !isSessionCurrent() || !identical(_hub, hub)) return;
        final raw = args?.isNotEmpty == true ? args!.first : null;
        if (raw is Map && !_events.isClosed) {
          _events.add(CallEvent(name, Map<String, dynamic>.from(raw)));
        }
      });
    }
    hub.onreconnecting(({error}) => _status(CallConnectionStatus.reconnecting));
    hub.onreconnected(({connectionId}) {
      if (_disposed || !isSessionCurrent() || !identical(_hub, hub)) return;
      _status(CallConnectionStatus.connected);
    });
    hub.onclose(({error}) => _status(CallConnectionStatus.offline));
    return hub;
  }

  Future<String> _readCurrentToken() async {
    if (_disposed || !isSessionCurrent()) return '';
    var token = await readToken();
    if (_disposed || !isSessionCurrent()) return '';
    if (_isExpiringSoon(token)) {
      try {
        await refreshToken();
        if (_disposed || !isSessionCurrent()) return '';
        token = await readToken();
      } catch (error) {
        debugPrint('Call hub token refresh failed: $error');
      }
    }
    return !_disposed && isSessionCurrent() ? token : '';
  }

  bool _isExpiringSoon(String token) {
    if (token.isEmpty) return true;
    try {
      final parts = token.split('.');
      if (parts.length != 3) return false;
      final payload = jsonDecode(utf8.decode(base64Url.decode(base64Url.normalize(parts[1]))));
      final expiry = (payload as Map)['exp'];
      if (expiry is! num) return false;
      return DateTime.fromMillisecondsSinceEpoch(expiry.toInt() * 1000, isUtc: true)
          .isBefore(DateTime.now().toUtc().add(const Duration(seconds: 60)));
    } catch (_) {
      return false;
    }
  }

  Future<void> _start(HubConnection hub) async {
    _status(CallConnectionStatus.connecting);
    try {
      await hub.start();
      if (_disposed || !isSessionCurrent() || !identical(_hub, hub)) {
        if (hub.state != HubConnectionState.Disconnected) await hub.stop();
        return;
      }
      _status(CallConnectionStatus.connected);
    } catch (_) {
      _status(CallConnectionStatus.offline);
      rethrow;
    }
  }

  @override
  Future<Object?> invoke(String method, List<Object> arguments) async {
    final hub = _hub;
    if (_disposed || !isSessionCurrent() || hub == null ||
        hub.state != HubConnectionState.Connected) {
      throw StateError('Call signaling is offline.');
    }
    return hub.invoke(method, args: arguments);
  }

  @override
  Future<void> dispose() async {
    if (_disposed) return;
    _disposed = true;
    final hub = _hub;
    _hub = null;
    for (final name in _eventNames) {
      hub?.off(name);
    }
    try {
      await hub?.stop();
    } finally {
      await _events.close();
      await _connections.close();
    }
  }
}

class CallRepository {
  final ApiClient apiClient;
  CallRepository({required this.apiClient});

  Future<List<Map<String, dynamic>>> iceServers() async {
    final raw = await apiClient.get<List<dynamic>>('/api/calls/ice-servers');
    return raw.whereType<Map>().map((server) {
      final map = Map<String, dynamic>.from(server);
      return <String, dynamic>{
        'urls': (map['urls'] as List? ?? const []).map((url) => '$url').toList(),
        if (map['username'] != null) 'username': map['username'],
        if (map['credential'] != null) 'credential': map['credential'],
      };
    }).toList();
  }

  Future<CallHistoryPage> getHistory(
    int conversationId, {
    int skip = 0,
    int take = 20,
  }) async {
    final raw = await apiClient.get<Map<String, dynamic>>(
      '/api/calls/history',
      queryParameters: {
        'conversationId': conversationId,
        'skip': skip,
        'take': take,
      },
    );
    return CallHistoryPage.fromJson(raw);
  }
}
