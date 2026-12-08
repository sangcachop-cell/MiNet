import 'dart:async';
import 'dart:collection';
import 'dart:convert';

import 'package:flutter/widgets.dart';

import '../chat/models/chat_models.dart';
import 'models/call_models.dart';
import 'services/call_media.dart';
import 'services/call_signaling.dart';

class _Attempt {
  final CallSignaling signaling;
  final int conversationId;
  final CallKind kind;
  final bool outgoing;
  CallSession? session;
  CallMedia? media;
  Future<void>? preparing;
  final Queue<CallSignal> signals = Queue();
  final Queue<Map<String, dynamic>> candidates = Queue();
  final Queue<Map<String, dynamic>> localCandidates = Queue();
  bool acquired = false;
  bool peerReady = false;
  bool draining = false;
  bool relaying = false;
  bool remoteDescription = false;
  bool descriptionSent = false;
  bool offered = false;
  bool accepting = false;
  bool heartbeatBusy = false;
  bool resuming = false;
  int connectionVersion = 0;
  int mediaVersion = 0;
  bool ended = false;
  Timer? deadline;
  Timer? grace;
  Timer? heartbeat;
  _Attempt(this.signaling, this.conversationId, this.kind, this.outgoing);
}

/// Owns every async operation and media resource within one auth session/call.
class CallController extends ChangeNotifier {
  final CallSignaling Function() createSignaling;
  final CallMedia Function() createMedia;
  final Future<List<Map<String, dynamic>>> Function() loadIceServers;
  final DateTime Function() now;
  static const maxPendingSignals = 128;
  CallController({
    required this.createSignaling,
    required this.createMedia,
    required this.loadIceServers,
    DateTime Function()? now,
  }) : now = now ?? DateTime.now;

  CallSignaling? _signaling;
  StreamSubscription<CallEvent>? _events;
  StreamSubscription<CallConnectionStatus>? _connections;
  _Attempt? _attempt;
  final LinkedHashSet<int> _terminal = LinkedHashSet();
  int _userId = 0;
  int _epoch = -1;
  bool _disposed = false;
  bool _foreground = true;
  String? error;
  CallConnectionStatus connection = CallConnectionStatus.offline;
  CallMediaStatus mediaStatus = CallMediaStatus.idle;
  bool microphoneEnabled = true;
  bool cameraEnabled = true;

  CallSession? get session => _attempt?.session;
  bool get hasCall => _attempt != null;
  bool get isOutgoing => _attempt?.outgoing ?? false;
  bool get isBusy =>
      _attempt?.accepting == true || mediaStatus == CallMediaStatus.preparing;
  bool get ready =>
      !_disposed &&
      _foreground &&
      _userId > 0 &&
      _signaling != null &&
      connection == CallConnectionStatus.connected;
  bool get isMediaConnected => mediaStatus == CallMediaStatus.connected;
  bool get incomingRinging =>
      _attempt?.outgoing == false && session?.status == CallStatus.ringing;
  String get peerName => session?.peerName(_userId) ?? 'Call';
  int get pendingSignalCount =>
      (_attempt?.signals.length ?? 0) +
      (_attempt?.candidates.length ?? 0) +
      (_attempt?.localCandidates.length ?? 0) +
      (_attempt?.draining == true ? 1 : 0) +
      (_attempt?.relaying == true ? 1 : 0);

  bool canCall(ConversationSummary conversation) =>
      ready &&
      !hasCall &&
      !conversation.isGroup &&
      conversation.members.length == 2 &&
      conversation.members.map((m) => m.userId).toSet().length == 2 &&
      conversation.members.any((m) => m.userId == _userId) &&
      conversation.members.every((m) => m.userId > 0 && !m.isDeleted);

  void _notify() {
    if (!_disposed) notifyListeners();
  }

  bool _live(_Attempt a) =>
      !_disposed &&
      !a.ended &&
      identical(_attempt, a) &&
      identical(_signaling, a.signaling);
  void clearError() {
    error = null;
    _notify();
  }

  void setSession(int userId, int epoch) {
    if (_disposed || (_userId == userId && _epoch == epoch)) return;
    final old = _signaling;
    final a = _attempt;
    if (a != null) _finish(a);
    _signaling = null;
    unawaited(_events?.cancel());
    unawaited(_connections?.cancel());
    _userId = userId;
    _epoch = epoch;
    _terminal.clear();
    connection = CallConnectionStatus.offline;
    error = null;
    if (old != null) unawaited(_quiet(old.dispose));
    if (userId > 0) {
      final transport = _signaling = createSignaling();
      _events = transport.events.listen((event) {
        if (!identical(_signaling, transport) || _disposed) return;
        try {
          if (event.name == 'CallSignal') {
            _signal(CallSignal.fromJson(event.payload));
          } else if (event.name == 'IncomingCall' ||
              event.name == 'CallStateChanged') {
            _state(CallSession.fromJson(event.payload));
          }
        } catch (_) {
          /* Ignore malformed events without requesting any media. */
        }
      });
      _connections = transport.connectionChanges.listen((status) {
        if (!identical(_signaling, transport) || _disposed) return;
        final previous = connection;
        connection = status;
        final active = _attempt;
        if (active != null && previous != status) {
          active.connectionVersion++;
          _stopHeartbeat(active);
          if (status == CallConnectionStatus.connected) {
            unawaited(_resume(active));
          } else if (status != CallConnectionStatus.connected) {
            _grace(active);
          }
        }
        _notify();
      });
      unawaited(reconnect());
    }
    _notify();
  }

  Future<void> reconnect() async {
    final transport = _signaling;
    if (_disposed || transport == null) return;
    try {
      await transport.connect();
    } catch (_) {
      if (identical(_signaling, transport) && !_disposed) {
        error = 'Call signaling is unavailable. Retry the connection.';
        _notify();
      }
    }
  }

  void setForeground(bool foreground) {
    _foreground = foreground;
    if (!foreground) unawaited(end());
    _notify();
  }

  void routeDisposed(int conversationId) {
    final a = _attempt;
    if (a?.conversationId == conversationId) {
      // Disposal can run while Navigator is finalizing its widget tree.
      scheduleMicrotask(() {
        if (a != null && _live(a)) unawaited(end());
      });
    }
  }

  Future<void> start(ConversationSummary conversation, CallKind kind) async {
    if (!canCall(conversation)) return;
    final a = _Attempt(_signaling!, conversation.id, kind, true);
    _begin(a);
    a.media = createMedia();
    try {
      await a.media!.acquire(video: kind == CallKind.video);
      if (!_live(a)) {
        await _quiet(a.media!.dispose);
        return;
      }
      a.acquired = true;
      final raw = await a.signaling.invoke('StartCall', [
        conversation.id,
        kind.index,
      ]);
      final value = _parse(raw);
      if (!_live(a)) {
        await _closeLate(a, value);
        return;
      }
      _state(value);
    } catch (_) {
      if (_live(a)) {
        await _fail(
          a,
          'Could not start the call. Check microphone/camera access and try again.',
        );
      }
    }
  }

  void _begin(_Attempt a) {
    _attempt = a;
    mediaStatus = CallMediaStatus.preparing;
    error = null;
    microphoneEnabled = cameraEnabled = true;
    a.deadline = Timer(const Duration(seconds: 45), () {
      if (_live(a)) unawaited(_fail(a, 'The call was not answered.'));
    });
    _notify();
  }

  Future<void> accept() async {
    final a = _attempt;
    if (a == null || !incomingRinging || a.accepting || !ready) return;
    a.accepting = true;
    a.media = createMedia();
    mediaStatus = CallMediaStatus.preparing;
    _notify();
    try {
      await a.media!.acquire(video: a.kind == CallKind.video);
      if (!_live(a)) {
        await _quiet(a.media!.dispose);
        return;
      }
      a.acquired = true;
      final value = _parse(
        await a.signaling.invoke('AcceptCall', [a.session!.id]),
      );
      if (!_live(a)) {
        await _closeLate(a, value);
        return;
      }
      _state(value);
      await _prepare(a);
    } catch (_) {
      if (_live(a)) {
        await _fail(
          a,
          'Could not accept the call. Check microphone/camera access and try again.',
        );
      }
    } finally {
      a.accepting = false;
      if (_live(a)) _notify();
    }
  }

  Future<void> decline() => end();
  Future<void> end() async {
    final a = _attempt;
    if (a == null) return;
    final value = a.session;
    final method = value?.status == CallStatus.ringing
        ? (a.outgoing ? 'CancelCall' : 'DeclineCall')
        : 'EndCall';
    _finish(a);
    if (value != null) {
      await _quiet(() async {
        await a.signaling.invoke(method, [value.id]);
      });
    }
  }

  CallSession _parse(Object? value) {
    if (value is! Map) throw const FormatException('Invalid call response.');
    return CallSession.fromJson(Map<String, dynamic>.from(value));
  }

  void _remember(int id) {
    _terminal.add(id);
    while (_terminal.length > 128) {
      _terminal.remove(_terminal.first);
    }
  }

  void _state(CallSession value) {
    if (!value.contains(_userId) || value.participants.length != 2) return;
    if (value.isTerminal) {
      _remember(value.id);
      final a = _attempt;
      if (a != null &&
          (a.session?.id == value.id ||
              (a.session == null &&
                  a.outgoing &&
                  value.initiatedByUserId == _userId &&
                  a.conversationId == value.conversationId))) {
        _finish(a, message: 'Call ${value.status.name}.');
      }
      return;
    }
    if (_terminal.contains(value.id)) return;
    var a = _attempt;
    if (a == null) {
      if (!_foreground ||
          value.initiatedByUserId == _userId ||
          value.status != CallStatus.ringing ||
          !value.expiresAt.isAfter(now())) {
        return;
      }
      a = _Attempt(_signaling!, value.conversationId, value.kind, false);
      _begin(a);
      mediaStatus = CallMediaStatus.idle;
    }
    if (a.session == null &&
        (a.conversationId != value.conversationId ||
            (a.outgoing && value.initiatedByUserId != _userId))) {
      return;
    }
    if (a.session != null && a.session!.id != value.id) return;
    if (a.session != null && value.status.index < a.session!.status.index) {
      return;
    }
    a.session = value;
    if (value.status == CallStatus.ringing) {
      a.deadline?.cancel();
      final remaining = value.expiresAt.difference(now());
      a.deadline = Timer(remaining.isNegative ? Duration.zero : remaining, () {
        if (_live(a!)) unawaited(_fail(a, 'The call was not answered.'));
      });
    } else if (value.status == CallStatus.accepted ||
        value.status == CallStatus.connected) {
      a.deadline?.cancel();
      if (!a.acquired && !a.accepting) {
        _finish(a, message: 'This call was answered on another device.');
        return;
      }
      if (a.acquired) {
        unawaited(
          _prepare(a).catchError((Object _) async {
            if (_live(a!)) await _fail(a, 'Could not connect call media.');
          }),
        );
      }
    }
    _notify();
  }

  Future<void> _prepare(_Attempt a) {
    return a.preparing ??= _prepareInternal(a);
  }

  Future<void> _prepareInternal(_Attempt a) async {
    if (!_live(a) ||
        !a.acquired ||
        a.session == null ||
        a.session!.status == CallStatus.ringing) {
      return;
    }
    final servers = await loadIceServers();
    if (!_live(a)) return;
    final media = a.media!;
    await media.initializePeer(
      servers,
      onCandidate: (candidate) {
        if (!_live(a)) return;
        if (!_reserve(a)) return;
        a.localCandidates.add(candidate);
        if (a.descriptionSent) unawaited(_flushLocal(a));
      },
      onState: (status) => _mediaState(a, status),
      onStreamsChanged: _notify,
    );
    if (!_live(a)) {
      await _quiet(media.dispose);
      return;
    }
    a.peerReady = true;
    if (!isMediaConnected) mediaStatus = CallMediaStatus.connecting;
    _grace(a);
    if (a.outgoing && !a.offered) {
      a.offered = true;
      final offer = await media.createOffer();
      if (!_live(a)) return;
      if (!await _relay(a, 'offer', offer)) return;
      if (!_live(a)) return;
      a.descriptionSent = true;
      await _flushLocal(a);
    }
    if (_live(a)) {
      unawaited(_drain(a));
      _notify();
    }
  }

  bool _reserve(_Attempt a) {
    if (pendingSignalCount < maxPendingSignals) return true;
    unawaited(_fail(a, 'Too many pending call signals. Please retry.'));
    return false;
  }

  void _signal(CallSignal signal) {
    final a = _attempt;
    if (a == null ||
        !_live(a) ||
        a.session?.id != signal.callId ||
        signal.senderId == _userId ||
        !a.session!.contains(signal.senderId) ||
        a.session!.status == CallStatus.ringing) {
      return;
    }
    if ((signal.signalType == 'offer' && a.outgoing) ||
        (signal.signalType == 'answer' && !a.outgoing)) {
      return;
    }
    if (!_reserve(a)) return;
    a.signals.add(signal);
    if (a.peerReady) unawaited(_drain(a));
  }

  Future<void> _drain(_Attempt a) async {
    if (a.draining || !a.peerReady || !_live(a)) return;
    a.draining = true;
    try {
      while (_live(a) && a.signals.isNotEmpty) {
        final signal = a.signals.removeFirst();
        if (signal.signalType == 'ice') {
          if (a.remoteDescription) {
            await a.media!.addCandidate(signal.payload);
          } else {
            a.candidates.add(signal.payload);
          }
          continue;
        }
        if (signal.payload['type'] != signal.signalType ||
            signal.payload['sdp'] is! String ||
            (signal.payload['sdp'] as String).length > 65536) {
          throw const FormatException('Invalid description.');
        }
        await a.media!.setRemoteDescription(signal.payload);
        if (!_live(a)) return;
        a.remoteDescription = true;
        while (_live(a) && a.candidates.isNotEmpty) {
          await a.media!.addCandidate(a.candidates.removeFirst());
        }
        if (!_live(a)) return;
        if (signal.signalType == 'offer') {
          final answer = await a.media!.createAnswer();
          if (!_live(a)) return;
          if (!await _relay(a, 'answer', answer)) continue;
          if (!_live(a)) return;
          a.descriptionSent = true;
          await _flushLocal(a);
        }
      }
    } catch (_) {
      if (_live(a)) await _fail(a, 'Call media negotiation failed.');
    } finally {
      a.draining = false;
    }
  }

  Future<bool> _relay(
    _Attempt a,
    String type,
    Map<String, dynamic> payload,
  ) async {
    final connectionVersion = a.connectionVersion;
    bool currentConnection() =>
        _live(a) && a.connectionVersion == connectionVersion && ready;
    if (!currentConnection()) return false;
    try {
      await a.signaling.invoke('RelayCallSignal', [
        a.session!.id,
        type,
        jsonEncode(payload),
      ]);
      return currentConnection();
    } catch (_) {
      if (currentConnection()) rethrow;
      return false;
    }
  }

  Future<void> _flushLocal(_Attempt a) async {
    if (a.relaying || !_live(a) || !a.descriptionSent) return;
    a.relaying = true;
    try {
      while (_live(a) && ready && !a.resuming && a.localCandidates.isNotEmpty) {
        await _relay(a, 'ice', a.localCandidates.removeFirst());
      }
    } catch (_) {
      if (_live(a)) await _fail(a, 'Could not send call media signals.');
    } finally {
      a.relaying = false;
    }
  }

  void _stopHeartbeat(_Attempt a) {
    a.heartbeat?.cancel();
    a.heartbeat = null;
    a.heartbeatBusy = false;
  }

  void _mediaState(_Attempt a, CallMediaStatus status) {
    if (!_live(a) || mediaStatus == status) return;
    mediaStatus = status;
    a.mediaVersion++;
    _stopHeartbeat(a);
    if (status == CallMediaStatus.connected) {
      if (ready && !a.resuming) {
        a.grace?.cancel();
        a.grace = null;
      }
      unawaited(_markConnected(a));
    } else if (status == CallMediaStatus.failed) {
      unawaited(_fail(a, 'The media connection failed.'));
    } else if (status == CallMediaStatus.disconnected) {
      _grace(a);
    }
    _notify();
  }

  void _grace(_Attempt a) {
    a.grace ??= Timer(const Duration(seconds: 12), () {
      a.grace = null;
      if (_live(a)) unawaited(_fail(a, 'The call connection was lost.'));
    });
  }

  Future<void> _markConnected(_Attempt a) async {
    final connectionVersion = a.connectionVersion;
    final mediaVersion = a.mediaVersion;
    bool currentConnection() =>
        _live(a) &&
        a.connectionVersion == connectionVersion &&
        a.mediaVersion == mediaVersion &&
        !a.resuming &&
        isMediaConnected &&
        ready;
    try {
      if (!currentConnection()) return;
      await a.signaling.invoke('MarkCallConnected', [a.session!.id]);
      if (!currentConnection()) return;
      _stopHeartbeat(a);
      a.heartbeat = Timer.periodic(const Duration(seconds: 5), (timer) async {
        bool currentHeartbeat() =>
            _live(a) &&
            identical(a.heartbeat, timer) &&
            isMediaConnected &&
            !a.resuming &&
            ready;
        if (!currentHeartbeat() || a.heartbeatBusy) return;
        a.heartbeatBusy = true;
        try {
          await a.signaling.invoke('HeartbeatCall', [a.session!.id]);
          if (currentHeartbeat()) {
            a.grace?.cancel();
            a.grace = null;
          }
        } catch (_) {
          if (currentHeartbeat()) _grace(a);
        } finally {
          if (currentHeartbeat()) a.heartbeatBusy = false;
        }
      });
    } catch (_) {
      if (currentConnection()) {
        await _fail(a, 'Could not confirm the media connection.');
      }
    }
  }

  Future<void> _resume(_Attempt a) async {
    if (!_live(a) || a.session == null || !a.acquired || !ready) return;
    final connectionVersion = a.connectionVersion;
    a.resuming = true;
    bool currentConnection() =>
        _live(a) && a.connectionVersion == connectionVersion && ready;
    try {
      final value = _parse(
        await a.signaling.invoke('ResumeCall', [a.session!.id]),
      );
      if (!currentConnection()) return;
      a.resuming = false;
      _state(value);
      if (!_live(a)) return;
      if (isMediaConnected) {
        a.grace?.cancel();
        a.grace = null;
        await _markConnected(a);
        if (!currentConnection() || !isMediaConnected) return;
        a.descriptionSent = true;
        await _flushLocal(a);
      } else if (a.outgoing && a.peerReady) {
        final offer = await a.media!.createOffer(iceRestart: true);
        if (!currentConnection() || !await _relay(a, 'offer', offer)) return;
        a.descriptionSent = true;
        await _flushLocal(a);
      }
    } catch (_) {
      if (currentConnection()) await _fail(a, 'Could not resume the call.');
    }
  }

  void toggleMicrophone() {
    final a = _attempt;
    if (a?.acquired != true) return;
    microphoneEnabled = !microphoneEnabled;
    a!.media!.setMicrophoneEnabled(microphoneEnabled);
    _notify();
  }

  void toggleCamera() {
    final a = _attempt;
    if (a?.acquired != true || a?.kind != CallKind.video) return;
    cameraEnabled = !cameraEnabled;
    a!.media!.setCameraEnabled(cameraEnabled);
    _notify();
  }

  Widget buildView({required bool local}) =>
      _attempt?.media?.buildView(local: local) ?? const SizedBox.shrink();

  Future<void> _closeLate(_Attempt a, CallSession value) async {
    if (value.isTerminal || !identical(_signaling, a.signaling)) return;
    await _quiet(() async {
      await a.signaling.invoke(
        value.status == CallStatus.ringing
            ? (a.outgoing ? 'CancelCall' : 'DeclineCall')
            : 'EndCall',
        [value.id],
      );
    });
  }

  Future<void> _fail(_Attempt a, String message) async {
    if (!_live(a)) return;
    final value = a.session;
    _finish(a, message: message);
    if (value != null) await _closeLate(a, value);
  }

  void _finish(_Attempt a, {String? message}) {
    a.ended = true;
    a.deadline?.cancel();
    a.grace?.cancel();
    _stopHeartbeat(a);
    a.signals.clear();
    a.candidates.clear();
    a.localCandidates.clear();
    if (a.session != null) _remember(a.session!.id);
    if (a.media != null) unawaited(_quiet(a.media!.dispose));
    if (identical(_attempt, a)) {
      _attempt = null;
      mediaStatus = CallMediaStatus.idle;
      error = message;
      _notify();
    }
  }

  static Future<void> _quiet(Future<void> Function() action) async {
    try {
      await action();
    } catch (_) {
      /* Cleanup must release all remaining resources. */
    }
  }

  @override
  void dispose() {
    if (_disposed) return;
    _disposed = true;
    final a = _attempt;
    if (a != null) _finish(a);
    unawaited(_events?.cancel());
    unawaited(_connections?.cancel());
    if (_signaling != null) unawaited(_quiet(_signaling!.dispose));
    _signaling = null;
    super.dispose();
  }
}
