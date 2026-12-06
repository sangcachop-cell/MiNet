import 'dart:async';
import 'dart:convert';

import 'package:flutter/foundation.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/realtime/signalr_service.dart';
import '../models/chat_models.dart';
import '../services/chat_repository.dart';

class _Room {
  List<ChatMessage> messages = [];
  bool hasMore = false;
  bool loading = false;
  bool loadingOlder = false;
  bool syncing = false;
  bool historyLoaded = false;
  int coveredId = 0;
  String? error;
  int readAck = 0;
  int pendingRead = 0;
  bool reading = false;
}

/// Conversation summaries own unread counts; message events never increment them.
class ChatProvider extends ChangeNotifier {
  final ChatRepository _repository;
  final SignalRService _signalR;
  final List<StreamSubscription<dynamic>> _subscriptions = [];
  final Map<int, _Room> _rooms = {};
  final Map<int, String> _drafts = {};
  final Map<int, Map<int, String>> _typing = {};
  final Map<String, Timer> _typingTimers = {};
  final Map<int, int> _versions = {};
  final Map<int, int> _removedVersions = {};
  final Map<int, int> _removals = {};
  final Map<int, int> _summaryRequests = {};
  // Keep accepted state across list replacement, independently of visible pagination.
  final Map<int, ConversationSummary> _summaryCache = {};
  final Map<int, ChatMessage> _messageCache = {};
  final Map<int, Map<String, int>> _fieldVersions = {};
  final Set<int> _reconciling = {};
  int _fieldVersion = 0;
  int _listRequest = 0;
  List<ConversationSummary> _conversations = [];
  int _generation = 0;
  int _eventVersion = 0;
  int _totalUnread = 0;
  int _nextSkip = 0;
  int _currentUserId = 0;
  int? _activeId;
  bool _foreground = true;
  bool _roomVisible = false;
  bool _atLatest = true;
  bool _disposed = false;
  bool _loading = false;
  bool _hasLoaded = false;
  bool _hasMoreConversations = false;
  bool _sending = false;
  String? _error;
  String _query = '';
  Future<void>? _resyncFuture;
  Future<void>? _closeFuture;

  ChatProvider({required this._repository, required SignalRService signalR})
    : _signalR = signalR {
    _subscriptions.addAll([
      signalR.onReceiveMessage.listen(_receiveMessage),
      signalR.onConversationUpdated.listen(_conversationUpdated),
      signalR.onMessageUpdated.listen(_receiveMessage),
      signalR.onMessageDeleted.listen(_receiveMessage),
      signalR.onMessagesRead.listen(_readReceipt),
      signalR.onUserTyping.listen(_typingEvent),
      signalR.onUserPresenceChanged.listen(_presenceEvent),
      signalR.onConversationRemoved.listen(_removed),
      signalR.onChatReconnected.listen((_) => unawaited(resync())),
      signalR.onChatConnectionStatus.listen((status) {
        if (status != ChatConnectionStatus.connected) {
          _roomVisible = false;
          _clearTyping();
        }
        _notify();
      }),
    ]);
  }

  List<ConversationSummary> get conversations =>
      List.unmodifiable(_conversations);
  bool get isLoadingConversations => _loading;
  bool get hasLoadedConversations => _hasLoaded;
  bool get hasMoreConversations => _hasMoreConversations;
  int get totalUnreadCount => _totalUnread;
  String? get error => _error;
  bool get isSending => _sending;
  int? get activeConversationId => _activeId;
  ChatConnectionStatus get connectionStatus => _signalR.chatStatus;
  bool get isConnected => _signalR.isChatConnected;
  bool get isAppForeground => _foreground;
  List<ChatMessage> messagesFor(int id) =>
      List.unmodifiable(_rooms[id]?.messages ?? const <ChatMessage>[]);
  bool isLoadingMessages(int id) => _rooms[id]?.loading ?? false;
  bool isLoadingOlderMessages(int id) => _rooms[id]?.loadingOlder ?? false;
  bool hasMoreMessages(int id) => _rooms[id]?.hasMore ?? false;
  String? roomError(int id) => _rooms[id]?.error;
  List<String> typingNames(int id) =>
      List.unmodifiable(_typing[id]?.values ?? const <String>[]);
  String draftFor(int id) => _drafts[id] ?? '';
  void saveDraft(int id, String text) => _drafts[id] = text;

  void setCurrentUser(int id) {
    if (_currentUserId != 0 && _currentUserId != id) reset();
    _currentUserId = id;
  }

  ConversationSummary? conversationById(int id) => _summaryCache[id];

  Future<ConversationSummary?> getConversation(int id) => _getConversation(id);

  Future<ConversationSummary?> _getConversation(
    int id, {
    bool reconcile = true,
  }) async {
    final gen = _generation;
    final removal = _removals[id];
    final snapshot = _snapshot(id);
    final request = (_summaryRequests[id] ?? 0) + 1;
    _summaryRequests[id] = request;
    bool current() =>
        _valid(gen) &&
        _summaryRequests[id] == request &&
        _removals[id] == removal;
    try {
      final value = await _repository.getConversation(id);
      if (!current()) return null;
      // A successful request started after removal confirms a new membership.
      _removedVersions.remove(id);
      _upsert(value, snapshot: snapshot, reconcile: reconcile);
      _notify();
      return conversationById(id);
    } catch (error) {
      if (current()) {
        _error = friendlyError(error);
        _notify();
      }
      return null;
    }
  }

  Future<void> loadConversations({bool loadMore = false, String? query}) async {
    if (_loading && loadMore) return;
    final search = query?.trim() ?? (loadMore ? _query : '');
    final gen = _generation;
    final request = ++_listRequest;
    final version = _eventVersion;
    final snapshots = {for (final id in _summaryCache.keys) id: _snapshot(id)};
    _query = search;
    bool current() => _valid(gen) && request == _listRequest;
    final skip = loadMore ? _nextSkip : 0;
    _loading = true;
    _error = null;
    _notify();
    try {
      final page = await _repository.getConversationPage(
        skip: skip,
        query: search,
      );
      if (!current()) return;
      final live = _conversations
          .where((c) => (_versions[c.id] ?? 0) > version)
          .toList();
      if (!loadMore) _conversations = [];
      for (final item in page.items) {
        if ((_removedVersions[item.id] ?? -1) > version) {
          continue;
        }
        // Only a response requested after the removal can restore membership.
        _removedVersions.remove(item.id);
        _upsert(item, snapshot: snapshots[item.id] ?? const {});
      }
      for (final item in live) {
        // Re-add accepted values without merging a second stale snapshot.
        if (!_conversations.any((c) => c.id == item.id)) {
          _conversations.add(item);
        }
      }
      _sortConversations();
      if (_eventVersion == version) _totalUnread = page.totalUnreadCount;
      _nextSkip = skip + page.items.length;
      _hasMoreConversations = page.hasMore && page.items.isNotEmpty;
      _hasLoaded = true;
    } catch (error) {
      if (current()) _error = friendlyError(error);
    } finally {
      if (current()) {
        _loading = false;
        _notify();
      }
    }
  }

  Future<List<ConversationMember>> getFriends() => _repository.getFriends();

  Future<PagedMessages> searchMessages(
    int conversationId,
    String query, {
    int skip = 0,
    int take = 50,
  }) => _repository.getMessages(
    conversationId,
    query: query.trim(),
    skip: skip,
    take: take,
  );

  Future<void> openConversation(int id) async {
    final gen = _generation;
    final closing = _closeFuture;
    if (closing != null) await closing;
    if (!_valid(gen) || _removedVersions.containsKey(id)) return;
    final previous = _activeId;
    if (previous != null && previous != id) await closeConversation(previous);
    if (!_valid(gen) || _removedVersions.containsKey(id)) return;
    _activeId = id;
    _roomVisible = false;
    _atLatest = true;
    final room = _rooms.putIfAbsent(id, _Room.new);
    room.loading = true;
    room.error = null;
    _notify();
    try {
      // Load HTTP history even if SignalR is offline or join fails.
      Object? joinError;
      try {
        await _signalR.joinConversation(id);
      } catch (error) {
        joinError = error;
      }
      if (!_valid(gen) || _rooms[id] != room) return;
      if (!room.historyLoaded) {
        await _loadInitialHistory(id, room, gen);
      } else {
        await _syncRoom(id, room, gen, skipJoin: joinError == null);
      }
      if (!_valid(gen) || _rooms[id] != room) return;
      final summary = conversationById(id);
      room.readAck = _max(room.readAck, summary?.lastReadMessageId ?? 0);
      if (joinError != null && _signalR.isChatConnected) {
        room.error = friendlyError(joinError);
      }
    } catch (error) {
      if (_valid(gen) && _rooms[id] == room) room.error = friendlyError(error);
    } finally {
      if (_valid(gen) && _rooms[id] == room) {
        room.loading = false;
        _notify();
      }
    }
  }

  Future<void> loadOlderMessages(int id) async {
    final room = _rooms[id];
    if (room == null ||
        room.loading ||
        room.loadingOlder ||
        !room.hasMore ||
        room.messages.isEmpty) {
      return;
    }
    final gen = _generation;
    room.loadingOlder = true;
    room.error = null;
    _notify();
    try {
      final page = await _repository.getMessages(
        id,
        beforeId: room.messages.first.id,
      );
      if (!_valid(gen) || _rooms[id] != room) return;
      room.messages = _merge(page.items, room.messages);
      room.hasMore = page.hasMore && page.items.isNotEmpty;
    } catch (error) {
      if (_valid(gen) && _rooms[id] == room) room.error = friendlyError(error);
    } finally {
      if (_valid(gen) && _rooms[id] == room) {
        room.loadingOlder = false;
        _notify();
      }
    }
  }

  Future<void> _loadInitialHistory(int id, _Room room, int gen) async {
    if (room.syncing) return;
    room.syncing = true;
    room.loading = true;
    room.error = null;
    _notify();
    try {
      final page = await _repository.getMessages(id);
      if (!_valid(gen) || _rooms[id] != room) return;
      final oldest = page.items.isEmpty
          ? null
          : page.items
                .map((message) => message.id)
                .reduce((a, b) => a < b ? a : b);
      final liveWindow = room.messages
          .where(
            (message) => oldest == null
                ? message.id > (page.latestMessageId ?? 0)
                : message.id >= oldest,
          )
          .toList();
      room.messages = _merge(page.items, liveWindow);
      room.coveredId =
          page.latestMessageId ?? (page.items.isEmpty ? 0 : page.items.last.id);
      room.historyLoaded = true;
      room.hasMore = page.hasMore;
    } finally {
      if (_valid(gen) && _rooms[id] == room) {
        room.syncing = false;
        room.loading = false;
        _notify();
      }
    }
  }

  /// Drain a fixed ID range; live events cannot advance the HTTP recovery cursor.
  Future<void> _syncRoom(
    int id,
    _Room room,
    int gen, {
    bool skipJoin = false,
  }) async {
    if (room.syncing) return;
    if (!room.historyLoaded) {
      if (room.loading) return;
      Object? joinError;
      if (!skipJoin) {
        try {
          await _signalR.joinConversation(id);
        } catch (error) {
          joinError = error;
        }
      }
      if (!_valid(gen) || _rooms[id] != room) return;
      await _loadInitialHistory(id, room, gen);
      if (joinError != null && _signalR.isChatConnected) {
        throw joinError;
      }
      return;
    }
    room.syncing = true;
    final cachedThrough = room.coveredId;
    final cachedStart = room.messages.isEmpty ? 0 : room.messages.first.id - 1;
    var cursor = room.coveredId;
    int? through;
    Object? joinError;
    try {
      // A transport reconnect can succeed while this room's Join fails.
      if (_activeId == id && !skipJoin) {
        _roomVisible = false;
        try {
          await _signalR.joinConversation(id);
        } catch (error) {
          joinError = error;
        }
        if (!_valid(gen) ||
            _rooms[id] != room ||
            _activeId != id ||
            _removedVersions.containsKey(id)) {
          return;
        }
      }
      while (_valid(gen) && _rooms[id] == room) {
        final page = await _repository.getMessages(
          id,
          afterId: cursor,
          throughId: through,
        );
        if (!_valid(gen) || _rooms[id] != room) return;
        through ??= page.latestMessageId;
        room.messages = _merge(page.items, room.messages);
        final next =
            page.nextAfterId ??
            (page.items.isEmpty ? cursor : page.items.last.id);
        room.coveredId = _max(room.coveredId, next);
        _notify();
        if (!page.hasMore) {
          room.coveredId = _max(room.coveredId, through ?? next);
          break;
        }
        if (next <= cursor) throw StateError('History did not advance');
        cursor = next;
      }
      // Edits and deletions can affect any cached message while disconnected.
      cursor = cachedStart;
      while (cursor < cachedThrough && _valid(gen) && _rooms[id] == room) {
        final page = await _repository.getMessages(
          id,
          afterId: cursor,
          throughId: cachedThrough,
        );
        if (!_valid(gen) || _rooms[id] != room) return;
        room.messages = _merge(room.messages, page.items);
        if (!page.hasMore) break;
        final next =
            page.nextAfterId ??
            (page.items.isEmpty ? cursor : page.items.last.id);
        if (next <= cursor) throw StateError('History did not advance');
        cursor = next;
      }
      if (_valid(gen) && _rooms[id] == room) {
        room.error = joinError != null && _signalR.isChatConnected
            ? friendlyError(joinError)
            : null;
      }
    } finally {
      room.syncing = false;
    }
  }

  Future<void> resync() {
    final pending = _resyncFuture;
    if (pending != null) return pending;
    final future = _resync();
    _resyncFuture = future;
    return future.whenComplete(() {
      if (identical(_resyncFuture, future)) _resyncFuture = null;
    });
  }

  Future<void> _resync() async {
    final gen = _generation;
    await loadConversations();
    for (final entry in _rooms.entries.toList()) {
      if (!_valid(gen)) return;
      try {
        await _syncRoom(entry.key, entry.value, gen);
      } catch (error) {
        if (_valid(gen) && _rooms[entry.key] == entry.value) {
          entry.value.error = friendlyError(error);
        }
      }
    }
    if (_valid(gen)) {
      await _sendActive();
      _notify();
    }
  }

  Future<void> reconnect() async {
    if (_signalR.chatStatus == ChatConnectionStatus.connecting ||
        _signalR.chatStatus == ChatConnectionStatus.reconnecting) {
      return;
    }
    await _signalR.connect();
    if (!_signalR.isChatConnected) {
      _error = 'Chat is offline. Check your connection and try again.';
      _notify();
      return;
    }
    await resync();
  }

  void setAppForeground(bool foreground) {
    _foreground = foreground;
    unawaited(_sendActive());
    if (!foreground) {
      _clearTyping();
      unawaited(sendTyping(false));
    } else if (_activeId != null) {
      unawaited(resync());
    }
  }

  void setRoomVisible(int id, bool visible, {bool atLatest = true}) {
    if (_activeId != id) return;
    final wasVisible = _roomVisible;
    _roomVisible = visible;
    _atLatest = atLatest;
    unawaited(_sendActive());
    if (!visible && wasVisible) unawaited(sendTyping(false));
  }

  Future<void> _sendActive() async {
    final id = _activeId;
    if (id == null) return;
    try {
      await _signalR.setActiveConversation(id, _foreground && _roomVisible);
    } catch (_) {
      /* Retried on reconnect. */
    }
  }

  /// The room invokes this only after the latest messages have been laid out.
  Future<void> markVisibleRead(int id) async {
    final room = _rooms[id];
    if (room == null ||
        _activeId != id ||
        !_foreground ||
        !_roomVisible ||
        !_atLatest ||
        room.messages.isEmpty) {
      return;
    }
    room.pendingRead = _max(room.pendingRead, room.messages.last.id);
    if (room.reading || room.pendingRead <= room.readAck) return;
    room.reading = true;
    final gen = _generation;
    try {
      while (_valid(gen) &&
          _activeId == id &&
          _foreground &&
          _roomVisible &&
          _atLatest &&
          room.pendingRead > room.readAck) {
        final target = room.pendingRead;
        final receipt = await _repository.markRead(id, target);
        if (!_valid(gen) || _rooms[id] != room) return;
        room.readAck = _max(room.readAck, target);
        _readReceipt({
          ...receipt,
          'conversationId': id,
          'userId': _currentUserId,
          'lastReadMessageId': room.readAck,
        });
      }
    } catch (_) {
      // Keep the cursor pending; the next visible frame or reconnect retries it.
    } finally {
      room.reading = false;
    }
  }

  Future<void> closeConversation(int id) {
    if (_activeId != id) return _closeFuture ?? Future<void>.value();
    final closing = _closeConversation(id);
    _closeFuture = closing;
    return closing.whenComplete(() {
      if (identical(_closeFuture, closing)) _closeFuture = null;
    });
  }

  Future<void> _closeConversation(int id) async {
    _activeId = null;
    _roomVisible = false;
    _clearTyping(id);
    try {
      await _signalR.setActiveConversation(id, false);
      await _signalR.sendTyping(id, false);
    } catch (_) {
      /* Offline. */
    }
    await _signalR.leaveConversation(id);
    _notify();
  }

  Future<void> sendTyping(bool typing) async {
    final id = _activeId;
    if (id == null || (typing && (!_foreground || !_roomVisible))) return;
    try {
      await _signalR.sendTyping(id, typing);
    } catch (_) {
      /* Typing is ephemeral. */
    }
  }

  Future<void> sendText(int id, String content) async {
    if (content.trim().isEmpty) return;
    await _send(id, content.trim());
  }

  Future<void> _send(
    int id,
    String content, {
    String? url,
    int type = ChatMessageType.text,
  }) async {
    if (_sending) throw StateError('A message is already being sent.');
    if (!_signalR.isChatConnected) {
      throw StateError(
        'Chat is offline. Your draft is saved. Reconnect and retry.',
      );
    }
    final gen = _generation;
    _sending = true;
    _notify();
    try {
      await _signalR.sendMessage(
        conversationId: id,
        content: content,
        fileUrl: url,
        type: type,
      );
      if (_valid(gen)) _drafts.remove(id);
    } finally {
      if (_valid(gen)) {
        _sending = false;
        _notify();
      }
    }
  }

  Future<void> _attachment(
    int id,
    String name,
    String caption,
    int type, {
    String? path,
    List<int>? bytes,
  }) async {
    if (_sending) throw StateError('A message is already being sent.');
    if (!_signalR.isChatConnected) {
      throw StateError(
        'Chat is offline. Your attachment is kept. Reconnect and retry.',
      );
    }
    final gen = _generation;
    _sending = true;
    _notify();
    try {
      final uploaded = bytes != null
          ? await _repository.uploadFileBytes(bytes: bytes, fileName: name)
          : await _repository.uploadFile(filePath: path!, fileName: name);
      if (!_valid(gen)) return;
      await _signalR.sendMessage(
        conversationId: id,
        content: caption.trim(),
        fileUrl: uploaded.url,
        type: type,
      );
      if (_valid(gen)) _drafts.remove(id);
    } finally {
      if (_valid(gen)) {
        _sending = false;
        _notify();
      }
    }
  }

  Future<void> sendImage(
    int id,
    String path,
    String name, {
    String caption = '',
  }) => _attachment(id, name, caption, ChatMessageType.image, path: path);
  Future<void> sendImageBytes(
    int id,
    List<int> bytes,
    String name, {
    String caption = '',
  }) => _attachment(id, name, caption, ChatMessageType.image, bytes: bytes);
  Future<void> sendFile(
    int id,
    String path,
    String name, {
    String caption = '',
  }) => _attachment(id, name, caption, ChatMessageType.file, path: path);
  Future<void> sendFileBytes(
    int id,
    List<int> bytes,
    String name, {
    String caption = '',
  }) => _attachment(id, name, caption, ChatMessageType.file, bytes: bytes);

  Future<ConversationSummary> startPrivateChat(int targetUserId) async {
    final gen = _generation;
    final value = await _repository.startPrivateChat(targetUserId);
    if (_valid(gen)) {
      _removedVersions.remove(value.id);
      _upsert(value);
      _notify();
    }
    return value;
  }

  Future<ConversationSummary> createGroup(String title, List<int> ids) async {
    final gen = _generation;
    final value = await _repository.createGroup(title: title, memberIds: ids);
    if (_valid(gen)) {
      _removedVersions.remove(value.id);
      _upsert(value);
      _notify();
    }
    return value;
  }

  Future<void> setMute(int id, bool muted) async {
    final gen = _generation;
    final removal = _removals[id];
    final snapshot = _snapshot(id);
    final value = await _repository.setMute(id, muted);
    if (_valid(gen) && _removals[id] == removal) {
      _upsert(value, snapshot: snapshot);
      _notify();
    }
  }

  Future<void> editMessage(int id, String content) async {
    final gen = _generation;
    final value = await _repository.editMessage(id, content.trim());
    if (_valid(gen)) _receive(value);
  }

  Future<void> deleteMessage(ChatMessage message) async {
    final gen = _generation;
    await _repository.deleteMessage(message.id);
    if (!_valid(gen)) return;
    _receive(
      ChatMessage(
        id: message.id,
        conversationId: message.conversationId,
        senderId: message.senderId,
        senderName: message.senderName,
        content: '',
        type: message.type,
        dateSent: message.dateSent,
        isDeleted: true,
      ),
    );
  }

  Future<void> renameGroup(int id, String title) async {
    final gen = _generation;
    final removal = _removals[id];
    final snapshot = _snapshot(id);
    final value = await _repository.renameGroup(id, title);
    if (_valid(gen) && _removals[id] == removal) {
      _upsert(value, snapshot: snapshot);
      _notify();
    }
  }

  Future<void> addMembers(int id, List<int> ids) async {
    final gen = _generation;
    final removal = _removals[id];
    final snapshot = _snapshot(id);
    final value = await _repository.addMembers(id, ids);
    if (_valid(gen) && _removals[id] == removal) {
      _upsert(value, snapshot: snapshot);
      _notify();
    }
  }

  Future<void> transferOwnership(int id, int userId) async {
    final gen = _generation;
    final removal = _removals[id];
    final snapshot = _snapshot(id);
    final value = await _repository.transferOwnership(id, userId);
    if (_valid(gen) && _removals[id] == removal) {
      _upsert(value, snapshot: snapshot);
      _notify();
    }
  }

  Future<void> removeMember(int id, int userId) async {
    final gen = _generation;
    final removal = _removals[id];
    await _repository.removeMember(id, userId);
    if (_valid(gen) && _removals[id] == removal) await getConversation(id);
  }

  Future<void> leaveConversation(int id) async {
    final gen = _generation;
    final removal = _removals[id];
    await _repository.leaveConversation(id);
    if (_valid(gen) && _removals[id] == removal) {
      await closeConversation(id);
      _removed({'conversationId': id});
    }
  }

  String seenLabel(int id, ChatMessage message) {
    final others =
        conversationById(id)?.members
            .where((m) => m.userId != _currentUserId && !m.isDeleted)
            .toList() ??
        [];
    final seen = others
        .where((m) => (m.lastReadMessageId ?? 0) >= message.id)
        .length;
    if (seen == 0) return 'Sent';
    return conversationById(id)?.isGroup == true
        ? 'Seen by $seen of ${others.length}'
        : 'Seen';
  }

  void _receiveMessage(Map<String, dynamic> data) =>
      _receive(ChatMessage.fromJson(data));
  void _receive(ChatMessage message) {
    if (_disposed ||
        message.id <= 0 ||
        _removedVersions.containsKey(message.conversationId)) {
      return;
    }
    final previous = _messageCache[message.id];
    if (previous != null &&
        !previous.isDeleted &&
        !message.isDeleted &&
        previous.dateEdited == message.dateEdited &&
        _messageSignature(previous) != _messageSignature(message)) {
      _scheduleReconcile(message.conversationId);
    }
    message = _rememberMessage(message);
    _versions[message.conversationId] = ++_eventVersion;
    final room = _rooms[message.conversationId];
    if (room != null) room.messages = _merge(room.messages, [message]);
    final summary = conversationById(message.conversationId);
    if (summary != null && (summary.lastMessage?.id ?? 0) <= message.id) {
      _upsert(summary.copyWith(lastMessage: message));
    }
    _notify();
  }

  void _conversationUpdated(Map<String, dynamic> data) {
    if (_disposed) return;
    final value = ConversationSummary.fromJson(data);
    if (value.id <= 0) return;
    final current = conversationById(value.id);
    final staleRead =
        (value.lastReadMessageId ?? 0) < (current?.lastReadMessageId ?? 0);
    _removedVersions.remove(value.id);
    _versions[value.id] = ++_eventVersion;
    _upsert(value);
    if (!staleRead && data['totalUnreadCount'] is num) {
      _totalUnread = (data['totalUnreadCount'] as num).toInt();
    }
    _notify();
  }

  void _readReceipt(Map<String, dynamic> data) {
    if (_disposed) return;
    final id = (data['conversationId'] as num?)?.toInt() ?? 0;
    final user = (data['userId'] as num?)?.toInt() ?? 0;
    final cursor = (data['lastReadMessageId'] as num?)?.toInt() ?? 0;
    final current = conversationById(id);
    if (current == null) return;
    _versions[id] = ++_eventVersion;
    final members = current.members
        .map(
          (member) =>
              member.userId == user && cursor > (member.lastReadMessageId ?? 0)
              ? member.copyWith(lastReadMessageId: cursor)
              : member,
        )
        .toList();
    var next = current.copyWith(members: members);
    if (user == _currentUserId && cursor >= (current.lastReadMessageId ?? 0)) {
      final room = _rooms[id];
      if (room != null) room.readAck = _max(room.readAck, cursor);
      final unread = (current.lastMessage?.id ?? 0) <= cursor
          ? 0
          : current.unreadCount;
      _totalUnread = _max(0, _totalUnread - current.unreadCount + unread);
      next = next.copyWith(lastReadMessageId: cursor, unreadCount: unread);
    }
    _upsert(next);
    _notify();
  }

  void _typingEvent(Map<String, dynamic> data) {
    if (_disposed) return;
    final id = (data['conversationId'] as num?)?.toInt() ?? 0;
    final user = (data['userId'] as num?)?.toInt() ?? 0;
    if (user == _currentUserId || id != _activeId) return;
    final key = '$id:$user';
    _typingTimers.remove(key)?.cancel();
    final names = _typing.putIfAbsent(id, () => {});
    if (data['isTyping'] == true) {
      names[user] = (data['userName'] ?? data['name'] ?? 'Someone').toString();
      _typingTimers[key] = Timer(const Duration(seconds: 5), () {
        _typingTimers.remove(key);
        names.remove(user);
        _notify();
      });
    } else {
      names.remove(user);
    }
    _notify();
  }

  void _presenceEvent(Map<String, dynamic> data) {
    final id = (data['userId'] as num?)?.toInt();
    if (_disposed || id == null) return;
    for (final c in _conversations.toList()) {
      _upsert(
        c.copyWith(
          members: c.members
              .map(
                (m) => m.userId == id
                    ? m.copyWith(isOnline: data['isOnline'] == true)
                    : m,
              )
              .toList(),
        ),
      );
    }
    _notify();
  }

  void _removed(Map<String, dynamic> data) {
    final id = (data['conversationId'] as num?)?.toInt();
    if (_disposed || id == null) return;
    final current = conversationById(id);
    _versions[id] = ++_eventVersion;
    _removedVersions[id] = _eventVersion;
    _removals[id] = (_removals[id] ?? 0) + 1;
    final serverTotal = (data['totalUnreadCount'] as num?)?.toInt();
    _totalUnread = serverTotal == null
        ? _max(0, _totalUnread - (current?.unreadCount ?? 0))
        : _max(0, serverTotal);
    _conversations.removeWhere((c) => c.id == id);
    _summaryCache.remove(id);
    _fieldVersions.remove(id);
    _messageCache.removeWhere((_, m) => m.conversationId == id);
    _rooms.remove(id);
    _drafts.remove(id);
    _clearTyping(id);
    if (_activeId == id) {
      _activeId = null;
      _roomVisible = false;
    }
    _notify();
  }

  Map<String, int> _snapshot(int id) => Map.of(_fieldVersions[id] ?? const {});

  Map<String, String> _fields(ConversationSummary value) => {
    'title': jsonEncode([value.title, value.isGroup]),
    'mute': '${value.isMuted}',
    'membership': jsonEncode([
      value.myRole,
      value.members
          .map(
            (m) => [
              m.userId,
              m.name,
              m.userName,
              m.profilePictureUrl,
              m.isDeleted,
              m.joinedDate?.toIso8601String(),
              m.role,
            ],
          )
          .toList(),
    ]),
    'read': jsonEncode([
      value.unreadCount,
      value.lastReadMessageId,
      value.lastReadAt?.toIso8601String(),
      value.members
          .map(
            (m) => [
              m.userId,
              m.lastReadMessageId,
              m.lastReadAt?.toIso8601String(),
            ],
          )
          .toList(),
    ]),
    'presence': jsonEncode(
      value.members.map((m) => [m.userId, m.isOnline]).toList(),
    ),
    'message': _messageSignature(value.lastMessage),
  };

  void _scheduleReconcile(int id) {
    if (_disposed ||
        _removedVersions.containsKey(id) ||
        !_reconciling.add(id)) {
      return;
    }
    final gen = _generation;
    final removal = _removals[id];
    unawaited(
      Future<void>(() async {
        try {
          if (_valid(gen) && _removals[id] == removal) {
            // One authoritative attempt; its conflicts never recursively refetch.
            await _getConversation(id, reconcile: false);
          }
        } finally {
          if (_valid(gen)) _reconciling.remove(id);
        }
      }),
    );
  }

  void _upsert(
    ConversationSummary value, {
    Map<String, int>? snapshot,
    bool reconcile = true,
  }) {
    if (_removedVersions.containsKey(value.id)) return;
    final old = _summaryCache[value.id];
    final before = old == null ? <String, String>{} : _fields(old);
    final incoming = _fields(value);
    var conflict = false;
    bool keep(String group) {
      final changed =
          old != null &&
          snapshot != null &&
          (_fieldVersions[value.id]?[group] ?? 0) != (snapshot[group] ?? 0);
      if (changed && before[group] != incoming[group]) conflict = true;
      return changed;
    }

    var next = value;
    var last = value.lastMessage;
    if (last != null) {
      final prior = _messageCache[last.id];
      final tie =
          prior != null &&
          !prior.isDeleted &&
          !last.isDeleted &&
          prior.dateEdited == last.dateEdited &&
          _messageSignature(prior) != _messageSignature(last);
      final crossedMessage =
          snapshot != null &&
          (_fieldVersions[value.id]?['message'] ?? 0) !=
              (snapshot['message'] ?? 0);
      conflict = conflict || tie;
      last = _rememberMessage(
        last,
        preferIncomingOnTie: !reconcile && !crossedMessage,
      );
    }
    if (old != null) {
      final membership = keep('membership');
      final presence = keep('presence');
      final read =
          keep('read') ||
          (old.lastReadMessageId ?? 0) > (value.lastReadMessageId ?? 0) ||
          (old.lastMessage?.id ?? 0) > (value.lastMessage?.id ?? 0);
      if ((old.lastMessage?.id ?? 0) > (last?.id ?? 0)) last = old.lastMessage;
      final members = (membership ? old.members : value.members).map((member) {
        final previous = old.members
            .where((m) => m.userId == member.userId)
            .firstOrNull;
        if (previous == null) return member;
        final useRead =
            read ||
            (previous.lastReadMessageId ?? 0) > (member.lastReadMessageId ?? 0);
        return member.copyWith(
          lastReadMessageId: useRead
              ? previous.lastReadMessageId
              : member.lastReadMessageId,
          lastReadAt: useRead ? previous.lastReadAt : member.lastReadAt,
          isOnline: presence ? previous.isOnline : member.isOnline,
        );
      }).toList();
      next = ConversationSummary(
        id: value.id,
        title: keep('title') ? old.title : value.title,
        isGroup: value.isGroup,
        dateCreated: value.dateCreated,
        members: members,
        myRole: membership ? old.myRole : value.myRole,
        lastMessage: last,
        isMuted: keep('mute') ? old.isMuted : value.isMuted,
        lastReadMessageId: read
            ? old.lastReadMessageId
            : value.lastReadMessageId,
        lastReadAt: read ? old.lastReadAt : value.lastReadAt,
        unreadCount: read ? old.unreadCount : value.unreadCount,
        updatedAt: value.updatedAt,
      );
    } else {
      next = value.copyWith(lastMessage: last);
    }
    final after = _fields(next);
    final clocks = _fieldVersions.putIfAbsent(value.id, () => {});
    for (final group in after.keys) {
      if (before[group] != after[group]) clocks[group] = ++_fieldVersion;
    }
    _summaryCache[value.id] = next;
    final room = _rooms[value.id];
    if (room != null) {
      room.messages = room.messages
          .map((m) => _messageCache[m.id] ?? m)
          .toList();
    }
    final index = _conversations.indexWhere((c) => c.id == value.id);
    if (index < 0) {
      _conversations.add(next);
    } else {
      _conversations[index] = next;
    }
    _sortConversations();
    if (conflict && reconcile) _scheduleReconcile(value.id);
  }

  void _sortConversations() => _conversations.sort((a, b) {
    final order = (b.lastMessage?.id ?? 0).compareTo(a.lastMessage?.id ?? 0);
    return order != 0 ? order : b.id.compareTo(a.id);
  });

  static String _messageSignature(ChatMessage? m) => m == null
      ? ''
      : jsonEncode([
          m.id,
          m.content,
          m.fileUrl,
          m.isDeleted,
          m.dateEdited?.toIso8601String(),
          m.senderId,
          m.senderName,
          m.senderProfilePicture,
          m.type,
          m.isDeletedUser,
        ]);

  ChatMessage _rememberMessage(
    ChatMessage message, {
    bool preferIncomingOnTie = false,
  }) {
    final old = _messageCache[message.id];
    var next = message;
    if (old?.isDeleted == true) {
      next = old!;
    } else if (!message.isDeleted && old != null) {
      final time = old.dateEdited?.millisecondsSinceEpoch ?? 0;
      final incoming = message.dateEdited?.millisecondsSinceEpoch ?? 0;
      if (time > incoming || (time == incoming && !preferIncomingOnTie)) {
        next = old;
      }
    }
    // Deletion wins before edit timestamps, including synthetic tombstones.
    if (next.isDeleted) {
      next = ChatMessage(
        id: next.id,
        conversationId: next.conversationId,
        senderId: next.senderId,
        senderName: next.senderName,
        senderProfilePicture: next.senderProfilePicture,
        content: '',
        type: next.type,
        fileUrl: null,
        dateSent: next.dateSent,
        isDeletedUser: next.isDeletedUser,
        isDeleted: true,
        dateEdited: next.dateEdited,
      );
    }
    _messageCache[next.id] = next;
    return next;
  }

  List<ChatMessage> _merge(List<ChatMessage> first, List<ChatMessage> second) {
    final ids = <int>{};
    for (final m in [...first, ...second]) {
      ids.add(m.id);
      _rememberMessage(m);
    }
    return ids.map((id) => _messageCache[id]!).toList()
      ..sort((a, b) => a.id.compareTo(b.id));
  }

  void _clearTyping([int? id]) {
    for (final key in _typingTimers.keys.toList()) {
      if (id == null || key.startsWith('$id:')) {
        _typingTimers.remove(key)?.cancel();
      }
    }
    if (id == null) {
      _typing.clear();
    } else {
      _typing.remove(id);
    }
  }

  void reset() {
    _generation++;
    _clearTyping();
    _rooms.clear();
    _drafts.clear();
    _versions.clear();
    _removedVersions.clear();
    _removals.clear();
    _summaryRequests.clear();
    _summaryCache.clear();
    _messageCache.clear();
    _fieldVersions.clear();
    _reconciling.clear();
    _listRequest++;
    _conversations = [];
    _activeId = null;
    _currentUserId = 0;
    _roomVisible = false;
    _loading = false;
    _hasLoaded = false;
    _hasMoreConversations = false;
    _sending = false;
    _totalUnread = 0;
    _nextSkip = 0;
    _error = null;
    _resyncFuture = null;
    _notify();
  }

  static String friendlyError(Object error) {
    if (error is ApiException) return error.message;
    return 'Chat is unavailable. Your draft is kept. Check your connection and retry.';
  }

  static int _max(int a, int b) => a > b ? a : b;
  bool _valid(int gen) => !_disposed && gen == _generation;
  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _clearTyping();
    for (final subscription in _subscriptions) {
      unawaited(subscription.cancel());
    }
    super.dispose();
  }
}
