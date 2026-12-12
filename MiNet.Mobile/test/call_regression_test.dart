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
  Completer<Object?>? heartbeatGate;
  Completer<Object?>? resumeGate;
  Completer<Object?>? markGate;
  Completer<Object?>? relayGate;
  String? relayType;
  int heartbeatFailures = 0;
  bool disposed = false;
  int caller = 1;
  @override Stream<CallEvent> get events => eventStream.stream;
  @override Stream<CallConnectionStatus> get connectionChanges => statusStream.stream;
  @override Future<void> connect() async { statusStream.add(CallConnectionStatus.connected); }
  @override Future<Object?> invoke(String method, List<Object> arguments) async {
    calls.add(method);
    if (method == 'StartCall') return startGate?.future ?? callJson(caller: caller, kind: arguments[1] as int);
    if (method == 'AcceptCall') return acceptGate?.future ?? callJson(caller: caller, status: 1);
    if (method == 'ResumeCall') return resumeGate?.future ?? callJson(caller: caller, status: 1);
    if (method == 'MarkCallConnected') return markGate?.future;
    if (method == 'RelayCallSignal' && arguments[1] == relayType) return relayGate?.future;
    if (method == 'HeartbeatCall') {
      if (heartbeatFailures > 0) { heartbeatFailures--; throw StateError('Transient heartbeat failure'); }
      return heartbeatGate?.future;
    }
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
  Completer<Map<String, dynamic>>? offerGate;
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
  @override Future<Map<String, dynamic>> createOffer({bool iceRestart = false}) async { offers++; return offerGate?.future ?? {'type': 'offer', 'sdp': 'test'}; }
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

  testWidgets('successful heartbeat cancels grace after a transient failure', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    h.signaling.heartbeatFailures = 1;
    await tester.pump(const Duration(seconds: 5));
    await tester.pump(const Duration(seconds: 5));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(2));
    await tester.pump(const Duration(seconds: 8));
    expect(h.controller.hasCall, isTrue);
    expect(h.controller.isMediaConnected, isTrue);
    expect(h.media.disposed, 0);
    expect(h.signaling.calls, isNot(contains('EndCall')));
    await h.controller.end();
    await tester.pump(const Duration(seconds: 20));
    expect(h.signaling.calls.where((v) => v == 'EndCall'), hasLength(1));
  });

  testWidgets('persistent heartbeat failures still expire grace and release media', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    h.signaling.heartbeatFailures = 10;
    for (var n = 0; n < 3; n++) { await tester.pump(const Duration(seconds: 5)); }
    await tester.pump(const Duration(seconds: 3));
    expect(h.controller.hasCall, isFalse);
    expect(h.media.disposed, greaterThan(0));
    expect(h.signaling.calls.where((v) => v == 'EndCall'), hasLength(1));
  });

  testWidgets('late heartbeat success cannot cancel disconnected media grace', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final heartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    h.media.onState!(CallMediaStatus.disconnected);
    heartbeat.complete(); await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    expect(h.controller.hasCall, isFalse);
    expect(h.media.disposed, greaterThan(0));
  });

  testWidgets('obsolete heartbeat failure cannot rearm grace after media recovery', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final heartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    h.media.onState!(CallMediaStatus.disconnected);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    heartbeat.completeError(StateError('Obsolete heartbeat failure'));
    h.signaling.heartbeatGate = null; await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    expect(h.controller.hasCall, isTrue);
    expect(h.media.disposed, 0);
    await h.controller.end();
  });

  testWidgets('obsolete heartbeat failure cannot start grace while recovery mark ACK is held', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final heartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    h.media.onState!(CallMediaStatus.disconnected);
    final mark = h.signaling.markGate = Completer<Object?>();
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    heartbeat.completeError(StateError('Obsolete heartbeat failure'));
    h.signaling.heartbeatGate = null; await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    final survived = h.controller.hasCall;
    mark.complete(); await tester.pump();
    expect(survived, isTrue);
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    await h.controller.end();
  });

  testWidgets('obsolete heartbeat success cannot clear grace while ResumeCall ACK is held', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final heartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
    final resume = h.signaling.resumeGate = Completer<Object?>();
    h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
    heartbeat.complete(); h.signaling.heartbeatGate = null; await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    final expired = !h.controller.hasCall;
    resume.complete(callJson(status: 1)); await tester.pump();
    expect(expired, isTrue);
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    expect(h.media.disposed, greaterThan(0));
    await h.controller.end();
  });

  for (final failed in [false, true]) {
    testWidgets('obsolete mark ACK ${failed ? 'failure' : 'success'} cannot affect a recovered connection', (tester) async {
      final h = Harness(); addTearDown(h.controller.dispose);
      await h.connected(tester);
      final oldMark = h.signaling.markGate = Completer<Object?>();
      h.media.onState!(CallMediaStatus.connected); await tester.pump();
      h.media.onState!(CallMediaStatus.disconnected);
      final newMark = h.signaling.markGate = Completer<Object?>();
      h.media.onState!(CallMediaStatus.connected); await tester.pump();
      if (failed) { oldMark.completeError(StateError('Obsolete mark failure')); }
      else { oldMark.complete(); }
      await tester.pump(); await tester.pump(const Duration(seconds: 5));
      final survived = h.controller.hasCall;
      final prematureHeartbeats = h.signaling.calls.where((v) => v == 'HeartbeatCall').length;
      newMark.complete(); await tester.pump();
      await tester.pump(const Duration(seconds: 5));
      expect(survived, isTrue);
      expect(prematureHeartbeats, 0);
      expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
      await h.controller.end();
    });
  }

  for (final failed in [false, true]) {
    testWidgets('late heartbeat ${failed ? 'failure' : 'success'} after logout cannot affect the next session', (tester) async {
      final transports = [FakeSignaling(), FakeSignaling()];
      final media = [FakeMedia(), FakeMedia()];
      var transportIndex = 0, mediaIndex = 0;
      final controller = CallController(createSignaling: () => transports[transportIndex++],
        createMedia: () => media[mediaIndex++], loadIceServers: () async => []);
      addTearDown(controller.dispose);
      controller.setSession(1, 1);
      await controller.start(conversation, CallKind.audio);
      transports[0].state(status: 1); await tester.pump();
      media[0].onState!(CallMediaStatus.connected); await tester.pump();
      final heartbeat = transports[0].heartbeatGate = Completer<Object?>();
      await tester.pump(const Duration(seconds: 5));
      controller.setSession(0, 2); controller.setSession(1, 3);
      await controller.start(conversation, CallKind.audio);
      transports[1].state(status: 1); await tester.pump();
      media[1].onState!(CallMediaStatus.connected); await tester.pump();
      if (failed) { heartbeat.completeError(StateError('Old auth session')); }
      else { heartbeat.complete(); }
      await tester.pump(); await tester.pump(const Duration(seconds: 13));
      expect(controller.hasCall, isTrue);
      expect(media[0].disposed, greaterThan(0));
      expect(transports[0].disposed, isTrue);
      expect(media[1].disposed, 0);
      expect(transports[1].calls, isNot(contains('EndCall')));
      await controller.end();
    });
  }

  for (final failed in [false, true]) {
    testWidgets('obsolete ResumeCall ACK ${failed ? 'failure' : 'success'} cannot affect a newer recovery', (tester) async {
      final h = Harness(); addTearDown(h.controller.dispose);
      await h.connected(tester);
      h.media.onState!(CallMediaStatus.connected); await tester.pump();
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      final oldResume = h.signaling.resumeGate = Completer<Object?>();
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      final newResume = h.signaling.resumeGate = Completer<Object?>();
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      if (failed) { oldResume.completeError(StateError('Obsolete resume failure')); }
      else { oldResume.complete(callJson(status: 1)); }
      await tester.pump(); await tester.pump(const Duration(seconds: 5));
      final survived = h.controller.hasCall;
      final prematureHeartbeats = h.signaling.calls.where((v) => v == 'HeartbeatCall').length;
      newResume.complete(callJson(status: 1)); await tester.pump();
      await tester.pump(const Duration(seconds: 5));
      expect(survived, isTrue);
      expect(prematureHeartbeats, 0);
      expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
      await h.controller.end();
    });
  }

  testWidgets('old heartbeat completion cannot unlock a newer heartbeat request', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final oldHeartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    h.media.onState!(CallMediaStatus.disconnected);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final newHeartbeat = h.signaling.heartbeatGate = Completer<Object?>();
    await tester.pump(const Duration(seconds: 5));
    final callsWhileOldPending = h.signaling.calls.where((v) => v == 'HeartbeatCall').length;
    oldHeartbeat.complete(); await tester.pump();
    await tester.pump(const Duration(seconds: 5));
    final callsWhileNewPending = h.signaling.calls.where((v) => v == 'HeartbeatCall').length;
    newHeartbeat.complete(); h.signaling.heartbeatGate = null; await tester.pump();
    expect(callsWhileOldPending, 2);
    expect(callsWhileNewPending, 2);
    await tester.pump(const Duration(seconds: 5));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(3));
    await h.controller.end();
  });

  testWidgets('media recovery waits for the current ResumeCall ACK before marking connected', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    final marks = h.signaling.calls.where((v) => v == 'MarkCallConnected').length;
    h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
    final resume = h.signaling.resumeGate = Completer<Object?>();
    h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
    h.media.onState!(CallMediaStatus.disconnected);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    await tester.pump(const Duration(seconds: 5));
    final marksBeforeAck = h.signaling.calls.where((v) => v == 'MarkCallConnected').length;
    final heartbeatsBeforeAck = h.signaling.calls.where((v) => v == 'HeartbeatCall').length;
    resume.complete(callJson(status: 1)); await tester.pump();
    await tester.pump(const Duration(seconds: 5));
    expect(marksBeforeAck, marks);
    expect(heartbeatsBeforeAck, 0);
    expect(h.signaling.calls.where((v) => v == 'MarkCallConnected'), hasLength(marks + 1));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    await h.controller.end();
  });

  testWidgets('media recovery cannot clear signaling grace while ResumeCall ACK is held', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
    final resume = h.signaling.resumeGate = Completer<Object?>();
    h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
    h.media.onState!(CallMediaStatus.disconnected);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    final expired = !h.controller.hasCall;
    resume.complete(callJson(status: 1)); await tester.pump();
    expect(expired, isTrue);
    expect(h.media.disposed, greaterThan(0));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), isEmpty);
    await h.controller.end();
  });

  testWidgets('media recovery while signaling is offline preserves transport grace', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
    h.media.onState!(CallMediaStatus.disconnected);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    await tester.pump(const Duration(seconds: 13));
    expect(h.controller.hasCall, isFalse);
    expect(h.media.disposed, greaterThan(0));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), isEmpty);
  });

  for (final failed in [false, true]) {
    testWidgets('obsolete ICE restart ${failed ? 'failure' : 'success'} cannot affect a newer recovery', (tester) async {
      final h = Harness(); addTearDown(h.controller.dispose);
      await h.connected(tester);
      h.media.onState!(CallMediaStatus.connected); await tester.pump();
      final relays = h.signaling.calls.where((v) => v == 'RelayCallSignal').length;
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      h.media.onState!(CallMediaStatus.disconnected);
      final offer = h.media.offerGate = Completer<Map<String, dynamic>>();
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      final resume = h.signaling.resumeGate = Completer<Object?>();
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      if (failed) { offer.completeError(StateError('Obsolete offer failure')); }
      else { offer.complete({'type': 'offer', 'sdp': 'obsolete'}); }
      await tester.pump();
      final survived = h.controller.hasCall;
      final relaysBeforeAck = h.signaling.calls.where((v) => v == 'RelayCallSignal').length;
      h.media.offerGate = null;
      resume.complete(callJson(status: 1)); await tester.pump();
      expect(survived, isTrue);
      expect(relaysBeforeAck, relays);
      await h.controller.end();
    });
  }

  testWidgets('duplicate connected signaling status preserves the active heartbeat', (tester) async {
    final h = Harness(); addTearDown(h.controller.dispose);
    await h.connected(tester);
    h.media.onState!(CallMediaStatus.connected); await tester.pump();
    h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
    await tester.pump(const Duration(seconds: 5));
    expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
    expect(h.signaling.calls, isNot(contains('ResumeCall')));
    await h.controller.end();
  });

  for (final type in ['offer', 'answer', 'ice']) {
    for (final recover in [false, true]) {
      testWidgets('${recover ? 'obsolete' : 'current'} $type relay failure ${recover ? 'preserves a recovered call' : 'ends the call'}', (tester) async {
        final h = Harness(); addTearDown(h.controller.dispose);
        final relay = h.signaling.relayGate = Completer<Object?>();
        h.signaling.relayType = type;
        if (type == 'answer') {
          h.signaling.caller = 2; h.signaling.state();
          await h.controller.accept();
          h.signaling.signal('offer'); await tester.pump();
        } else {
          await h.connected(tester);
          if (type == 'ice') {
            h.media.onCandidate!({'candidate': 'held-local-candidate'});
            await tester.pump();
          }
        }
        expect(h.signaling.calls, contains('RelayCallSignal'));
        h.media.onState!(CallMediaStatus.connected); await tester.pump();
        if (recover) {
          h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
          h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
          expect(h.signaling.calls, containsAllInOrder(['ResumeCall', 'MarkCallConnected']));
        }
        relay.completeError(StateError('Held relay failure')); await tester.pump();
        expect(h.controller.hasCall, recover);
        expect(h.media.disposed, recover ? 0 : greaterThan(0));
        expect(h.signaling.calls.where((v) => v == 'EndCall'), hasLength(recover ? 0 : 1));
        if (recover) {
          await tester.pump(const Duration(seconds: 5));
          expect(h.signaling.calls.where((v) => v == 'HeartbeatCall'), hasLength(1));
          expect(h.controller.error, isNull);
        }
        await h.controller.end();
      });
    }
  }

  for (final failed in [false, true]) {
    testWidgets('obsolete ICE relay ${failed ? 'failure' : 'success'} drains candidates queued during recovery', (tester) async {
      final h = Harness(); addTearDown(h.controller.dispose);
      await h.connected(tester);
      final relay = h.signaling.relayGate = Completer<Object?>();
      h.signaling.relayType = 'ice';
      h.media.onCandidate!({'candidate': 'old-pending'}); await tester.pump();
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      h.media.onCandidate!({'candidate': 'new-queued'}); await tester.pump();
      expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(2));
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      h.signaling.relayGate = null;
      if (failed) { relay.completeError(StateError('Old ICE relay')); }
      else { relay.complete(); }
      await tester.pump();
      expect(h.controller.hasCall, isTrue);
      expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(4));
      expect(h.controller.pendingSignalCount, 0);
      await h.controller.end();
    });
  }

  for (final failed in [false, true]) {
    testWidgets('remote ICE queued behind obsolete answer ${failed ? 'failure' : 'success'} is drained after recovery', (tester) async {
      final h = Harness(); addTearDown(h.controller.dispose);
      final relay = h.signaling.relayGate = Completer<Object?>();
      h.signaling.relayType = 'answer';
      h.signaling.caller = 2; h.signaling.state();
      await h.controller.accept();
      h.signaling.signal('offer'); await tester.pump();
      h.signaling.signal('ice'); await tester.pump();
      expect(h.media.candidates, 0);
      h.media.onState!(CallMediaStatus.connected); await tester.pump();
      h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
      h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
      h.signaling.relayGate = null;
      if (failed) { relay.completeError(StateError('Obsolete answer relay')); }
      else { relay.complete(); }
      await tester.pump();
      expect(h.controller.hasCall, isTrue);
      expect(h.media.candidates, 1);
      expect(h.controller.pendingSignalCount, 0);
      await h.controller.end();
    });
  }

  for (final failed in [false, true]) {
    for (final barrier in ['resume-connected', 'resume-disconnected', 'mark']) {
      testWidgets('queued ICE survives old ${failed ? 'failed' : 'successful'} relay settling before $barrier ACK', (tester) async {
        final h = Harness(); addTearDown(h.controller.dispose);
        await h.connected(tester);
        h.media.onState!(CallMediaStatus.connected); await tester.pump();
        final relay = h.signaling.relayGate = Completer<Object?>();
        h.signaling.relayType = 'ice';
        h.media.onCandidate!({'candidate': 'old-pending'}); await tester.pump();
        h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
        h.media.onCandidate!({'candidate': 'queued-before-resume'}); await tester.pump();
        final resume = barrier == 'mark' ? null : (h.signaling.resumeGate = Completer<Object?>());
        final mark = barrier == 'mark' ? (h.signaling.markGate = Completer<Object?>()) : null;
        if (barrier == 'resume-disconnected') h.media.onState!(CallMediaStatus.disconnected);
        h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
        h.signaling.relayGate = null;
        if (failed) { relay.completeError(StateError('Obsolete ICE relay')); }
        else { relay.complete(); }
        await tester.pump();
        expect(h.controller.hasCall, isTrue);
        if (resume != null) {
          expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(2));
          resume.complete(callJson(status: 1));
        } else {
          mark!.complete();
        }
        await tester.pump();
        expect(h.controller.hasCall, isTrue);
        expect(h.controller.pendingSignalCount, 0);
        expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(barrier == 'resume-disconnected' ? 4 : 3));
        expect(h.controller.error, isNull);
        await h.controller.end();
      });
    }
    for (final type in ['offer', 'answer']) {
      testWidgets('queued ICE resumes after obsolete $type ${failed ? 'failure' : 'success'} before Resume ACK', (tester) async {
        final h = Harness(); addTearDown(h.controller.dispose);
        final relay = h.signaling.relayGate = Completer<Object?>();
        h.signaling.relayType = type;
        if (type == 'answer') {
          h.signaling.caller = 2; h.signaling.state();
          await h.controller.accept(); h.signaling.signal('offer'); await tester.pump();
        } else {
          await h.connected(tester);
        }
        h.media.onState!(CallMediaStatus.connected); await tester.pump();
        h.media.onCandidate!({'candidate': 'queued-with-description-ack-held'}); await tester.pump();
        h.signaling.statusStream.add(CallConnectionStatus.reconnecting);
        final resume = h.signaling.resumeGate = Completer<Object?>();
        h.signaling.statusStream.add(CallConnectionStatus.connected); await tester.pump();
        h.signaling.relayGate = null;
        if (failed) { relay.completeError(StateError('Obsolete description relay')); }
        else { relay.complete(); }
        await tester.pump();
        expect(h.controller.hasCall, isTrue);
        expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(1));
        resume.complete(callJson(caller: h.signaling.caller, status: 1)); await tester.pump();
        expect(h.controller.hasCall, isTrue);
        expect(h.controller.pendingSignalCount, 0);
        expect(h.signaling.calls.where((v) => v == 'RelayCallSignal'), hasLength(2));
        expect(h.controller.error, isNull);
        await h.controller.end();
      });
    }
  }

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
