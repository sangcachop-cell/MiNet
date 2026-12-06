import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';
import 'package:signalr_netcore/signalr_client.dart';

import '../config/app_config.dart';
import '../storage/token_storage.dart';

enum ChatConnectionStatus { connecting, connected, reconnecting, offline }

/// Manages real-time SignalR connections to `/chatHub` and `/notificationHub`
/// using JWT passed via `accessTokenFactory` (`?access_token=<jwt>`).
class SignalRService {
  final TokenStorage _tokenStorage;
  final Future<bool> Function()? _onTokenRefresh;

  HubConnection? _chatConnection;
  HubConnection? _notificationConnection;
  final Set<int> _joinedConversations = <int>{};

  Future<void>? _startFuture;
  bool _isConnectingAll = false;
  int _connectionGeneration = 0;

  final StreamController<Map<String, dynamic>> _messageController =
      StreamController<Map<String, dynamic>>.broadcast();
  final StreamController<int> _unreadCountController =
      StreamController<int>.broadcast();
  final _events = StreamController<Map<String, dynamic>>.broadcast();
  final _status = StreamController<ChatConnectionStatus>.broadcast();
  final _reconnected = StreamController<void>.broadcast();
  final _notificationReconnected = StreamController<void>.broadcast();
  ChatConnectionStatus _chatStatus = ChatConnectionStatus.offline;
  static const _eventNames = [
    'ConversationUpdated',
    'MessageUpdated',
    'MessageDeleted',
    'MessagesRead',
    'UserTyping',
    'UserPresenceChanged',
    'ConversationRemoved',
  ];

  Stream<Map<String, dynamic>> _event(String name) => _events.stream
      .where((e) => e['event'] == name)
      .map((e) => e['payload'] as Map<String, dynamic>);
  Stream<Map<String, dynamic>> get onConversationUpdated =>
      _event('ConversationUpdated');
  Stream<Map<String, dynamic>> get onMessageUpdated => _event('MessageUpdated');
  Stream<Map<String, dynamic>> get onMessageDeleted => _event('MessageDeleted');
  Stream<Map<String, dynamic>> get onMessagesRead => _event('MessagesRead');
  Stream<Map<String, dynamic>> get onUserTyping => _event('UserTyping');
  Stream<Map<String, dynamic>> get onUserPresenceChanged =>
      _event('UserPresenceChanged');
  Stream<Map<String, dynamic>> get onConversationRemoved =>
      _event('ConversationRemoved');
  Stream<ChatConnectionStatus> get onChatConnectionStatus => _status.stream;
  Stream<void> get onChatReconnected => _reconnected.stream;
  Stream<void> get onNotificationReconnected => _notificationReconnected.stream;
  ChatConnectionStatus get chatStatus => _chatStatus;

  void _setStatus(ChatConnectionStatus status) {
    _chatStatus = status;
    if (!_status.isClosed) _status.add(status);
  }

  Stream<Map<String, dynamic>> get onReceiveMessage =>
      _messageController.stream;
  Stream<int> get onUnreadNotificationCount => _unreadCountController.stream;

  bool get isChatConnected =>
      _chatConnection?.state == HubConnectionState.Connected;

  SignalRService({required this._tokenStorage, this._onTokenRefresh});

  Future<void> connect() async {
    final inFlight = _startFuture;
    if (inFlight != null) {
      if (_isConnectingAll) {
        return inFlight;
      }
      await inFlight;
    }

    _isConnectingAll = true;
    final future = _connectInternal();
    _startFuture = future;
    try {
      await future;
    } finally {
      if (identical(_startFuture, future)) {
        _startFuture = null;
        _isConnectingAll = false;
      }
    }
  }

  Future<void> _connectInternal() async {
    final gen = ++_connectionGeneration;
    await _stopHubs();
    if (gen != _connectionGeneration) return;

    final chat = HubConnectionBuilder()
        .withUrl(
          AppConfig.chatHubUrl,
          options: HttpConnectionOptions(accessTokenFactory: _readToken),
        )
        .withAutomaticReconnect()
        .build();

    chat.on('ReceiveMessage', (arguments) {
      if (gen != _connectionGeneration || !identical(_chatConnection, chat)) {
        return;
      }
      if (arguments != null && arguments.isNotEmpty) {
        final raw = arguments.first;
        if (raw is Map && !_messageController.isClosed) {
          _messageController.add(Map<String, dynamic>.from(raw));
        }
      }
    });

    for (final event in _eventNames) {
      chat.on(event, (arguments) {
        if (gen != _connectionGeneration || !identical(_chatConnection, chat)) {
          return;
        }
        final raw = arguments?.isNotEmpty == true ? arguments!.first : null;
        if (raw is Map && !_events.isClosed) {
          _events.add({
            'event': event,
            'payload': Map<String, dynamic>.from(raw),
          });
        }
      });
    }
    chat.onreconnecting(({error}) {
      if (identical(_chatConnection, chat)) {
        _setStatus(ChatConnectionStatus.reconnecting);
      }
    });
    chat.onclose(({error}) {
      if (identical(_chatConnection, chat)) {
        _setStatus(ChatConnectionStatus.offline);
      }
    });
    chat.onreconnected(({connectionId}) async {
      if (gen != _connectionGeneration || !identical(_chatConnection, chat)) {
        return;
      }
      await _rejoinAllConversations(chat);
      if (gen != _connectionGeneration || !identical(_chatConnection, chat)) {
        return;
      }
      _setStatus(ChatConnectionStatus.connected);
      if (!_reconnected.isClosed) _reconnected.add(null);
    });

    final notif = HubConnectionBuilder()
        .withUrl(
          AppConfig.notificationHubUrl,
          options: HttpConnectionOptions(accessTokenFactory: _readToken),
        )
        .withAutomaticReconnect()
        .build();

    notif.on('ReceiveNotification', (arguments) {
      if (arguments != null && arguments.isNotEmpty) {
        final count = int.tryParse(arguments.first.toString());
        if (count != null && !_unreadCountController.isClosed) {
          _unreadCountController.add(count);
        }
      }
    });

    _chatConnection = chat;
    _notificationConnection = notif;
    _setStatus(ChatConnectionStatus.connecting);
    notif.onreconnected(({connectionId}) {
      if (identical(_notificationConnection, notif) &&
          !_notificationReconnected.isClosed) {
        _notificationReconnected.add(null);
      }
    });

    // Connect both hubs best-effort; REST features still work even if sockets reconnect later.
    await Future.wait([
      _safeStart(chat, 'chatHub').then((started) async {
        if (started &&
            gen == _connectionGeneration &&
            identical(_chatConnection, chat) &&
            chat.state == HubConnectionState.Connected) {
          await _rejoinAllConversations(chat);
          _setStatus(ChatConnectionStatus.connected);
          if (!_reconnected.isClosed) _reconnected.add(null);
        } else if (gen == _connectionGeneration &&
            identical(_chatConnection, chat)) {
          _setStatus(ChatConnectionStatus.offline);
        }
      }),
      _safeStart(notif, 'notificationHub'),
    ]);
  }

  Future<bool> _safeStart(HubConnection conn, String label) async {
    if (conn.state != HubConnectionState.Disconnected) {
      return conn.state == HubConnectionState.Connected;
    }
    try {
      await conn.start();
      return conn.state == HubConnectionState.Connected;
    } catch (e) {
      debugPrint('SignalR $label start failed: $e');
      return false;
    }
  }

  Future<void> _rejoinAllConversations(HubConnection chat) async {
    if (!identical(_chatConnection, chat) ||
        chat.state != HubConnectionState.Connected) {
      return;
    }
    for (final convId in _joinedConversations.toList()) {
      if (!identical(_chatConnection, chat) ||
          chat.state != HubConnectionState.Connected) {
        break;
      }
      try {
        await chat.invoke('JoinConversation', args: <Object>[convId]);
      } catch (e) {
        debugPrint('SignalR rejoin conversation $convId failed: $e');
      }
    }
  }

  /// Starts [conn] only when it is in [HubConnectionState.Disconnected], serialized
  /// through [_startFuture] so concurrent callers never violate the HubConnection state machine.
  /// Returns `true` if this call performed the start + rejoin cycle.
  Future<bool> _ensureChatStarted(
    HubConnection conn, {
    required bool rethrowOnError,
  }) async {
    final inFlight = _startFuture;
    if (inFlight != null) {
      await inFlight;
    }

    if (!identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Disconnected) {
      return false;
    }

    final completer = Completer<void>();
    _startFuture = completer.future;
    Object? startError;
    StackTrace? startStackTrace;
    var started = false;

    try {
      await conn.start();
      if (identical(_chatConnection, conn) &&
          conn.state == HubConnectionState.Connected) {
        started = true;
        await _rejoinAllConversations(conn);
        _setStatus(ChatConnectionStatus.connected);
        if (!_reconnected.isClosed) _reconnected.add(null);
      }
    } catch (e, st) {
      debugPrint('SignalR chatHub start failed: $e');
      startError = e;
      startStackTrace = st;
    } finally {
      if (identical(_startFuture, completer.future)) {
        _startFuture = null;
      }
      completer.complete();
    }

    if (rethrowOnError && startError != null) {
      Error.throwWithStackTrace(startError, startStackTrace!);
    }
    return started;
  }

  static bool _isJwtExpiringSoon(String token) {
    final parts = token.split('.');
    if (parts.length != 3) return false;
    try {
      final normalized = base64Url.normalize(parts[1]);
      final payloadBytes = base64Url.decode(normalized);
      final payload = jsonDecode(utf8.decode(payloadBytes));
      if (payload is! Map) return false;
      final expRaw = payload['exp'];
      final int? expSeconds = switch (expRaw) {
        int v => v,
        num v => v.toInt(),
        String v => int.tryParse(v),
        _ => null,
      };
      if (expSeconds == null) return false;
      final expiry = DateTime.fromMillisecondsSinceEpoch(
        expSeconds * 1000,
        isUtc: true,
      );
      final threshold = DateTime.now().toUtc().add(const Duration(seconds: 60));
      return !expiry.isAfter(threshold);
    } catch (_) {
      return false;
    }
  }

  Future<String> _readToken() async {
    var token = await _tokenStorage.readAccessToken();
    if ((token == null || token.isEmpty || _isJwtExpiringSoon(token)) &&
        _onTokenRefresh != null) {
      try {
        await _onTokenRefresh();
        token = await _tokenStorage.readAccessToken();
      } catch (e) {
        debugPrint('SignalR token refresh failed: $e');
      }
    }
    return token ?? '';
  }

  Future<void> joinConversation(int conversationId) async {
    _joinedConversations.add(conversationId);
    final inFlight = _startFuture;
    if (inFlight != null) {
      await inFlight;
    }
    final conn = _chatConnection;
    if (conn == null) return;
    if (conn.state == HubConnectionState.Disconnected) {
      final didStartAndRejoin = await _ensureChatStarted(
        conn,
        rethrowOnError: false,
      );
      if (didStartAndRejoin) return;
    }
    if (identical(_chatConnection, conn) &&
        conn.state == HubConnectionState.Connected) {
      await conn.invoke('JoinConversation', args: <Object>[conversationId]);
    }
  }

  Future<void> leaveConversation(int conversationId) async {
    _joinedConversations.remove(conversationId);
    final conn = _chatConnection;
    if (conn != null && conn.state == HubConnectionState.Connected) {
      try {
        await conn.invoke('LeaveConversation', args: <Object>[conversationId]);
      } catch (e) {
        debugPrint('SignalR leave conversation $conversationId failed: $e');
      }
    }
  }

  Future<void> setActiveConversation(int id, bool active) async {
    final connection = _chatConnection;
    if (connection?.state == HubConnectionState.Connected) {
      await connection!.invoke('SetActiveConversation', args: [id, active]);
    }
  }

  Future<void> sendTyping(int id, bool typing) async {
    final connection = _chatConnection;
    if (connection?.state == HubConnectionState.Connected) {
      await connection!.invoke('SendTyping', args: [id, typing]);
    }
  }

  Future<void> sendMessage({
    required int conversationId,
    required String content,
    String? fileUrl,
    int type = 0,
  }) async {
    final inFlight = _startFuture;
    if (inFlight != null) {
      await inFlight;
    }
    final conn = _chatConnection;
    if (conn == null) {
      throw StateError('Chat connection is not initialized.');
    }
    if (conn.state == HubConnectionState.Disconnected) {
      await _ensureChatStarted(conn, rethrowOnError: true);
    }
    if (!identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Connected) {
      throw StateError('Chat connection is not connected.');
    }
    await conn.invoke(
      'SendMessage',
      args: <Object>[conversationId, content, fileUrl ?? '', type],
    );
  }

  Future<void> _stopHubs() async {
    final chat = _chatConnection;
    final notif = _notificationConnection;
    _chatConnection = null;
    _notificationConnection = null;

    chat?.off('ReceiveMessage');
    for (final event in _eventNames) {
      chat?.off(event);
    }
    notif?.off('ReceiveNotification');

    await Future.wait([
      if (chat != null) chat.stop().catchError((_) {}),
      if (notif != null) notif.stop().catchError((_) {}),
    ]);
  }

  Future<void> disconnect() async {
    _connectionGeneration++;
    _joinedConversations.clear();
    _startFuture = null;
    _isConnectingAll = false;
    await _stopHubs();
    _setStatus(ChatConnectionStatus.offline);
  }

  Future<void> dispose() async {
    await disconnect();
    await _events.close();
    await _status.close();
    await _reconnected.close();
    await _notificationReconnected.close();
    if (!_messageController.isClosed) {
      await _messageController.close();
    }
    if (!_unreadCountController.isClosed) {
      await _unreadCountController.close();
    }
  }
}
