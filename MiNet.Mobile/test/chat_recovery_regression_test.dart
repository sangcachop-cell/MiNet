import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';

class _Signals extends SignalRService {
  final messages = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  final removed = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  final summaries = StreamController<Map<String, dynamic>>.broadcast(
    sync: true,
  );
  _Signals() : super(tokenStorage: MemoryTokenStorage());
  @override
  Stream<Map<String, dynamic>> get onReceiveMessage => messages.stream;
  @override
  Stream<Map<String, dynamic>> get onConversationRemoved => removed.stream;
  @override
  Stream<Map<String, dynamic>> get onConversationUpdated => summaries.stream;
  @override
  Future<void> joinConversation(int conversationId) async {}
  @override
  Future<void> leaveConversation(int conversationId) async {}
  @override
  Future<void> setActiveConversation(int id, bool active) async {}
  @override
  Future<void> sendTyping(int id, bool typing) async {}
  @override
  Future<void> dispose() async {
    await messages.close();
    await removed.close();
    await summaries.close();
    await super.dispose();
  }
}

PagedConversations _page(int id, {int unread = 0}) => PagedConversations(
  items: [ConversationSummary(id: id, isGroup: true, unreadCount: unread)],
  totalCount: 1,
  totalUnreadCount: unread,
  hasMore: false,
);
ChatMessage _message(int id, {String? content, bool edited = false}) =>
    ChatMessage(
      id: id,
      conversationId: 42,
      senderId: 2,
      senderName: 'Peer',
      content: content ?? 'Message $id',
      type: ChatMessageType.text,
      dateEdited: edited ? DateTime(2026, 12, 5, 14) : null,
    );
PagedMessages _history(
  int first,
  int last, {
  required int latest,
  bool more = false,
}) => PagedMessages(
  items: [for (var id = first; id <= last; id++) _message(id)],
  skip: 0,
  take: 50,
  totalCount: latest,
  hasMore: more,
  latestMessageId: latest,
  nextAfterId: last,
);

class _Chat extends ChatRepository {
  Future<PagedConversations> Function() page = () async => _page(42);
  Future<ConversationSummary> Function() summary = () async =>
      const ConversationSummary(id: 42, isGroup: true);
  Future<ConversationSummary> Function() mute = () async =>
      const ConversationSummary(id: 42, isGroup: true);
  Future<PagedMessages> Function(int?, int?, int?) history = (_, _, _) async =>
      _history(1, 100, latest: 100);
  _Chat() : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));
  @override
  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) => page();
  @override
  Future<ConversationSummary> getConversation(int id) => summary();
  @override
  Future<ConversationSummary> setMute(int id, bool isMuted) => mute();
  @override
  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) => history(beforeId, afterId, throughId);
}

void main() {
  late _Chat repo;
  late _Signals signals;
  late ChatProvider provider;
  setUp(() {
    repo = _Chat();
    signals = _Signals();
    provider = ChatProvider(repository: repo, signalR: signals);
  });
  tearDown(() async {
    provider.dispose();
    await signals.dispose();
  });

  test('Resync retries failed initial history and merges live messages without moving the HTTP cursor', () async {
    repo.history = (_, _, _) async =>
        throw StateError('Initial HTTP history unavailable');
    await provider.openConversation(42);
    expect(provider.roomError(42), isNotNull);
    final pending = Completer<PagedMessages>();
    final started = Completer<void>();
    repo.history = (before, after, through) {
      expect((before, after, through), (null, null, null));
      started.complete();
      return pending.future;
    };
    final retry = provider.resync();
    // A microtask turn also allows the buggy implementation to finish without retrying.
    await Future<void>.delayed(Duration.zero);
    expect(started.isCompleted, true);
    expect(provider.isLoadingMessages(42), true);
    signals.messages.add({
      'id': 99,
      'conversationId': 42,
      'senderId': 2,
      'senderName': 'Peer',
      'content': 'Live 99',
      'type': 0,
    });
    pending.complete(_history(1, 98, latest: 98, more: true));
    await retry;
    expect(provider.roomError(42), isNull);
    expect(
      provider.messagesFor(42).map((m) => m.id),
      List.generate(99, (i) => i + 1),
    );
    expect(provider.hasMoreMessages(42), true);
    expect(provider.isLoadingMessages(42), false);
    final cursors = <int?>[];
    repo.history = (_, after, through) async {
      cursors.add(after);
      return _history(99, 100, latest: 100);
    };
    await provider.resync();
    expect(cursors.first, 98);
  });

  test('Initial retry keeps a contiguous history window so Load older cannot skip the offline gap', () async {
    repo.history = (_, _, _) async =>
        throw StateError('Initial history failed');
    await provider.openConversation(42);
    for (final id in [1, 2]) {
      signals.messages.add({
        'id': id,
        'conversationId': 42,
        'senderId': 2,
        'senderName': 'Peer',
        'content': 'Live $id',
        'type': 0,
      });
    }
    repo.history = (_, _, _) async => _history(41, 60, latest: 60, more: true);
    await provider.resync();
    expect(provider.messagesFor(42).first.id, 41);
    repo.history = (before, after, through) async {
      expect(before, 41);
      return _history(1, 40, latest: 60);
    };
    await provider.loadOlderMessages(42);
    expect(
      provider.messagesFor(42).map((m) => m.id),
      List.generate(60, (i) => i + 1),
    );
  });

  test(
    'Removal during retry of initial history cannot restore the deleted room',
    () async {
      repo.history = (_, _, _) async =>
          throw StateError('Initial HTTP history unavailable');
      await provider.openConversation(42);
      final pending = Completer<PagedMessages>();
      var calls = 0;
      repo.history = (_, _, _) {
        calls++;
        return pending.future;
      };
      final retry = provider.resync();
      await Future<void>.delayed(Duration.zero);
      expect(calls, 1);
      signals.removed.add({'conversationId': 42, 'totalUnreadCount': 0});
      pending.complete(_history(1, 3, latest: 3));
      await retry;
      expect(provider.messagesFor(42), isEmpty);
      expect(provider.conversationById(42), isNull);
    },
  );

  test('Reconnect drains offline range from HTTP cursor when live message arrives first', () async {
    await provider.openConversation(42);
    final pendingList = Completer<PagedConversations>();
    repo.page = () => pendingList.future;
    final calls = <(int?, int?)>[];
    repo.history = (before, after, through) async {
      calls.add((after, through));
      if (through == 100) {
        final last = after! + 50;
        final page = _history(after + 1, last, latest: 301, more: last < 100);
        return PagedMessages(
          items: page.items
              .map(
                (m) => m.id == 1
                    ? _message(1, content: 'Edited while offline', edited: true)
                    : m,
              )
              .toList(),
          skip: 0,
          take: 50,
          totalCount: 301,
          hasMore: page.hasMore,
          latestMessageId: 301,
          nextAfterId: last,
        );
      }
      final end = (after! + 50).clamp(0, 301);
      return _history(after + 1, end, latest: 301, more: end < 301);
    };
    final recovery = provider.resync();
    signals.messages.add({
      'id': 301,
      'conversationId': 42,
      'senderId': 2,
      'senderName': 'Peer',
      'content': 'Live 301',
      'type': 0,
    });
    pendingList.complete(_page(42));
    await recovery;
    expect(calls.first, (100, null));
    expect(calls.take(5), [
      (100, null),
      (150, 301),
      (200, 301),
      (250, 301),
      (300, 301),
    ]);
    expect(
      provider.messagesFor(42).map((m) => m.id),
      List.generate(301, (i) => i + 1),
    );
    expect(provider.messagesFor(42).first.content, 'Edited while offline');
  });

  test(
    'Newer list response wins when identical queries complete in reverse order',
    () async {
      final old = Completer<PagedConversations>();
      final newer = Completer<PagedConversations>();
      repo.page = () => old.future;
      final first = provider.loadConversations();
      repo.page = () => newer.future;
      final second = provider.loadConversations();
      newer.complete(_page(2, unread: 2));
      await second;
      old.complete(_page(1, unread: 9));
      await first;
      expect(provider.conversations.map((c) => c.id), [2]);
      expect(provider.totalUnreadCount, 2);
    },
  );

  test('Obsolete list failure cannot clear loading or set error for current search', () async {
    final old = Completer<PagedConversations>();
    final newer = Completer<PagedConversations>();
    repo.page = () => old.future;
    final first = provider.loadConversations(query: 'old');
    repo.page = () => newer.future;
    final second = provider.loadConversations(query: 'new');
    old.completeError(StateError('Old request failed'));
    await first;
    expect(provider.isLoadingConversations, true);
    expect(provider.error, isNull);
    newer.complete(_page(2));
    await second;
    expect(provider.isLoadingConversations, false);
    expect(provider.error, isNull);
  });

  test(
    'Removal invalidates pending summary and mute response across reinvitation',
    () async {
      await provider.loadConversations();
      final lookup = Completer<ConversationSummary>();
      final mute = Completer<ConversationSummary>();
      repo.summary = () => lookup.future;
      repo.mute = () => mute.future;
      final first = provider.getConversation(42);
      final second = provider.setMute(42, true);
      signals.removed.add({'conversationId': 42, 'totalUnreadCount': 2});
      signals.summaries.add({
        'id': 42,
        'isGroup': true,
        'title': 'Invited again',
        'totalUnreadCount': 2,
      });
      lookup.complete(
        const ConversationSummary(id: 42, isGroup: true, title: 'Old title'),
      );
      mute.complete(
        const ConversationSummary(
          id: 42,
          isGroup: true,
          title: 'Old title',
          isMuted: true,
        ),
      );
      await Future.wait([first, second]);
      expect(provider.conversationById(42)?.title, 'Invited again');
      expect(provider.conversationById(42)?.isMuted, false);
      expect(provider.totalUnreadCount, 2);
    },
  );

  test(
    'Removal prevents a pending lookup from resurrecting the group',
    () async {
      final lookup = Completer<ConversationSummary>();
      repo.summary = () => lookup.future;
      final request = provider.getConversation(42);
      signals.removed.add({'conversationId': 42, 'totalUnreadCount': 2});
      lookup.complete(
        const ConversationSummary(id: 42, isGroup: true, unreadCount: 7),
      );
      expect(await request, isNull);
      expect(provider.conversationById(42), isNull);
      expect(provider.totalUnreadCount, 2);
    },
  );
}
