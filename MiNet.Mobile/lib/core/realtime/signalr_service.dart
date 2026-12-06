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
  final HubConnection Function(String, Future<String> Function())
  _connectionFactory;
  final DateTime Function() _now;

  HubConnection? _chatConnection;
  HubConnection? _notificationConnection;
  final Set<int> _joinedConversations = <int>{};
  final Set<int> _acknowledgedJoins = <int>{};
  final Map<int, Future<void>> _joining = {};
  final Map<int, ({bool active, DateTime sentAt, Future<void> future})>
  _activeHints = {};
  final Map<int, int> _membershipVersions = {};

  Future<void>? _connectFuture;
  Future<void>? _startFuture;
  int _connectionGeneration = 0;
  int _roomEpoch = 0;

  final StreamController<Map<String, dynamic>> _messageController =
      StreamController<Map<String, dynamic>>.broadcast();
  final StreamController<int> _unreadCountController =
      StreamController<int>.broadcast();
  final StreamController<Map<String, dynamic>> _notificationEventController =
      StreamController<Map<String, dynamic>>.broadcast();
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
  Stream<Map<String, dynamic>> get onNotificationEvent =>
      _notificationEventController.stream;
  bool get isChatConnected =>
      _chatConnection?.state == HubConnectionState.Connected;

  SignalRService({
    required this._tokenStorage,
    this._onTokenRefresh,
    HubConnection Function(String, Future<String> Function())?
    connectionFactory,
    DateTime Function()? now,
  }) : _connectionFactory = connectionFactory ?? _createConnection,
       _now = now ?? DateTime.now;

  static HubConnection _createConnection(
    String url,
    Future<String> Function() readToken,
  ) => HubConnectionBuilder()
      .withUrl(
        url,
        options: HttpConnectionOptions(accessTokenFactory: readToken),
      )
      .withAutomaticReconnect()
      .build();

  Future<void> connect() async {
    final inFlight = _connectFuture;
    if (inFlight != null) return inFlight;
    final chatReady = Completer<void>();
    _startFuture = chatReady.future;
    final future = _connectInternal(chatReady);
    _connectFuture = future;
    try {
      await future;
    } finally {
      if (!chatReady.isCompleted) chatReady.complete();
      if (identical(_startFuture, chatReady.future)) _startFuture = null;
      if (identical(_connectFuture, future)) _connectFuture = null;
    }
  }

  Future<void> _connectInternal(Completer<void> chatReady) async {
    final gen = ++_connectionGeneration;
    await _stopHubs();
    if (gen != _connectionGeneration) return;
    final chat = _connectionFactory(AppConfig.chatHubUrl, _readToken);
    final notif = _connectionFactory(AppConfig.notificationHubUrl, _readToken);
    bool currentChat() =>
        gen == _connectionGeneration && identical(_chatConnection, chat);

    chat.on('ReceiveMessage', (arguments) {
      if (!currentChat()) return;
      final raw = arguments?.isNotEmpty == true ? arguments!.first : null;
      if (raw is Map && !_messageController.isClosed) {
        _messageController.add(Map<String, dynamic>.from(raw));
      }
    });
    for (final event in _eventNames) {
      chat.on(event, (arguments) {
        if (!currentChat()) return;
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
      if (!currentChat()) return;
      _resetRoomReadiness();
      _setStatus(ChatConnectionStatus.reconnecting);
    });
    chat.onclose(({error}) {
      if (!currentChat()) return;
      _resetRoomReadiness();
      _setStatus(ChatConnectionStatus.offline);
    });
    chat.onreconnected(({connectionId}) async {
      if (!currentChat()) return;
      _resetRoomReadiness();
      await _rejoinAllConversations(chat);
      if (!currentChat()) return;
      _setStatus(ChatConnectionStatus.connected);
      if (!_reconnected.isClosed) _reconnected.add(null);
    });
    notif.on('ReceiveNotification', (arguments) {
      if (gen != _connectionGeneration ||
          !identical(_notificationConnection, notif)) {
        return;
      }
      if (arguments != null && arguments.isNotEmpty) {
        final count = int.tryParse(arguments.first.toString());
        if (count != null && !_unreadCountController.isClosed) {
          _unreadCountController.add(count);
        }
      }
    });
    notif.on('ReceiveNotificationEvent', (arguments) {
      if (gen != _connectionGeneration ||
          !identical(_notificationConnection, notif)) {
        return;
      }
      final raw = arguments?.isNotEmpty == true ? arguments!.first : null;
      if (raw is Map && !_notificationEventController.isClosed) {
        _notificationEventController.add(Map<String, dynamic>.from(raw));
      }
    });
    notif.onreconnected(({connectionId}) {
      if (gen == _connectionGeneration &&
          identical(_notificationConnection, notif) &&
          !_notificationReconnected.isClosed) {
        _notificationReconnected.add(null);
      }
    });
    _chatConnection = chat;
    _notificationConnection = notif;
    _setStatus(ChatConnectionStatus.connecting);

    // Notification startup must not hold chat invocations or room readiness.
    final startingChat = _safeStart(chat, 'chatHub')
        .then((started) async {
          if (!currentChat()) return;
          if (started && chat.state == HubConnectionState.Connected) {
            await _rejoinAllConversations(chat);
            if (!currentChat()) return;
            _setStatus(ChatConnectionStatus.connected);
            if (!_reconnected.isClosed) _reconnected.add(null);
          } else {
            _setStatus(ChatConnectionStatus.offline);
          }
        })
        .whenComplete(() {
          if (!chatReady.isCompleted) chatReady.complete();
          if (identical(_startFuture, chatReady.future)) _startFuture = null;
        });
    unawaited(_safeStart(notif, 'notificationHub'));
    await startingChat;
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

  void _resetRoomReadiness() {
    _roomEpoch++;
    _acknowledgedJoins.clear();
    _joining.clear();
    _activeHints.clear();
  }

  Future<void> _joinRoom(HubConnection conn, int id) async {
    if (_acknowledgedJoins.contains(id)) return;
    final existing = _joining[id];
    if (existing != null) return existing;
    final epoch = _roomEpoch;
    final membership = _membershipVersions[id] ?? 0;
    final pending = () async {
      await conn.invoke('JoinConversation', args: <Object>[id]);
      if (!identical(_chatConnection, conn) ||
          conn.state != HubConnectionState.Connected ||
          epoch != _roomEpoch ||
          membership != (_membershipVersions[id] ?? 0) ||
          !_joinedConversations.contains(id)) {
        throw StateError('Chat room changed while joining. Retry the room.');
      }
      _acknowledgedJoins.add(id);
    }();
    _joining[id] = pending;
    try {
      await pending;
    } finally {
      if (identical(_joining[id], pending)) _joining.remove(id);
    }
  }

  Future<void> _rejoinAllConversations(HubConnection chat) async {
    for (final id in _joinedConversations.toList()) {
      if (!identical(_chatConnection, chat) ||
          chat.state != HubConnectionState.Connected) {
        break;
      }
      try {
        await _joinRoom(chat, id);
      } catch (e) {
        debugPrint('SignalR rejoin conversation $id failed: $e');
      }
    }
  }

  /// Serializes chat start independently of notification startup.
  Future<bool> _ensureChatStarted(
    HubConnection conn, {
    required bool rethrowOnError,
  }) async {
    final inFlight = _startFuture;
    if (inFlight != null) await inFlight;
    if (!identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Disconnected) {
      return false;
    }
    final completer = Completer<void>();
    _startFuture = completer.future;
    var started = false;
    try {
      await conn.start();
      if (identical(_chatConnection, conn) &&
          conn.state == HubConnectionState.Connected) {
        _resetRoomReadiness();
        started = true;
        await _rejoinAllConversations(conn);
        if (!identical(_chatConnection, conn)) return false;
        _setStatus(ChatConnectionStatus.connected);
        if (!_reconnected.isClosed) _reconnected.add(null);
      }
    } catch (e) {
      debugPrint('SignalR chatHub start failed: $e');
      if (rethrowOnError) rethrow;
    } finally {
      if (identical(_startFuture, completer.future)) _startFuture = null;
      completer.complete();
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
    final gen = _connectionGeneration;
    final membership = _membershipVersions[conversationId] ?? 0;
    final inFlight = _startFuture;
    if (inFlight != null) await inFlight;
    if (gen != _connectionGeneration ||
        membership != (_membershipVersions[conversationId] ?? 0) ||
        !_joinedConversations.contains(conversationId)) {
      throw StateError('Chat room changed while joining. Retry the room.');
    }
    final conn = _chatConnection;
    if (conn == null) throw StateError('Chat connection is not initialized.');
    if (conn.state == HubConnectionState.Disconnected) {
      await _ensureChatStarted(conn, rethrowOnError: false);
    }
    if (!identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Connected) {
      throw StateError('Chat connection is not connected.');
    }
    await _joinRoom(conn, conversationId);
  }

  Future<void> leaveConversation(int conversationId) async {
    _joinedConversations.remove(conversationId);
    _membershipVersions.update(conversationId, (v) => v + 1, ifAbsent: () => 1);
    _acknowledgedJoins.remove(conversationId);
    _joining.remove(conversationId);
    _activeHints.remove(conversationId);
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
    if (connection?.state != HubConnectionState.Connected) return;
    final previous = _activeHints[id];
    final now = _now();
    // Active hints have a 45 second server lease; preserve the 20 second renewal.
    if (previous != null &&
        previous.active == active &&
        (!active ||
            now.difference(previous.sentAt) < const Duration(seconds: 20))) {
      return previous.future;
    }
    final future = connection!
        .invoke('SetActiveConversation', args: [id, active])
        .then((_) {});
    _activeHints[id] = (active: active, sentAt: now, future: future);
    try {
      await future;
    } catch (_) {
      if (identical(_activeHints[id]?.future, future)) _activeHints.remove(id);
      rethrow;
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
    final gen = _connectionGeneration;
    final membership = _membershipVersions[conversationId] ?? 0;
    final inFlight = _startFuture;
    if (inFlight != null) await inFlight;
    if (gen != _connectionGeneration ||
        membership != (_membershipVersions[conversationId] ?? 0)) {
      throw StateError('Chat room changed before sending. Retry the room.');
    }
    final conn = _chatConnection;
    if (conn == null) throw StateError('Chat connection is not initialized.');
    if (conn.state == HubConnectionState.Disconnected) {
      await _ensureChatStarted(conn, rethrowOnError: true);
    }
    if (!identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Connected) {
      throw StateError('Chat connection is not connected.');
    }
    if (!_joinedConversations.contains(conversationId)) {
      throw StateError('Join the conversation before sending a message.');
    }
    await _joinRoom(conn, conversationId);
    if (gen != _connectionGeneration ||
        membership != (_membershipVersions[conversationId] ?? 0) ||
        !_joinedConversations.contains(conversationId) ||
        !_acknowledgedJoins.contains(conversationId) ||
        !identical(_chatConnection, conn) ||
        conn.state != HubConnectionState.Connected) {
      throw StateError('Chat room is not ready. Retry the conversation.');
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
    _resetRoomReadiness();
    chat?.off('ReceiveMessage');
    for (final event in _eventNames) {
      chat?.off(event);
    }
    notif?.off('ReceiveNotification');
    notif?.off('ReceiveNotificationEvent');
    await Future.wait([
      if (chat != null) chat.stop().catchError((_) {}),
      if (notif != null) notif.stop().catchError((_) {}),
    ]);
  }

  Future<void> disconnect() async {
    _connectionGeneration++;
    _joinedConversations.clear();
    _membershipVersions.clear();
    _startFuture = null;
    _connectFuture = null;
    await _stopHubs();
    _setStatus(ChatConnectionStatus.offline);
  }

  Future<void> dispose() async {
    await disconnect();
    await _events.close();
    await _status.close();
    await _reconnected.close();
    await _notificationReconnected.close();
    if (!_messageController.isClosed) await _messageController.close();
    if (!_unreadCountController.isClosed) await _unreadCountController.close();
    if (!_notificationEventController.isClosed) {
      await _notificationEventController.close();
    }
  }
}
