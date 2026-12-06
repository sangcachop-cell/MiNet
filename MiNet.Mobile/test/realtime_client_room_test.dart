import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/features/calls/call_controller.dart';
import 'package:minet_mobile/features/calls/widgets/call_overlay.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/screens/chat_room_screen.dart';

import 'call_regression_test.dart' as call_fixture;
import 'chat_owner_ui_regression_test.dart' as chat_fixture;

Map<String, dynamic> message(int id) => {
  'id': id,
  'conversationId': 42,
  'senderId': 2,
  'senderName': 'Peer',
  'content': 'Message $id',
  'type': 0,
};
Map<String, dynamic> summary(int tail, int cursor) => {
  ...chat_fixture.summary('Owner'),
  'lastMessage': message(tail),
  'lastReadMessageId': cursor,
  'unreadCount': tail - cursor,
  'totalUnreadCount': tail - cursor,
};

class RoomSignals extends chat_fixture.Signals {
  final messages = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  Completer<void>? joinGate;
  final statuses = StreamController<ChatConnectionStatus>.broadcast(sync: true);
  final reconnected = StreamController<void>.broadcast(sync: true);
  ChatConnectionStatus status = ChatConnectionStatus.connected;
  bool failJoins = false;
  final joinAttempts = <int>[];
  int sends = 0;
  @override
  bool get isChatConnected => status == ChatConnectionStatus.connected;
  @override
  ChatConnectionStatus get chatStatus => status;
  @override
  Stream<ChatConnectionStatus> get onChatConnectionStatus => statuses.stream;
  @override
  Stream<void> get onChatReconnected => reconnected.stream;
  void connection(ChatConnectionStatus value) {
    status = value;
    statuses.add(value);
  }

  @override
  Stream<Map<String, dynamic>> get onReceiveMessage => messages.stream;
  @override
  Future<void> joinConversation(int id) async {
    joinAttempts.add(id);
    await joinGate?.future;
    if (failJoins) throw StateError('Join rejected');
    await super.joinConversation(id);
  }

  @override
  Future<void> sendMessage({
    required int conversationId,
    required String content,
    String? fileUrl,
    int type = 0,
  }) async {
    sends++;
  }

  @override
  Future<void> dispose() async {
    await messages.close();
    await statuses.close();
    await reconnected.close();
    await super.dispose();
  }
}

class RoomRepository extends chat_fixture.Repository {
  final reads = <int>[];
  final history = [ChatMessage.fromJson(message(100))];
  int cursor = 100;
  Completer<Map<String, dynamic>>? readGate;
  @override
  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async => PagedMessages(
    items: history
        .where(
          (m) =>
              (afterId == null || m.id > afterId) &&
              (throughId == null || m.id <= throughId),
        )
        .toList(),
    totalCount: history.length,
    skip: 0,
    take: 50,
    hasMore: false,
    latestMessageId: history.last.id,
  );
  @override
  Future<ConversationSummary> getConversation(int id) async =>
      ConversationSummary.fromJson(summary(history.last.id, cursor));
  @override
  Future<Map<String, dynamic>> markRead(int id, int lastReadMessageId) async {
    reads.add(lastReadMessageId);
    final gate = readGate;
    readGate = null;
    if (gate != null) await gate.future;
    cursor = lastReadMessageId;
    return {'conversationId': id, 'userId': 1, 'lastReadMessageId': cursor};
  }
}

Future<void> pumpRoom(
  WidgetTester tester,
  RoomSignals signals,
  RoomRepository repo,
  ChatProvider provider,
  call_fixture.Harness calls,
) async {
  signals.updates.add(summary(100, 100));
  await tester.pumpWidget(
    MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: provider),
        ChangeNotifierProvider<CallController>.value(value: calls.controller),
      ],
      child: MaterialApp(
        builder: (_, child) => CallOverlay(child: child!),
        home: ChatRoomScreen(
          conversation: ConversationSummary.fromJson(summary(100, 100)),
          currentUserId: 1,
        ),
      ),
    ),
  );
  await tester.pumpAndSettle();
}

void receive(RoomSignals signals, RoomRepository repo, int id) {
  final value = message(id);
  repo.history.add(ChatMessage.fromJson(value));
  signals.messages.add(value);
  signals.updates.add(summary(id, repo.cursor));
}

Finder sendButton() => find.byWidgetPredicate(
  (widget) => widget is IconButton && widget.tooltip == 'Send message',
);

void main() {
  test(
    'Reconnect stops an in-flight read from draining a newer cached cursor',
    () async {
      final signals = RoomSignals();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });
      provider.setCurrentUser(1);
      signals.updates.add(summary(100, 100));
      await provider.openConversation(42);
      provider.setRoomVisible(42, true);
      final gate = repo.readGate = Completer<Map<String, dynamic>>();
      receive(signals, repo, 101);
      final pendingRead = provider.markVisibleRead(42);
      receive(signals, repo, 102);
      await provider.markVisibleRead(42);
      signals.connection(ChatConnectionStatus.reconnecting);
      gate.complete({});
      await pendingRead;
      expect(repo.reads, [101]);
    },
  );

  test(
    'Cached inactive rooms are not rejoined when the active room recovers',
    () async {
      final signals = RoomSignals();
      final provider = ChatProvider(
        repository: chat_fixture.Repository(),
        signalR: signals,
      );
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });
      provider.setCurrentUser(1);
      signals.updates.add({...summary(100, 100), 'id': 7});
      signals.updates.add(summary(100, 100));
      await provider.openConversation(7);
      await provider.openConversation(42);
      final attempts = signals.joinAttempts.length;
      await provider.resync();
      expect(signals.joinAttempts.skip(attempts), [42]);
      expect(provider.activeConversationId, 42);
      expect(provider.isConnected, isTrue);
    },
  );

  testWidgets(
    'Cached room keeps Send and read gated until reconnect Join acknowledgement',
    (tester) async {
      final signals = RoomSignals();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      final calls = call_fixture.Harness();
      addTearDown(() async {
        calls.controller.dispose();
        provider.dispose();
        await signals.dispose();
      });
      await pumpRoom(tester, signals, repo, provider, calls);
      await tester.enterText(find.byType(TextField).last, 'Reconnect draft');
      signals.connection(ChatConnectionStatus.reconnecting);
      await tester.pump();
      final gate = signals.joinGate = Completer<void>();
      signals.connection(ChatConnectionStatus.connected);
      signals.reconnected.add(null);
      receive(signals, repo, 101);
      await tester.pumpAndSettle();
      final beforeAck = tester.widget<IconButton>(sendButton()).onPressed;
      final readsBeforeAck = List<int>.of(repo.reads);
      final attemptsBeforeAck = signals.joinAttempts.length;
      gate.complete();
      await tester.pumpAndSettle();
      expect(beforeAck, isNull);
      expect(readsBeforeAck, isEmpty);
      expect(attemptsBeforeAck, greaterThanOrEqualTo(2));
      expect(find.text('Reconnect draft'), findsOneWidget);
      expect(tester.widget<IconButton>(sendButton()).onPressed, isNotNull);
      expect(repo.reads, [101]);
      await tester.pumpWidget(const SizedBox());
    },
  );

  testWidgets(
    'Cached room Join failure keeps the draft and read cursor until Retry succeeds',
    (tester) async {
      final signals = RoomSignals();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      final calls = call_fixture.Harness();
      addTearDown(() async {
        calls.controller.dispose();
        provider.dispose();
        await signals.dispose();
      });
      await pumpRoom(tester, signals, repo, provider, calls);
      await tester.enterText(
        find.byType(TextField).last,
        'Failed rejoin draft',
      );
      signals.connection(ChatConnectionStatus.reconnecting);
      await tester.pump();
      signals.failJoins = true;
      signals.connection(ChatConnectionStatus.connected);
      signals.reconnected.add(null);
      receive(signals, repo, 101);
      await tester.pumpAndSettle();
      expect(tester.widget<IconButton>(sendButton()).onPressed, isNull);
      expect(provider.roomError(42), isNotNull);
      expect(repo.reads, isEmpty);
      expect(signals.sends, 0);
      expect(
        provider.isConnected,
        isTrue,
        reason: 'a room Join failure cannot mark the entire chat offline',
      );
      expect(find.text('Failed rejoin draft'), findsOneWidget);
      signals.failJoins = false;
      await tester.tap(find.text('Retry').first);
      await tester.pumpAndSettle();
      expect(provider.roomError(42), isNull);
      expect(repo.reads, [101]);
      await tester.tap(find.byTooltip('Send message'));
      await tester.pumpAndSettle();
      expect(signals.sends, 1);
      await tester.pumpWidget(const SizedBox());
    },
  );

  for (final invalidate in ['removal', 'session']) {
    test(
      'Cached recovery held at Join cannot restore the room after $invalidate',
      () async {
        final signals = RoomSignals();
        final repo = RoomRepository();
        final provider = ChatProvider(repository: repo, signalR: signals);
        addTearDown(() async {
          provider.dispose();
          await signals.dispose();
        });
        provider.setCurrentUser(1);
        signals.updates.add(summary(100, 100));
        await provider.openConversation(42);
        signals.joinGate = Completer<void>();
        var completed = false;
        final pending = provider.resync().then((_) => completed = true);
        for (var n = 0; n < 10; n++) {
          await Future<void>.delayed(Duration.zero);
        }
        final completedBeforeJoin = completed;
        if (invalidate == 'removal') {
          signals.removals.add({'conversationId': 42, 'totalUnreadCount': 0});
        } else {
          provider.reset();
          provider.setCurrentUser(2);
        }
        signals.joinGate!.complete();
        await pending;
        expect(completedBeforeJoin, isFalse);
        expect(provider.activeConversationId, isNull);
        expect(provider.messagesFor(42), isEmpty);
        await provider.markVisibleRead(42);
        expect(repo.reads, isEmpty);
      },
    );
  }

  testWidgets(
    'Send stays disabled until room Join completes and preserves the draft',
    (tester) async {
      final signals = RoomSignals()..joinGate = Completer<void>();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      final calls = call_fixture.Harness();
      addTearDown(() async {
        calls.controller.dispose();
        provider.dispose();
        await signals.dispose();
      });
      signals.updates.add(summary(100, 100));
      await tester.pumpWidget(
        MultiProvider(
          providers: [
            ChangeNotifierProvider.value(value: provider),
            ChangeNotifierProvider<CallController>.value(
              value: calls.controller,
            ),
          ],
          child: MaterialApp(
            home: ChatRoomScreen(
              conversation: ConversationSummary.fromJson(summary(100, 100)),
              currentUserId: 1,
            ),
          ),
        ),
      );
      await tester.pump();
      await tester.enterText(find.byType(TextField).last, 'Held Join draft');
      await tester.pump();
      final sendBeforeJoin = tester
          .widget<IconButton>(
            find.byWidgetPredicate(
              (widget) =>
                  widget is IconButton && widget.tooltip == 'Send message',
            ),
          )
          .onPressed;
      signals.joinGate!.complete();
      await tester.pumpAndSettle();
      expect(sendBeforeJoin, isNull);
      expect(find.text('Held Join draft'), findsOneWidget);
      await tester.tap(find.byTooltip('Send message'));
      await tester.pumpAndSettle();
      expect(signals.sends, 1);
      await tester.pumpWidget(const SizedBox());
    },
  );

  testWidgets(
    'Incoming and active global Call keep Chat unread until a fresh visible tail layout',
    (tester) async {
      final signals = RoomSignals();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      final calls = call_fixture.Harness();
      addTearDown(() async {
        calls.controller.dispose();
        provider.dispose();
        await signals.dispose();
      });
      await pumpRoom(tester, signals, repo, provider, calls);
      expect(repo.reads, isEmpty);
      calls.signaling.caller = 2;
      calls.signaling.state(initiatedBy: 2);
      receive(signals, repo, 101);
      await tester.pumpAndSettle();
      expect(repo.reads, isEmpty);
      expect(provider.totalUnreadCount, 1);
      expect(calls.media.acquired, 0);
      await tester.tap(find.text('Accept'));
      await tester.pumpAndSettle();
      receive(signals, repo, 102);
      await tester.pumpAndSettle();
      expect(repo.reads, isEmpty);
      expect(provider.totalUnreadCount, 2);
      expect(calls.media.acquired, 1);
      await tester.tap(find.text('End call'));
      expect(repo.reads, isEmpty);
      await tester.pumpAndSettle();
      expect(repo.reads, [102]);
      expect(provider.totalUnreadCount, 0);
      expect(calls.media.disposed, greaterThanOrEqualTo(1));
      await tester.pumpWidget(const SizedBox());
    },
  );

  testWidgets(
    'A read already in flight cannot drain a newer cursor under Call',
    (tester) async {
      final signals = RoomSignals();
      final repo = RoomRepository();
      final provider = ChatProvider(repository: repo, signalR: signals);
      final calls = call_fixture.Harness();
      addTearDown(() async {
        calls.controller.dispose();
        provider.dispose();
        await signals.dispose();
      });
      await pumpRoom(tester, signals, repo, provider, calls);
      final gate = repo.readGate = Completer<Map<String, dynamic>>();
      receive(signals, repo, 101);
      await tester.pumpAndSettle();
      expect(repo.reads, [101]);
      receive(signals, repo, 102);
      await tester.pumpAndSettle();
      calls.signaling.caller = 2;
      calls.signaling.state(initiatedBy: 2);
      gate.complete({});
      await tester.pumpAndSettle();
      expect(repo.reads, [101]);
      await tester.tap(find.text('Decline'));
      expect(repo.reads, [101]);
      await tester.pumpAndSettle();
      expect(repo.reads, [101, 102]);
      await tester.pumpWidget(const SizedBox());
    },
  );
}
