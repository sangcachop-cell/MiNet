import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/realtime/signalr_service.dart';
import '../models/chat_models.dart';
import '../services/chat_repository.dart';

class _ConversationRoomState {
  List<ChatMessage> messages = <ChatMessage>[];
  int totalCount = 0;
  bool hasMore = false;
  bool isLoading = false;
  bool isLoadingOlder = false;
  String? error;
}

/// Manages conversation list, live room message history, uploads, and SignalR events.
class ChatProvider extends ChangeNotifier {
  final ChatRepository _repository;
  final SignalRService _signalR;

  StreamSubscription<Map<String, dynamic>>? _messageSub;
  bool _disposed = false;
  int _sessionGeneration = 0;

  List<ConversationSummary> _conversations = <ConversationSummary>[];
  bool _isLoadingConversations = false;
  bool _hasLoadedConversations = false;
  String? _error;

  final Map<int, _ConversationRoomState> _rooms = <int, _ConversationRoomState>{};
  int? _activeConversationId;
  bool _isSending = false;

  ChatProvider({
    required this._repository,
    required this._signalR,
  }) {
    _messageSub = _signalR.onReceiveMessage.listen(_onReceiveMessage);
  }

  List<ConversationSummary> get conversations =>
      List<ConversationSummary>.unmodifiable(_conversations);
  bool get isLoadingConversations => _isLoadingConversations;
  bool get hasLoadedConversations => _hasLoadedConversations;
  String? get error => _error;
  bool get isSending => _isSending;
  int? get activeConversationId => _activeConversationId;

  List<ChatMessage> messagesFor(int conversationId) {
    final room = _rooms[conversationId];
    if (room == null) return const <ChatMessage>[];
    return List<ChatMessage>.unmodifiable(room.messages);
  }

  bool isLoadingMessages(int conversationId) =>
      _rooms[conversationId]?.isLoading ?? false;

  bool isLoadingOlderMessages(int conversationId) =>
      _rooms[conversationId]?.isLoadingOlder ?? false;

  bool hasMoreMessages(int conversationId) =>
      _rooms[conversationId]?.hasMore ?? false;

  String? roomError(int conversationId) => _rooms[conversationId]?.error;

  ConversationSummary? conversationById(int conversationId) {
    for (final conv in _conversations) {
      if (conv.id == conversationId) return conv;
    }
    return null;
  }

  Future<void> loadConversations() async {
    final gen = _sessionGeneration;
    _isLoadingConversations = true;
    _error = null;
    _safeNotify();

    try {
      final fetched = await _repository.getConversations();
      if (gen != _sessionGeneration || _disposed) return;
      _conversations = List<ConversationSummary>.from(fetched);
      _sortConversations();
      _hasLoadedConversations = true;
    } catch (e) {
      if (gen != _sessionGeneration || _disposed) return;
      _error = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isLoadingConversations = false;
        _safeNotify();
      }
    }
  }

  Future<void> openConversation(int id) async {
    final gen = _sessionGeneration;
    _activeConversationId = id;
    final room = _rooms.putIfAbsent(id, _ConversationRoomState.new);
    room.isLoading = true;
    room.error = null;
    _safeNotify();

    // Join SignalR group best-effort so REST message loading still succeeds when offline.
    try {
      await _signalR.joinConversation(id);
    } catch (e) {
      debugPrint('Failed to join SignalR conversation $id: $e');
    }

    if (_activeConversationId != id || gen != _sessionGeneration || _disposed) {
      unawaited(_signalR.leaveConversation(id));
      if (gen == _sessionGeneration && !_disposed && _rooms[id] == room) {
        room.isLoading = false;
        _safeNotify();
      }
      return;
    }

    try {
      final paged = await _repository.getMessages(
        id,
        skip: 0,
        take: AppConfig.defaultChatPageSize,
      );
      if (_activeConversationId != id || gen != _sessionGeneration || _disposed) {
        unawaited(_signalR.leaveConversation(id));
        return;
      }
      room.messages = _mergeMessages(room.messages, paged.items);
      room.totalCount =
          paged.totalCount > room.messages.length ? paged.totalCount : room.messages.length;
      room.hasMore = paged.hasMore;

      if (room.messages.isNotEmpty) {
        _updateConversationLastMessage(id, room.messages.last);
      }
    } catch (e) {
      if (_activeConversationId != id || gen != _sessionGeneration || _disposed) {
        unawaited(_signalR.leaveConversation(id));
        return;
      }
      room.error = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed && _rooms[id] == room) {
        room.isLoading = false;
        _safeNotify();
      }
    }
  }

  Future<void> loadOlderMessages(int id) async {
    final room = _rooms[id];
    if (room == null || room.isLoading || room.isLoadingOlder || !room.hasMore) {
      return;
    }

    final gen = _sessionGeneration;
    room.isLoadingOlder = true;
    room.error = null;
    _safeNotify();

    try {
      final paged = await _repository.getMessages(
        id,
        skip: room.messages.length,
        take: AppConfig.defaultChatPageSize,
      );
      if (gen != _sessionGeneration || _disposed || _rooms[id] != room) return;
      room.messages = _mergeMessages(paged.items, room.messages);
      room.totalCount =
          paged.totalCount > room.messages.length ? paged.totalCount : room.messages.length;
      room.hasMore = paged.hasMore && paged.items.isNotEmpty;
    } catch (e) {
      if (gen != _sessionGeneration || _disposed || _rooms[id] != room) return;
      room.error = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed && _rooms[id] == room) {
        room.isLoadingOlder = false;
        _safeNotify();
      }
    }
  }

  Future<void> closeConversation(int id) async {
    if (_activeConversationId == id) {
      _activeConversationId = null;
    }
    await _signalR.leaveConversation(id);
  }

  Future<void> sendText(int id, String content) async {
    if (_isSending) return;
    final trimmed = content.trim();
    if (trimmed.isEmpty) return;

    final gen = _sessionGeneration;
    _isSending = true;
    _safeNotify();
    try {
      await _signalR.sendMessage(
        conversationId: id,
        content: trimmed,
        type: ChatMessageType.text,
      );
      if (gen != _sessionGeneration || _disposed) return;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isSending = false;
        _safeNotify();
      }
    }
  }

  Future<void> sendImage(
    int id,
    String filePath,
    String fileName, {
    String caption = '',
  }) async {
    if (_isSending) return;
    final gen = _sessionGeneration;
    _isSending = true;
    _safeNotify();
    try {
      // Upload to /attachments/chat via /api/upload/file to match Web MVC and ChatHub allowlist.
      final uploaded = await _repository.uploadFile(
        filePath: filePath,
        fileName: fileName,
      );
      if (gen != _sessionGeneration || _disposed) return;
      await _signalR.sendMessage(
        conversationId: id,
        content: caption.trim(),
        fileUrl: uploaded.url,
        type: ChatMessageType.image,
      );
      if (gen != _sessionGeneration || _disposed) return;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isSending = false;
        _safeNotify();
      }
    }
  }

  Future<void> sendImageBytes(
    int id,
    List<int> bytes,
    String fileName, {
    String caption = '',
  }) async {
    if (_isSending) return;
    final gen = _sessionGeneration;
    _isSending = true;
    _safeNotify();
    try {
      final uploaded = await _repository.uploadFileBytes(
        bytes: bytes,
        fileName: fileName,
      );
      if (gen != _sessionGeneration || _disposed) return;
      await _signalR.sendMessage(
        conversationId: id,
        content: caption.trim(),
        fileUrl: uploaded.url,
        type: ChatMessageType.image,
      );
      if (gen != _sessionGeneration || _disposed) return;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isSending = false;
        _safeNotify();
      }
    }
  }

  Future<void> sendFile(
    int id,
    String filePath,
    String fileName, {
    String caption = '',
  }) async {
    if (_isSending) return;
    final gen = _sessionGeneration;
    _isSending = true;
    _safeNotify();
    try {
      final uploaded = await _repository.uploadFile(
        filePath: filePath,
        fileName: fileName,
      );
      if (gen != _sessionGeneration || _disposed) return;
      await _signalR.sendMessage(
        conversationId: id,
        content: caption.trim(),
        fileUrl: uploaded.url,
        type: ChatMessageType.file,
      );
      if (gen != _sessionGeneration || _disposed) return;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isSending = false;
        _safeNotify();
      }
    }
  }

  Future<void> sendFileBytes(
    int id,
    List<int> bytes,
    String fileName, {
    String caption = '',
  }) async {
    if (_isSending) return;
    final gen = _sessionGeneration;
    _isSending = true;
    _safeNotify();
    try {
      final uploaded = await _repository.uploadFileBytes(
        bytes: bytes,
        fileName: fileName,
      );
      if (gen != _sessionGeneration || _disposed) return;
      await _signalR.sendMessage(
        conversationId: id,
        content: caption.trim(),
        fileUrl: uploaded.url,
        type: ChatMessageType.file,
      );
      if (gen != _sessionGeneration || _disposed) return;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isSending = false;
        _safeNotify();
      }
    }
  }

  Future<ConversationSummary> startPrivateChat(int targetUserId) async {
    final gen = _sessionGeneration;
    final conversation = await _repository.startPrivateChat(targetUserId);
    if (gen != _sessionGeneration || _disposed) return conversation;
    _upsertConversation(conversation);
    _safeNotify();
    return conversation;
  }

  Future<ConversationSummary> createGroup(
    String title,
    List<int> memberIds,
  ) async {
    final gen = _sessionGeneration;
    final conversation = await _repository.createGroup(
      title: title,
      memberIds: memberIds,
    );
    if (gen != _sessionGeneration || _disposed) return conversation;
    _upsertConversation(conversation);
    _safeNotify();
    return conversation;
  }

  Future<void> leaveConversation(int id) async {
    final gen = _sessionGeneration;
    await _repository.leaveConversation(id);
    if (gen != _sessionGeneration || _disposed) return;
    await _signalR.leaveConversation(id);
    if (gen != _sessionGeneration || _disposed) return;
    _conversations.removeWhere((c) => c.id == id);
    _rooms.remove(id);
    if (_activeConversationId == id) {
      _activeConversationId = null;
    }
    _safeNotify();
  }

  void reset() {
    _sessionGeneration++;
    _conversations = <ConversationSummary>[];
    _rooms.clear();
    _activeConversationId = null;
    _isLoadingConversations = false;
    _hasLoadedConversations = false;
    _isSending = false;
    _error = null;
    _safeNotify();
  }

  void _onReceiveMessage(Map<String, dynamic> payload) {
    if (_disposed) return;
    final message = ChatMessage.fromJson(payload);
    if (message.id <= 0 || message.conversationId <= 0) return;

    final room = _rooms[message.conversationId];
    if (room != null) {
      final exists = room.messages.any((m) => m.id == message.id);
      if (!exists) {
        room.messages = _mergeMessages(room.messages, <ChatMessage>[message]);
        room.totalCount += 1;
      }
    }

    _updateConversationLastMessage(message.conversationId, message);
    _safeNotify();
  }

  void _updateConversationLastMessage(int conversationId, ChatMessage message) {
    final idx = _conversations.indexWhere((c) => c.id == conversationId);
    if (idx < 0) return;

    final current = _conversations[idx];
    final existingLast = current.lastMessage;
    final shouldReplace = existingLast == null ||
        _compareMessages(message, existingLast) >= 0;

    if (shouldReplace) {
      _conversations[idx] = current.copyWith(lastMessage: message);
      _sortConversations();
    }
  }

  void _upsertConversation(ConversationSummary conversation) {
    final idx = _conversations.indexWhere((c) => c.id == conversation.id);
    if (idx >= 0) {
      _conversations[idx] = conversation;
    } else {
      _conversations.add(conversation);
    }
    _sortConversations();
  }

  void _sortConversations() {
    _conversations.sort((a, b) {
      final aTime = a.sortTimestamp;
      final bTime = b.sortTimestamp;
      if (aTime != null && bTime != null) {
        final cmp = bTime.compareTo(aTime);
        if (cmp != 0) return cmp;
      } else if (aTime != null) {
        return -1;
      } else if (bTime != null) {
        return 1;
      }
      return b.id.compareTo(a.id);
    });
  }

  static List<ChatMessage> _mergeMessages(
    List<ChatMessage> first,
    List<ChatMessage> second,
  ) {
    final byId = <int, ChatMessage>{};
    for (final msg in first) {
      byId[msg.id] = msg;
    }
    for (final msg in second) {
      byId[msg.id] = msg;
    }
    final merged = byId.values.toList()..sort(_compareMessages);
    return merged;
  }

  static int _compareMessages(ChatMessage a, ChatMessage b) {
    final aDate = a.dateSent;
    final bDate = b.dateSent;
    if (aDate != null && bDate != null) {
      final cmp = aDate.compareTo(bDate);
      if (cmp != 0) return cmp;
    } else if (aDate != null) {
      return 1;
    } else if (bDate != null) {
      return -1;
    }
    return a.id.compareTo(b.id);
  }

  static String _formatError(Object error) {
    if (error is ApiException) return error.message;
    return error.toString();
  }

  void _safeNotify() {
    if (!_disposed) {
      notifyListeners();
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _messageSub?.cancel();
    super.dispose();
  }
}
