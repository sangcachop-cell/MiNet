import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:signalr_netcore/signalr_client.dart';

import 'package:minet_mobile/features/calls/call_controller.dart';
import 'package:minet_mobile/features/calls/models/call_models.dart';
import 'package:minet_mobile/features/calls/services/call_signaling.dart';

import 'call_regression_test.dart' show FakeMedia, callJson, conversation;

/// Reproduces signalr_netcore cancelling invocations before notifying reconnect.
class ClosingHub implements HubConnection {
  final handlers = <String, void Function(List<Object?>?)>{};
  final invocations = <String>[];
  final pending = <Completer<Object?>>[];
  void Function({Exception? error})? reconnecting;
  void Function({String? connectionId})? reconnected;
  void Function({Exception? error})? closed;
  String? heldMethod;
  @override
  HubConnectionState? state = HubConnectionState.Disconnected;

  @override
  void on(String methodName, MethodInvocationFunc handler) {
    handlers[methodName] = handler;
  }
  @override
  void off(String methodName, {MethodInvocationFunc? method}) {
    handlers.remove(methodName);
  }
  @override
  void onreconnecting(ReconnectingCallback callback) => reconnecting = callback;
  @override
  void onreconnected(ReconnectedCallback callback) => reconnected = callback;
  @override
  void onclose(ClosedCallback callback) => closed = callback;
  @override
  Future<void> start() async { state = HubConnectionState.Connected; }
  @override
  Future<void> stop() async { state = HubConnectionState.Disconnected; }
  @override
  Future<Object?> invoke(String methodName, {List<Object>? args}) async {
    invocations.add(methodName);
    if (methodName == heldMethod) {
      final gate = Completer<Object?>();
      pending.add(gate);
      return gate.future;
    }
    if (methodName == 'StartCall') return callJson();
    if (methodName == 'ResumeCall') return callJson(status: 2);
    return null;
  }

  void interrupt() {
    for (final gate in pending) {
      if (!gate.isCompleted) gate.completeError(StateError('Invocation canceled due to the underlying connection being closed.'));
    }
    state = HubConnectionState.Reconnecting;
    reconnecting?.call(error: Exception('Socket closed'));
  }
  void recover() {
    heldMethod = null;
    state = HubConnectionState.Connected;
    reconnected?.call(connectionId: 'replacement');
  }
  void accepted() => handlers['CallStateChanged']?.call([callJson(status: 1)]);
  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  for (final method in ['RelayCallSignal', 'MarkCallConnected']) {
    testWidgets('socket cancellation of $method cannot end a recoverable call', (tester) async {
      final hub = ClosingHub();
      final signaling = SignalRCallSignaling(
        readToken: () async => 'fixture',
        refreshToken: () async => false,
        isSessionCurrent: () => true,
        createHub: () => hub,
      );
      final media = FakeMedia();
      final controller = CallController(createSignaling: () => signaling, createMedia: () => media, loadIceServers: () async => []);
      addTearDown(controller.dispose);
      controller.setSession(1, 1);
      await tester.pump();
      await controller.start(conversation, CallKind.audio);
      hub.accepted(); await tester.pump();
      hub.heldMethod = method;
      if (method == 'RelayCallSignal') media.onCandidate!({'candidate': 'pending-candidate'});
      media.onState!(CallMediaStatus.connected);
      await tester.pump();
      expect(hub.pending, isNotEmpty);
      hub.interrupt(); await tester.pump();
      expect(controller.hasCall, isTrue);
      expect(media.disposed, 0);
      expect(controller.connection, CallConnectionStatus.reconnecting);
      hub.recover(); await tester.pump();
      expect(hub.invocations, contains('ResumeCall'));
      expect(controller.hasCall, isTrue);
      expect(controller.error, isNull);
      await controller.end();
    });
  }
}
