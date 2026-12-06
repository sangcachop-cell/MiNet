import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:signalr_netcore/signalr_client.dart';

class ControlledHub implements HubConnection {
  HubConnectionState currentState = HubConnectionState.Disconnected;
  Completer<void>? startGate;
  Completer<Object?>? joinGate;
  final calls = <({String method, List<Object> args})>[];
  ReconnectingCallback? reconnecting;
  ReconnectedCallback? reconnected;
  int starts = 0;
  bool failActive = false;
  @override
  HubConnectionState get state => currentState;
  @override
  Future<void> start() async {
    starts++;
    currentState = HubConnectionState.Connecting;
    await startGate?.future;
    currentState = HubConnectionState.Connected;
  }

  @override
  Future<void> stop() async {
    currentState = HubConnectionState.Disconnected;
  }

  @override
  Future<Object?> invoke(String methodName, {List<Object>? args}) async {
    calls.add((method: methodName, args: List.of(args ?? [])));
    if (methodName == 'JoinConversation') return joinGate?.future;
    if (methodName == 'SetActiveConversation' && failActive) {
      failActive = false;
      throw StateError('Active hint failed');
    }
    return null;
  }

  @override
  void onreconnecting(ReconnectingCallback callback) {
    reconnecting = callback;
  }

  @override
  void onreconnected(ReconnectedCallback callback) {
    reconnected = callback;
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => null;
}

Future<void> settle() async {
  for (var n = 0; n < 12; n++) {
    await Future<void>.delayed(Duration.zero);
  }
}

void main() {
  test(
    'Chat Join and Send complete while notification start remains held',
    () async {
      final chat = ControlledHub();
      final notification = ControlledHub()..startGate = Completer<void>();
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? notification : chat,
      );
      addTearDown(service.dispose);
      var allStarted = false, joined = false, sent = false;
      final connecting = service.connect().then((_) => allStarted = true);
      await settle();
      expect(service.isChatConnected, isTrue);
      final joining = service.joinConversation(42).then((_) => joined = true);
      await settle();
      final sending = service
          .sendMessage(conversationId: 42, content: 'Hello')
          .then((_) => sent = true);
      await settle();
      final beforeRelease = (
        joined: joined,
        sent: sent,
        allStarted: allStarted,
        methods: chat.calls.map((c) => c.method).toList(),
      );
      notification.startGate!.complete();
      await Future.wait([connecting, joining, sending]);
      expect(beforeRelease.joined, isTrue);
      expect(beforeRelease.sent, isTrue);
      expect(beforeRelease.allStarted, isTrue);
      expect(
        beforeRelease.methods,
        containsAllInOrder(['JoinConversation', 'SendMessage']),
      );
    },
  );

  test('Send waits for the exact room Join acknowledgement', () async {
    final chat = ControlledHub()..joinGate = Completer<Object?>();
    final service = SignalRService(
      tokenStorage: MemoryTokenStorage(),
      connectionFactory: (url, _) =>
          url.contains('notificationHub') ? ControlledHub() : chat,
    );
    addTearDown(service.dispose);
    await service.connect();
    final joining = service.joinConversation(42);
    await settle();
    final sending = service.sendMessage(conversationId: 42, content: 'Hello');
    await settle();
    final methodsBeforeJoin = chat.calls.map((c) => c.method).toList();
    chat.joinGate!.complete();
    await Future.wait([joining, sending]);
    expect(methodsBeforeJoin, isNot(contains('SendMessage')));
    expect(
      chat.calls.map((c) => c.method),
      containsAllInOrder(['JoinConversation', 'SendMessage']),
    );
    expect(
      chat.calls.where((c) => c.method == 'JoinConversation'),
      hasLength(1),
    );
  });

  test('Active hints coalesce duplicate visibility and renew the 45 second server lease', () async {
    final chat = ControlledHub();
    var clock = DateTime(2026, 12, 6, 8);
    final service = SignalRService(
      tokenStorage: MemoryTokenStorage(),
      connectionFactory: (url, _) =>
          url.contains('notificationHub') ? ControlledHub() : chat,
      now: () => clock,
    );
    addTearDown(service.dispose);
    await service.connect();
    await service.joinConversation(42);
    await service.setActiveConversation(42, true);
    for (var n = 0; n < 30; n++) {
      await service.setActiveConversation(42, true);
    }
    clock = clock.add(const Duration(seconds: 20));
    await service.setActiveConversation(42, true);
    await service.setActiveConversation(42, false);
    await service.setActiveConversation(42, false);
    expect(
      chat.calls
          .where((c) => c.method == 'SetActiveConversation')
          .map((c) => c.args),
      [
        [42, true],
        [42, true],
        [42, false],
      ],
    );
  });

  test(
    'A failed active hint retries and reconnect resets the visibility hint',
    () async {
      final chat = ControlledHub();
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? ControlledHub() : chat,
      );
      addTearDown(service.dispose);
      await service.connect();
      await service.joinConversation(42);
      chat.failActive = true;
      await expectLater(
        service.setActiveConversation(42, true),
        throwsStateError,
      );
      await service.setActiveConversation(42, true);
      chat.currentState = HubConnectionState.Reconnecting;
      chat.reconnecting?.call();
      chat.currentState = HubConnectionState.Connected;
      chat.reconnected?.call();
      await settle();
      await service.setActiveConversation(42, true);
      expect(
        chat.calls.where((c) => c.method == 'SetActiveConversation'),
        hasLength(3),
      );
    },
  );
  test(
    'Delayed Chat startup shares one start and one Join for concurrent callers',
    () async {
      final chat = ControlledHub()..startGate = Completer<void>();
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? ControlledHub() : chat,
      );
      addTearDown(service.dispose);
      final connecting = service.connect();
      var joined = false, sent = false;
      final joining = service.joinConversation(42).then((_) => joined = true);
      final anotherJoin = service.joinConversation(42);
      final sending = service
          .sendMessage(conversationId: 42, content: 'Hello')
          .then((_) => sent = true);
      await settle();
      expect(chat.starts, 1);
      expect(chat.calls, isEmpty);
      expect(joined, isFalse);
      expect(sent, isFalse);
      chat.startGate!.complete();
      await Future.wait([connecting, joining, anotherJoin, sending]);
      expect(chat.calls.map((c) => c.method), [
        'JoinConversation',
        'SendMessage',
      ]);
    },
  );

  test(
    'Leave during delayed Chat start cancels queued Join and Send',
    () async {
      final chat = ControlledHub()..startGate = Completer<void>();
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? ControlledHub() : chat,
      );
      addTearDown(service.dispose);
      final connecting = service.connect();
      final joining = expectLater(
        service.joinConversation(42),
        throwsStateError,
      );
      final sending = expectLater(
        service.sendMessage(conversationId: 42, content: 'Old draft'),
        throwsStateError,
      );
      await settle();
      await service.leaveConversation(42);
      chat.startGate!.complete();
      await Future.wait([connecting, joining, sending]);
      expect(chat.calls, isEmpty);
    },
  );

  test('Leave while Join is held rejects the queued Send and allows a fresh rejoin', () async {
    final chat = ControlledHub()..joinGate = Completer<Object?>();
    final service = SignalRService(
      tokenStorage: MemoryTokenStorage(),
      connectionFactory: (url, _) =>
          url.contains('notificationHub') ? ControlledHub() : chat,
    );
    addTearDown(service.dispose);
    await service.connect();
    final joining = expectLater(service.joinConversation(42), throwsStateError);
    await settle();
    final sending = expectLater(
      service.sendMessage(conversationId: 42, content: 'Old draft'),
      throwsStateError,
    );
    await settle();
    await service.leaveConversation(42);
    chat.joinGate!.complete();
    await Future.wait([joining, sending]);
    expect(chat.calls.where((c) => c.method == 'SendMessage'), isEmpty);
    chat.joinGate = null;
    await service.joinConversation(42);
    await service.sendMessage(conversationId: 42, content: 'New draft');
    expect(chat.calls.map((c) => c.method), [
      'JoinConversation',
      'LeaveConversation',
      'JoinConversation',
      'SendMessage',
    ]);
  });

  test(
    'Join failure rejects Send rather than losing the sender group echo',
    () async {
      final chat = ControlledHub()..joinGate = Completer<Object?>();
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? ControlledHub() : chat,
      );
      addTearDown(service.dispose);
      await service.connect();
      final joining = expectLater(
        service.joinConversation(42),
        throwsStateError,
      );
      await settle();
      final sending = expectLater(
        service.sendMessage(conversationId: 42, content: 'Kept draft'),
        throwsStateError,
      );
      await settle();
      chat.joinGate!.completeError(StateError('Join rejected'));
      await Future.wait([joining, sending]);
      expect(chat.calls.where((c) => c.method == 'SendMessage'), isEmpty);
    },
  );

  test(
    'Disconnect while Join is held never sends through a new auth connection',
    () async {
      final old = ControlledHub()..joinGate = Completer<Object?>();
      var current = old;
      final service = SignalRService(
        tokenStorage: MemoryTokenStorage(),
        connectionFactory: (url, _) =>
            url.contains('notificationHub') ? ControlledHub() : current,
      );
      addTearDown(service.dispose);
      await service.connect();
      final joining = expectLater(
        service.joinConversation(42),
        throwsStateError,
      );
      await settle();
      final sending = expectLater(
        service.sendMessage(conversationId: 42, content: 'Old session draft'),
        throwsStateError,
      );
      await settle();
      await service.disconnect();
      current = ControlledHub();
      await service.connect();
      await service.joinConversation(42);
      old.joinGate!.complete();
      await Future.wait([joining, sending]);
      expect(old.calls.where((c) => c.method == 'SendMessage'), isEmpty);
      expect(current.calls.where((c) => c.method == 'SendMessage'), isEmpty);
    },
  );
}
