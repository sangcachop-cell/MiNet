import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/calls/call_controller.dart';
import 'package:minet_mobile/features/calls/models/call_models.dart';
import 'package:minet_mobile/features/calls/services/call_media.dart';
import 'package:minet_mobile/features/calls/services/call_signaling.dart';
import 'package:minet_mobile/features/calls/widgets/call_overlay.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/screens/chat_room_screen.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';

final _now = DateTime(2026, 12, 6, 10);
const _conversation = ConversationSummary(
  id: 42,
  isGroup: true,
  title: 'Read visibility room',
  myRole: 'Owner',
  lastReadMessageId: 100,
  members: [
    ConversationMember(userId: 1, name: 'Me', role: 'Owner'),
    ConversationMember(userId: 2, name: 'Peer'),
  ],
);

ChatMessage _message(int id) => ChatMessage(
  id: id,
  conversationId: 42,
  senderId: 2,
  senderName: 'Peer',
  content: 'Message $id',
  type: ChatMessageType.text,
);

class _ChatSignals extends SignalRService {
  final messages = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  final activeHints = <bool>[];
  final joined = <int>[];
  _ChatSignals() : super(tokenStorage: MemoryTokenStorage());
  @override
  Stream<Map<String, dynamic>> get onReceiveMessage => messages.stream;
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
  Future<void> leaveConversation(int id) async {}
  @override
  Future<void> setActiveConversation(int id, bool active) async {
    activeHints.add(active);
  }

  @override
  Future<void> sendTyping(int id, bool typing) async {}
  @override
  Future<void> dispose() async {
    await messages.close();
    await super.dispose();
  }
}

class _Repository extends ChatRepository {
  final messages = [for (var id = 71; id <= 100; id++) _message(id)];
  final reads = <int>[];
  Completer<void>? readGate;
  _Repository()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));
  @override
  Future<ConversationSummary> getConversation(int id) async => _conversation;
  @override
  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) async => const PagedConversations(
    items: [_conversation],
    totalCount: 1,
    totalUnreadCount: 0,
    hasMore: false,
  );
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
    items: messages
        .where((m) => afterId == null || m.id > afterId)
        .where((m) => throughId == null || m.id <= throughId)
        .toList(),
    skip: 0,
    take: 50,
    totalCount: messages.length,
    hasMore: false,
    latestMessageId: messages.last.id,
    nextAfterId: messages.last.id,
  );
  @override
  Future<Map<String, dynamic>> markRead(int id, int lastMessageId) async {
    reads.add(lastMessageId);
    final gate = readGate;
    readGate = null;
    await gate?.future;
    return {
      'conversationId': id,
      'userId': 1,
      'lastReadMessageId': lastMessageId,
    };
  }
}

class _CallSignals implements CallSignaling {
  final eventStream = StreamController<CallEvent>.broadcast(sync: true);
  final statuses = StreamController<CallConnectionStatus>.broadcast(sync: true);
  Map<String, dynamic> state(int status) => {
    'id': 7,
    'conversationId': 9,
    'initiatedByUserId': 2,
    'kind': 0,
    'status': status,
    'expiresAt': _now.add(const Duration(seconds: 40)).toIso8601String(),
    'participants': [
      {'userId': 1, 'name': 'Me'},
      {'userId': 2, 'name': 'Peer'},
    ],
  };
  @override
  Stream<CallEvent> get events => eventStream.stream;
  @override
  Stream<CallConnectionStatus> get connectionChanges => statuses.stream;
  @override
  Future<void> connect() async {
    statuses.add(CallConnectionStatus.connected);
  }

  void incoming() => eventStream.add(CallEvent('IncomingCall', state(0)));
  @override
  Future<Object?> invoke(String method, List<Object> arguments) async =>
      state(method == 'AcceptCall' ? 1 : 6);
  @override
  Future<void> dispose() async {
    await eventStream.close();
    await statuses.close();
  }
}

class _Media implements CallMedia {
  int acquired = 0;
  @override
  Future<void> acquire({required bool video}) async {
    acquired++;
  }

  @override
  Future<void> initializePeer(
    List<Map<String, dynamic>> iceServers, {
    required void Function(Map<String, dynamic>) onCandidate,
    required void Function(CallMediaStatus) onState,
    required VoidCallback onStreamsChanged,
  }) async {}
  @override
  Future<Map<String, dynamic>> createOffer({bool iceRestart = false}) async => {
    'type': 'offer',
    'sdp': 'test',
  };
  @override
  Future<Map<String, dynamic>> createAnswer() async => {
    'type': 'answer',
    'sdp': 'test',
  };
  @override
  Future<void> setRemoteDescription(Map<String, dynamic> description) async {}
  @override
  Future<void> addCandidate(Map<String, dynamic> candidate) async {}
  @override
  void setMicrophoneEnabled(bool enabled) {}
  @override
  void setCameraEnabled(bool enabled) {}
  @override
  Widget buildView({required bool local}) => const SizedBox.shrink();
  @override
  Future<void> dispose() async {}
}

class _Harness {
  final repository = _Repository();
  final signals = _ChatSignals();
  final callSignals = _CallSignals();
  final media = _Media();
  final navigator = GlobalKey<NavigatorState>();
  late final provider = ChatProvider(repository: repository, signalR: signals);
  late final calls = CallController(
    createSignaling: () => callSignals,
    createMedia: () => media,
    loadIceServers: () async => [],
    now: () => _now,
  );
  Future<void> mount(WidgetTester tester, {bool withCalls = true}) async {
    calls.setSession(1, 1);
    provider.setCurrentUser(1);
    await provider.getConversation(42);
    final app = MaterialApp(
      navigatorKey: navigator,
      builder: withCalls ? (_, child) => CallOverlay(child: child!) : null,
      home: const ChatRoomScreen(conversation: _conversation, currentUserId: 1),
    );
    await tester.pumpWidget(
      ChangeNotifierProvider.value(
        value: provider,
        child: withCalls
            ? ChangeNotifierProvider.value(value: calls, child: app)
            : app,
      ),
    );
    await tester.pumpAndSettle();
    expect(
      repository.reads,
      isEmpty,
      reason: 'Initial history is already read',
    );
    addTearDown(() async {
      provider.dispose();
      calls.dispose();
      await signals.dispose();
    });
  }

  void receive(int id) {
    repository.messages.add(_message(id));
    signals.messages.add({
      'id': id,
      'conversationId': 42,
      'senderId': 2,
      'senderName': 'Peer',
      'content': 'Message $id',
      'type': 0,
    });
  }

  Future<void> incoming(WidgetTester tester) async {
    callSignals.incoming();
    await tester.pump();
    expect(find.text('Incoming audio call'), findsOneWidget);
    expect(media.acquired, 0);
  }

  Future<void> accept(WidgetTester tester) async {
    await tester.tap(find.text('Accept'));
    await tester.pump();
    expect(find.text('End call'), findsOneWidget);
    expect(calls.hasCall, isTrue);
  }

  Future<void> unmount(WidgetTester tester) async {
    await tester.pumpWidget(const SizedBox());
    await tester.pumpAndSettle();
  }
}

void main() {
  testWidgets(
    'Incoming and active global Call block reads until close and latest layout',
    (tester) async {
      final h = _Harness();
      await h.mount(tester);
      final roomState = tester.state(find.byType(ChatRoomScreen));
      await h.incoming(tester);
      h.receive(101);
      await tester.pump();
      expect(h.repository.reads, isEmpty, reason: 'Incoming Call covers Chat');
      expect(h.signals.activeHints.last, isFalse);
      await h.accept(tester);
      await tester.longPress(find.byTooltip('Mute microphone'));
      await tester.pump();
      expect(find.text('Mute microphone'), findsOneWidget);
      expect(tester.state(find.byType(ChatRoomScreen)), same(roomState));
      h.receive(102);
      await tester.pump();
      expect(h.repository.reads, isEmpty, reason: 'Active Call covers Chat');
      await h.calls.end();
      expect(
        h.repository.reads,
        isEmpty,
        reason: 'Closing must wait for layout',
      );
      await tester.pump();
      expect(h.repository.reads, [102]);
      await tester.pump();
      expect(h.repository.reads, [102], reason: 'Latest cursor is sent once');
      expect(tester.state(find.byType(ChatRoomScreen)), same(roomState));
      expect(h.signals.joined, [42]);
      expect(tester.takeException(), isNull);
      await h.unmount(tester);
    },
  );

  testWidgets('Queued Chat frame rechecks an incoming Call before reading', (
    tester,
  ) async {
    final h = _Harness();
    await h.mount(tester);
    h.receive(101);
    // Register before build queues its read, so Call starts just before that read.
    tester.binding.addPostFrameCallback((_) => h.callSignals.incoming());
    await tester.pump();
    expect(h.calls.hasCall, isTrue);
    expect(h.repository.reads, isEmpty);
    await tester.pump();
    await h.calls.end();
    expect(h.repository.reads, isEmpty);
    await tester.pump();
    expect(h.repository.reads, [101]);
    await h.unmount(tester);
  });

  testWidgets('In-flight receipt cannot drain a queued cursor under Call', (
    tester,
  ) async {
    final h = _Harness();
    await h.mount(tester);
    final pending = h.repository.readGate = Completer<void>();
    h.receive(101);
    await tester.pump();
    expect(h.repository.reads, [101]);
    h.receive(102);
    await tester.pump();
    expect(h.repository.reads, [101]);
    await h.incoming(tester);
    pending.complete();
    await tester.pump();
    expect(h.repository.reads, [
      101,
    ], reason: 'Only the earlier request may finish');
    await h.accept(tester);
    h.receive(103);
    await tester.pump();
    expect(h.repository.reads, [101]);
    await h.calls.end();
    expect(h.repository.reads, [101]);
    await tester.pump();
    expect(h.repository.reads, [101, 103]);
    await h.unmount(tester);
  });

  for (final reason in ['hidden route', 'not latest', 'local overlay']) {
    testWidgets('Closing Call cannot read while Chat has $reason', (
      tester,
    ) async {
      final h = _Harness();
      await h.mount(tester);
      if (reason == 'hidden route') {
        unawaited(
          h.navigator.currentState!.push<void>(
            MaterialPageRoute(
              builder: (_) => const Scaffold(body: Text('Another route')),
            ),
          ),
        );
        await tester.pumpAndSettle();
      } else if (reason == 'not latest') {
        final list = tester.widget<ListView>(find.byType(ListView).first);
        list.controller!.jumpTo(200);
        await tester.pump();
        expect(find.text('Jump to latest'), findsOneWidget);
      } else {
        await tester.tap(find.text('Read visibility room'));
        await tester.pumpAndSettle();
        expect(find.text('Group members'), findsOneWidget);
      }
      await h.incoming(tester);
      h.receive(101);
      await tester.pump();
      await h.accept(tester);
      h.receive(102);
      await tester.pump();
      await h.calls.end();
      await tester.pumpAndSettle();
      expect(h.repository.reads, isEmpty);
      if (reason == 'not latest') {
        await tester.tap(find.text('2 new messages'));
      } else {
        h.navigator.currentState!.pop();
      }
      await tester.pumpAndSettle();
      expect(h.repository.reads.last, 102);
      await h.unmount(tester);
    });
  }

  testWidgets('Chat without a CallController provider keeps visible reads', (
    tester,
  ) async {
    final h = _Harness();
    await h.mount(tester, withCalls: false);
    h.receive(101);
    expect(h.repository.reads, isEmpty);
    await tester.pump();
    expect(h.repository.reads, [101]);
    expect(tester.takeException(), isNull);
    await h.unmount(tester);
  });
}
