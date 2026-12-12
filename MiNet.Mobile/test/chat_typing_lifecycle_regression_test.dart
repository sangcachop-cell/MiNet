import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';
import 'package:minet_mobile/features/calls/call_controller.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/screens/chat_room_screen.dart';

import 'call_regression_test.dart' as call_fixture;
import 'realtime_client_room_test.dart' as room_fixture;

class TypingSignals extends room_fixture.RoomSignals {
  final typingInvocations = <bool>[];

  @override
  Future<void> sendTyping(int id, bool typing) async {
    typingInvocations.add(typing);
  }
}

class HeldHistoryRepository extends room_fixture.RoomRepository {
  Completer<void>? historyGate;
  int historyRequests = 0;

  @override
  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async {
    historyRequests++;
    await historyGate?.future;
    return super.getMessages(
      conversationId,
      skip: skip,
      take: take,
      beforeId: beforeId,
      afterId: afterId,
      throughId: throughId,
      query: query,
    );
  }
}

Future<void> mountRoom(
  WidgetTester tester,
  TypingSignals signals,
  HeldHistoryRepository repo,
  ChatProvider provider,
  call_fixture.Harness calls,
) async {
  signals.updates.add(room_fixture.summary(100, 99));
  await tester.pumpWidget(
    MultiProvider(
      providers: [
        ChangeNotifierProvider.value(value: provider),
        ChangeNotifierProvider<CallController>.value(value: calls.controller),
      ],
      child: MaterialApp(
        home: ChatRoomScreen(
          conversation: ConversationSummary.fromJson(
            room_fixture.summary(100, 99),
          ),
          currentUserId: 1,
        ),
      ),
    ),
  );
  await tester.pump();
}

bool sendEnabled(WidgetTester tester) =>
    tester.widget<IconButton>(room_fixture.sendButton()).onPressed != null;

void main() {
  for (final pending in ['Join', 'history']) {
    testWidgets(
      'Pending $pending draft edits do not flood stop-typing and lifecycle keeps Send/read gated',
      (tester) async {
        final gate = Completer<void>();
        final signals = TypingSignals();
        final repo = HeldHistoryRepository()..cursor = 99;
        if (pending == 'Join') {
          signals.joinGate = gate;
        } else {
          repo.historyGate = gate;
        }
        final provider = ChatProvider(repository: repo, signalR: signals);
        final calls = call_fixture.Harness();
        addTearDown(() async {
          tester.binding.handleAppLifecycleStateChanged(
            AppLifecycleState.resumed,
          );
          if (!gate.isCompleted) gate.complete();
          await tester.pumpWidget(const SizedBox());
          calls.controller.dispose();
          provider.dispose();
          await signals.dispose();
        });
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.resumed,
        );
        await mountRoom(tester, signals, repo, provider, calls);
        expect(signals.joinAttempts, contains(42));
        expect(repo.historyRequests, pending == 'Join' ? 0 : 1);
        expect(sendEnabled(tester), isFalse);
        final initialFalse = signals.typingInvocations
            .where((typing) => !typing)
            .length;
        const draft = 'Draft typed before the room becomes ready';
        for (var length = 1; length <= draft.length; length++) {
          await tester.enterText(
            find.byType(TextField).last,
            draft.substring(0, length),
          );
          await tester.pump();
        }
        expect(
          signals.typingInvocations.where((typing) => !typing).length,
          initialFalse,
          reason: 'Idle draft edits must not enqueue one false invocation per edit.',
        );
        expect(signals.typingInvocations.where((typing) => typing), isEmpty);
        expect(signals.sends, 0);
        expect(repo.reads, isEmpty);
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.inactive,
        );
        await tester.pump();
        gate.complete();
        await tester.pumpAndSettle();
        expect(find.text(draft), findsOneWidget);
        expect(provider.messagesFor(42).single.id, 100);
        expect(sendEnabled(tester), isFalse);
        expect(signals.sends, 0);
        expect(repo.reads, isEmpty);
        tester.binding.handleAppLifecycleStateChanged(
          AppLifecycleState.resumed,
        );
        await tester.pumpAndSettle();
        expect(sendEnabled(tester), isTrue);
        expect(find.text(draft), findsOneWidget);
        expect(repo.reads, contains(100));
        await tester.tap(room_fixture.sendButton());
        await tester.pumpAndSettle();
        expect(signals.sends, 1);
      },
    );
  }

  test('Hidden room repeats do not fan out SendTyping(false)', () async {
    final signals = TypingSignals();
    final repo = HeldHistoryRepository()..cursor = 99;
    final provider = ChatProvider(repository: repo, signalR: signals);
    addTearDown(() async {
      provider.dispose();
      await signals.dispose();
    });
    provider.setCurrentUser(1);
    signals.updates.add(room_fixture.summary(100, 99));
    await provider.openConversation(42);
    signals.typingInvocations.clear();

    provider.setRoomVisible(42, false);
    provider.setRoomVisible(42, false);
    await Future<void>.delayed(Duration.zero);
    expect(signals.typingInvocations.where((typing) => !typing), isEmpty);

    provider.setRoomVisible(42, true);
    provider.setRoomVisible(42, true);
    provider.setRoomVisible(42, false);
    provider.setRoomVisible(42, false);
    await Future<void>.delayed(Duration.zero);
    expect(signals.typingInvocations.where((typing) => !typing), [false]);
  });
}
