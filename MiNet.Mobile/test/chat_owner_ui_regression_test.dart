import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/screens/chat_room_screen.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';

Map<String, dynamic> summary(String role) => {
  'id': 42,
  'isGroup': true,
  'title': 'Owner UI regression',
  'myRole': role,
  'members': [
    {'userId': 1, 'name': 'Successor', 'role': role},
    {'userId': 2, 'name': 'Peer', 'role': role == 'Owner' ? 'Member' : 'Owner'},
  ],
};

class Signals extends SignalRService {
  final updates = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  final removals = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  Signals() : super(tokenStorage: MemoryTokenStorage());
  @override
  Stream<Map<String, dynamic>> get onConversationUpdated => updates.stream;
  @override
  Stream<Map<String, dynamic>> get onConversationRemoved => removals.stream;
  final joined = <int>[];
  final left = <int>[];
  @override
  bool get isChatConnected => true;
  @override
  ChatConnectionStatus get chatStatus => ChatConnectionStatus.connected;
  @override
  Future<void> connect() async {}
  @override
  Future<void> joinConversation(int id) async {
    joined.add(id);
  }

  @override
  Future<void> leaveConversation(int id) async {
    left.add(id);
  }

  @override
  Future<void> setActiveConversation(int id, bool active) async {}
  @override
  Future<void> sendTyping(int id, bool typing) async {}
  @override
  Future<void> dispose() async {
    await updates.close();
    await removals.close();
    await super.dispose();
  }
}

class Repository extends ChatRepository {
  Future<ConversationSummary> Function() transfer = () async =>
      ConversationSummary.fromJson(summary('Member'));
  Repository()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));
  @override
  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async => const PagedMessages(
    items: [],
    skip: 0,
    take: 50,
    totalCount: 0,
    hasMore: false,
  );
  @override
  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) async => const PagedConversations(
    items: [],
    totalCount: 0,
    totalUnreadCount: 0,
    hasMore: false,
  );
  @override
  Future<ConversationSummary> transferOwnership(int id, int userId) =>
      transfer();
}

void main() {
  for (final nestedId in [42, 7]) {
    testWidgets(
      'Back through nested chat $nestedId reactivates the original room',
      (tester) async {
        final repo = Repository();
        final signals = Signals();
        final provider = ChatProvider(repository: repo, signalR: signals);
        addTearDown(() async {
          provider.dispose();
          await signals.dispose();
        });
        final navigator = GlobalKey<NavigatorState>();
        signals.updates.add(summary('Owner'));
        signals.updates.add({...summary('Owner'), 'id': 7});
        await tester.pumpWidget(
          ChangeNotifierProvider.value(
            value: provider,
            child: MaterialApp(
              navigatorKey: navigator,
              home: ChatRoomScreen(
                conversation: ConversationSummary.fromJson(summary('Owner')),
                currentUserId: 1,
              ),
            ),
          ),
        );
        await tester.pumpAndSettle();
        expect(provider.activeConversationId, 42);
        unawaited(
          navigator.currentState!.push<void>(
            MaterialPageRoute(
              builder: (_) =>
                  const Scaffold(body: Text('Public profile route')),
            ),
          ),
        );
        await tester.pumpAndSettle();
        unawaited(
          navigator.currentState!.push<void>(
            MaterialPageRoute(
              builder: (_) => ChatRoomScreen(
                conversation: ConversationSummary.fromJson({
                  ...summary('Owner'),
                  'id': nestedId,
                }),
                currentUserId: 1,
              ),
            ),
          ),
        );
        await tester.pumpAndSettle();
        expect(provider.activeConversationId, nestedId);
        navigator.currentState!.pop();
        await tester.pumpAndSettle();
        expect(find.text('Public profile route'), findsOneWidget);
        navigator.currentState!.pop();
        await tester.pumpAndSettle();
        expect(provider.activeConversationId, 42);
        expect(signals.joined.last, 42);
        expect(signals.left, contains(nestedId));
        await tester.pumpWidget(const SizedBox());
        await tester.pumpAndSettle();
      },
    );
  }

  testWidgets(
    'Current removed room is not automatically reopened by route recovery',
    (tester) async {
      final repo = Repository();
      final signals = Signals();
      final provider = ChatProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });
      signals.updates.add(summary('Owner'));
      await tester.pumpWidget(
        ChangeNotifierProvider.value(
          value: provider,
          child: MaterialApp(
            home: ChatRoomScreen(
              conversation: ConversationSummary.fromJson(summary('Owner')),
              currentUserId: 1,
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      final joins = signals.joined.length;
      signals.removals.add({'conversationId': 42, 'totalUnreadCount': 0});
      await tester.pumpAndSettle();
      expect(provider.activeConversationId, isNull);
      expect(provider.conversationById(42), isNull);
      expect(signals.joined.length, joins);
      await tester.pumpWidget(const SizedBox());
      await tester.pumpAndSettle();
    },
  );

  testWidgets(
    'Live effective Owner summary changes member actions and transfer updates permissions',
    (tester) async {
      final repo = Repository();
      final signals = Signals();
      final provider = ChatProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });
      signals.updates.add(summary('Member'));
      await tester.pumpWidget(
        ChangeNotifierProvider.value(
          value: provider,
          child: MaterialApp(
            home: ChatRoomScreen(
              conversation: ConversationSummary.fromJson(summary('Member')),
              currentUserId: 1,
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byTooltip('Conversation options'));
      await tester.pumpAndSettle();
      expect(find.text('Rename group'), findsNothing);
      await tester.tap(find.text('View members'));
      await tester.pumpAndSettle();
      expect(find.byTooltip('Member actions'), findsNothing);
      signals.updates.add(summary('Owner'));
      await tester.pumpAndSettle();
      expect(find.byTooltip('Member actions'), findsOneWidget);
      await tester.tap(find.byTooltip('Member actions'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Make owner'));
      await tester.pumpAndSettle();
      expect(find.text('Transfer ownership'), findsOneWidget);
      await tester.tap(find.widgetWithText(FilledButton, 'Confirm'));
      await tester.pumpAndSettle();
      expect(provider.conversationById(42)?.myRole, 'Member');
      expect(find.byTooltip('Member actions'), findsNothing);
      await tester.pumpWidget(const SizedBox());
      await tester.pumpAndSettle();
    },
  );
  test('Pending ownership response cannot restore a removed room', () async {
    final repo = Repository();
    final signals = Signals();
    final provider = ChatProvider(repository: repo, signalR: signals);
    addTearDown(() async {
      provider.dispose();
      await signals.dispose();
    });
    signals.updates.add(summary('Owner'));
    final pending = Completer<ConversationSummary>();
    repo.transfer = () => pending.future;
    final operation = provider.transferOwnership(42, 2);
    signals.removals.add({'conversationId': 42, 'totalUnreadCount': 0});
    pending.complete(ConversationSummary.fromJson(summary('Member')));
    await operation;
    expect(provider.conversationById(42), isNull);
  });
}
