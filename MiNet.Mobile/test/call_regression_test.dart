import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:minet_mobile/features/calls/call_controller.dart';
import 'package:minet_mobile/features/calls/models/call_models.dart';
import 'package:minet_mobile/features/calls/services/call_media.dart';
import 'package:minet_mobile/features/calls/services/call_signaling.dart';
import 'package:minet_mobile/features/calls/widgets/call_overlay.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';

Map<String, dynamic> callJson({int id = 23, int caller = 1, int status = 0, int kind = 0}) => {
  'id': id, 'conversationId': 9, 'initiatedByUserId': caller, 'kind': kind,
  'status': status, 'expiresAt': DateTime.now().add(const Duration(seconds: 40)).toIso8601String(),
  'participants': [{'userId': 1, 'name': 'Alice'}, {'userId': 2, 'name': 'Bob'}],
};
const conversation = ConversationSummary(id: 9, isGroup: false,
  members: [ConversationMember(userId: 1, name: 'Alice'), ConversationMember(userId: 2, name: 'Bob')]);

class FakeSignaling implements CallSignaling {
  final eventStream = StreamController<CallEvent>.broadcast(sync: true);
  final statusStream = StreamController<CallConnectionStatus>.broadcast(sync: true);
  final calls = <String>[];
  Completer<Object?>? startGate;
  Completer<Object?>? acceptGate;
  bool disposed = false;
  int caller = 1;
  @override Stream<CallEvent> get events => eventStream.stream;
  @override Stream<CallConnectionStatus> get connectionChanges => statusStream.stream;
  @override Future<void> connect() async { statusStream.add(CallConnectionStatus.connected); }
  @override Future<Object?> invoke(String method, List<Object> arguments) async {
    calls.add(method);
    if (method == 'StartCall') return startGate?.future ?? callJson(caller: caller, kind: arguments[1] as int);
    if (method == 'AcceptCall') return acceptGate?.future ?? callJson(caller: caller, status: 1);
    if (method == 'ResumeCall') return callJson(caller: caller, status: 1);
    if (method == 'CancelCall' || method == 'EndCall' || method == 'DeclineCall') return callJson(caller: caller, status: 6);
    return null;
  }
  void state({int status = 0, int? initiatedBy, int kind = 0, int id = 23}) {
    eventStream.add(CallEvent('CallStateChanged', callJson(status: status, caller: initiatedBy ?? caller, kind: kind, id: id)));
  }
  void signal(String type, {int sender = 2, int id = 23}) => eventStream.add(CallEvent('CallSignal', {
    'callId': id, 'senderId': sender, 'signalType': type,
    'payload': type == 'ice' ? {'candidate': 'candidate:test', 'sdpMid': '0', 'sdpMLineIndex': 0} : {'type': type, 'sdp': 'test'},
  }));
  @override Future<void> dispose() async { disposed = true; }
  @override dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class FakeMedia implements CallMedia {
  Completer<void>? acquireGate;
  Completer<void>? peerGate;
  Completer<void>? remoteGate;
  void Function(CallMediaStatus)? onState;
  void Function(Map<String, dynamic>)? onCandidate;
  int acquired = 0, initialized = 0, disposed = 0, candidates = 0, remoteDescriptions = 0, offers = 0;
  bool? video;
  bool microphone = true, camera = true;
  @override Future<void> acquire({required bool video}) async { acquired++; this.video = video; await acquireGate?.future; }
  @override Future<void> initializePeer(List<Map<String, dynamic>> iceServers, {
    required void Function(Map<String, dynamic>) onCandidate,
    required void Function(CallMediaStatus) onState, required VoidCallback onStreamsChanged}) async {
    initialized++; this.onState = onState; this.onCandidate = onCandidate; await peerGate?.future;
  }
  @override Future<Map<String, dynamic>> createOffer({bool iceRestart = false}) async { offers++; return {'type': 'offer', 'sdp': 'test'}; }
  @override Future<Map<String, dynamic>> createAnswer() async => {'type': 'answer', 'sdp': 'test'};
  @override Future<void> setRemoteDescription(Map<String, dynamic> description) async { remoteDescriptions++; await remoteGate?.future; }
  @override Future<void> addCandidate(Map<String, dynamic> candidate) async { candidates++; }
  @override void setMicrophoneEnabled(bool enabled) { microphone = enabled; }
  @override void setCameraEnabled(bool enabled) { camera = enabled; }
  @override Widget buildView({required bool local}) => SizedBox(key: ValueKey(local ? 'local-media' : 'remote-media'));
  @override Future<void> dispose() async { disposed++; }
}

class Harness {
  final signaling = FakeSignaling();
  final media = FakeMedia();
  Completer<List<Map<String, dynamic>>>? iceGate;
  late final CallController controller = CallController(createSignaling: () => signaling,
    createMedia: () => media, loadIceServers: () async => iceGate?.future ?? []);
  Harness() { controller.setSession(1, 1); }
  Future<void> connected(WidgetTester tester, {bool video = false}) async {
    await controller.start(conversation, video ? CallKind.video : CallKind.audio);
    signaling.state(status: 1, kind: video ? 1 : 0);
    await tester.pump();
  }
}

void main() {
  test('wire enums and malformed call states fail closed', () {
    expect(CallSession.fromJson(callJson(status: 2)).status, CallStatus.connected);
    expect(() => CallSession.fromJson({...callJson(), 'status': 999}), throwsFormatException);
    expect(() => CallSignal.fromJson({'payload': '[]', 'signalType': 'ice'}), throwsFormatException);
  });

  testWidgets('incoming ringing and remote state never request media', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.signaling.state(initiatedBy: 2, kind: 1);
    expect(h.controller.incomingRinging, isTrue);
    expect(h.media.acquired, 0);
    h.signaling.state(initiatedBy: 2, status: 1, kind: 1);
    expect(h.controller.hasCall, isFalse);
    expect(h.media.acquired, 0);
  });

  testWidgets('start audio cancels ringing and start video requests video only on action', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.controller.start(conversation, CallKind.audio);
    expect(h.media.video, isFalse);
    await h.controller.end();
    expect(h.signaling.calls, containsAllInOrder(['StartCall', 'CancelCall']));
    expect(h.media.disposed, greaterThan(0));
    final video = Harness(); addTearDown(video.controller.dispose);
    await video.controller.start(conversation, CallKind.video);
    expect(video.media.video, isTrue);
    await video.controller.end();
  });

  testWidgets('permission barrier cancelled before completion cannot start a call', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.media.acquireGate = Completer<void>();
    final pending = h.controller.start(conversation, CallKind.video);
    await h.controller.end();
    h.media.acquireGate!.complete(); await pending;
    expect(h.signaling.calls, isNot(contains('StartCall')));
    expect(h.media.disposed, greaterThanOrEqualTo(1));
    expect(h.controller.hasCall, isFalse);
  });

  testWidgets('late StartCall response is cancelled without reopening media', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.signaling.startGate = Completer<Object?>();
    final pending = h.controller.start(conversation, CallKind.audio);
    await tester.pump(); await h.controller.end();
    h.signaling.startGate!.complete(callJson()); await pending;
    expect(h.signaling.calls, contains('CancelCall'));
    expect(h.controller.hasCall, isFalse);
    expect(h.media.initialized, 0);
  });

  testWidgets('terminal during Accept permission barrier prevents AcceptCall', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.signaling.caller = 2; h.signaling.state();
    h.media.acquireGate = Completer<void>();
    final pending = h.controller.accept();
    h.signaling.state(status: 4);
    h.media.acquireGate!.complete(); await pending;
    expect(h.signaling.calls, isNot(contains('AcceptCall')));
    expect(h.media.disposed, greaterThan(0));
  });

  testWidgets('late accepted response is ended after local decline', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.signaling.caller = 2; h.signaling.state();
    h.signaling.acceptGate = Completer<Object?>();
    final pending = h.controller.accept();
    await tester.pump(); await h.controller.decline();
    h.signaling.acceptGate!.complete(callJson(caller: 2, status: 1)); await pending;
    expect(h.signaling.calls, containsAllInOrder(['AcceptCall', 'DeclineCall', 'EndCall']));
    expect(h.controller.hasCall, isFalse);
  });

  testWidgets('terminal while loading ICE never creates a peer', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.iceGate = Completer<List<Map<String, dynamic>>>();
    await h.controller.start(conversation, CallKind.audio);
    h.signaling.state(status: 1); await tester.pump();
    h.signaling.state(status: 6); h.iceGate!.complete([]); await tester.pump();
    expect(h.media.initialized, 0); expect(h.controller.hasCall, isFalse);
  });

  testWidgets('logout fences an old StartCall response from a new session', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.signaling.startGate = Completer<Object?>();
    final pending = h.controller.start(conversation, CallKind.audio); await tester.pump();
    h.controller.setSession(0, 2);
    h.signaling.startGate!.complete(callJson()); await pending;
    expect(h.media.disposed, greaterThan(0));
    expect(h.signaling.calls, ['StartCall']); expect(h.controller.hasCall, isFalse);
  });

  testWidgets('terminal replay and nonparticipant signals are ignored', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.signaling.signal('answer', sender: 99); h.signaling.signal('answer', id: 999);
    await tester.pump(); expect(h.media.remoteDescriptions, 0);
    h.signaling.state(status: 6); h.signaling.state(status: 0, initiatedBy: 2);
    expect(h.controller.hasCall, isFalse); expect(h.media.acquired, 1);
  });

  testWidgets('server Connected does not claim local media connected or heartbeat', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester); h.signaling.state(status: 2);
    await tester.pump(const Duration(seconds: 6));
    expect(h.controller.isMediaConnected, isFalse);
    expect(h.signaling.calls, isNot(contains('HeartbeatCall')));
    await h.controller.end();
  });

  testWidgets('media heartbeat runs every five seconds only while peer connected', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester); h.media.onState!(CallMediaStatus.connected); await tester.pump();
    await tester.pump(const Duration(seconds: 5));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    h.media.onState!(CallMediaStatus.disconnected);
    await tester.pump(const Duration(seconds: 6));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    await tester.pump(const Duration(seconds: 7));
    expect(h.controller.hasCall, isFalse); expect(h.media.disposed, greaterThan(0));
  });

  testWidgets('ICE waits for remote description and is bounded including active work', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.signaling.signal('ice'); await tester.pump(); expect(h.media.candidates, 0);
    h.signaling.signal('answer'); await tester.pump(); expect(h.media.candidates, 1);
    h.media.remoteGate = Completer<void>(); h.signaling.signal('answer');
    for (var i = 0; i < CallController.maxPendingSignals; i++) { h.signaling.signal('ice'); }
    expect(h.controller.hasCall, isFalse); expect(h.media.disposed, greaterThan(0));
    h.media.remoteGate!.complete(); await tester.pump();
  });

  testWidgets('peer initialization barrier cannot resume a terminated call', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    h.media.peerGate = Completer<void>(); await h.connected(tester);
    await h.controller.end(); h.media.peerGate!.complete(); await tester.pump();
    expect(h.media.offers, 0); expect(h.media.disposed, greaterThan(0));
  });

  testWidgets('foreground exit and owning route disposal stop media', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose); await h.connected(tester);
    h.controller.setForeground(false); expect(h.controller.hasCall, isFalse);
    final route = Harness(); addTearDown(route.controller.dispose); await route.connected(tester);
    route.controller.routeDisposed(100); await tester.pump(); expect(route.controller.hasCall, isTrue);
    route.controller.routeDisposed(9); await tester.pump(); expect(route.controller.hasCall, isFalse);
    expect(route.media.disposed, greaterThan(0));
  });

  testWidgets('media failure cleans all resources and ends the accepted call', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose); await h.connected(tester);
    h.media.onState!(CallMediaStatus.failed); await tester.pump();
    expect(h.controller.hasCall, isFalse); expect(h.signaling.calls, contains('EndCall'));
    expect(h.media.disposed, greaterThan(0));
  });

  testWidgets('private two active members and signaling readiness gate Start', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    expect(h.controller.canCall(conversation), isTrue);
    expect(h.controller.canCall(const ConversationSummary(id: 9, isGroup: true, members: [])), isFalse);
    expect(h.controller.canCall(const ConversationSummary(id: 9, isGroup: false,
      members: [ConversationMember(userId: 1, name: 'Alice')])), isFalse);
    h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
    await h.controller.start(conversation, CallKind.audio); expect(h.media.acquired, 0);
  });

  testWidgets('overlay accepts declines and renders a narrow screen without overflow', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    tester.view.physicalSize = const Size(390, 844);
    tester.view.devicePixelRatio = 1; addTearDown(tester.view.resetPhysicalSize); addTearDown(tester.view.resetDevicePixelRatio);
    await tester.pumpWidget(ChangeNotifierProvider.value(value: h.controller,
      child: MaterialApp(builder: (_, child) => CallOverlay(child: child!), home: const Scaffold(body: Text('Chat')))));
    h.signaling.caller = 2; h.signaling.state(kind: 1); await tester.pump();
    expect(find.text('Accept'), findsOneWidget); expect(h.media.acquired, 0);
    await tester.tap(find.text('Decline')); await tester.pump();
    expect(h.signaling.calls, contains('DeclineCall')); expect(find.text('Accept'), findsNothing);
    expect(tester.takeException(), isNull);
  });
}
