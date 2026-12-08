import 'dart:async';

import 'package:flutter/widgets.dart';
import 'package:flutter_webrtc/flutter_webrtc.dart';

import '../models/call_models.dart';

/// A fresh media adapter is owned by one call attempt, including pending permission.
abstract class CallMedia {
  Future<void> acquire({required bool video});
  Future<void> initializePeer(
    List<Map<String, dynamic>> iceServers, {
    required void Function(Map<String, dynamic>) onCandidate,
    required void Function(CallMediaStatus) onState,
    required VoidCallback onStreamsChanged,
  });
  Future<Map<String, dynamic>> createOffer({bool iceRestart = false});
  Future<Map<String, dynamic>> createAnswer();
  Future<void> setRemoteDescription(Map<String, dynamic> description);
  Future<void> addCandidate(Map<String, dynamic> candidate);
  void setMicrophoneEnabled(bool enabled);
  void setCameraEnabled(bool enabled);
  Widget buildView({required bool local});
  Future<void> dispose();
}

class WebRtcCallMedia implements CallMedia {
  final RTCVideoRenderer _localRenderer = RTCVideoRenderer();
  final RTCVideoRenderer _remoteRenderer = RTCVideoRenderer();
  MediaStream? _local;
  final Map<String, MediaStream> _remote = {};
  RTCPeerConnection? _peer;
  bool _disposed = false;
  bool _localInitialized = false;
  bool _remoteInitialized = false;
  Future<void>? _disposal;

  void _check() {
    if (_disposed) throw StateError('Call media was disposed.');
  }

  @override
  Future<void> acquire({required bool video}) async {
    _check();
    try {
      // This method is called only from an explicit Start or Accept action.
      final stream = await navigator.mediaDevices.getUserMedia({
        'audio': true,
        'video': video
            ? <String, dynamic>{
                'facingMode': 'user',
                'width': 640,
                'height': 480,
                'frameRate': 24,
              }
            : false,
      });
      if (_disposed) {
        await _stopStream(stream);
        _check();
      }
      _local = stream;
      await _localRenderer.initialize();
      if (_disposed) {
        await _localRenderer.dispose();
        _check();
      }
      _localInitialized = true;
      _localRenderer.muted = true;
      _localRenderer.srcObject = stream;
      await _remoteRenderer.initialize();
      if (_disposed) {
        await _remoteRenderer.dispose();
        _check();
      }
      _remoteInitialized = true;
    } catch (_) {
      await dispose();
      rethrow;
    }
  }

  @override
  Future<void> initializePeer(
    List<Map<String, dynamic>> iceServers, {
    required void Function(Map<String, dynamic>) onCandidate,
    required void Function(CallMediaStatus) onState,
    required VoidCallback onStreamsChanged,
  }) async {
    _check();
    final local = _local;
    if (local == null) {
      throw StateError('Media permission has not been granted.');
    }
    final peer = await createPeerConnection({
      'iceServers': iceServers,
      'sdpSemantics': 'unified-plan',
    });
    if (_disposed) {
      await peer.close();
      await peer.dispose();
      _check();
    }
    _peer = peer;
    peer.onIceCandidate = (candidate) {
      if (!_disposed && candidate.candidate?.isNotEmpty == true) {
        onCandidate(Map<String, dynamic>.from(candidate.toMap()));
      }
    };
    peer.onConnectionState = (state) {
      if (_disposed) return;
      onState(switch (state) {
        RTCPeerConnectionState.RTCPeerConnectionStateConnected =>
          CallMediaStatus.connected,
        RTCPeerConnectionState.RTCPeerConnectionStateDisconnected =>
          CallMediaStatus.disconnected,
        RTCPeerConnectionState.RTCPeerConnectionStateFailed =>
          CallMediaStatus.failed,
        RTCPeerConnectionState.RTCPeerConnectionStateClosed =>
          CallMediaStatus.failed,
        _ => CallMediaStatus.connecting,
      });
    };
    peer.onTrack = (event) {
      for (final stream in event.streams) {
        if (_disposed) {
          unawaited(_stopStream(stream));
          continue;
        }
        _remote[stream.id] = stream;
        _remoteRenderer.srcObject = stream;
      }
      if (!_disposed) onStreamsChanged();
    };
    for (final track in local.getTracks()) {
      _check();
      await peer.addTrack(track, local);
    }
    _check();
  }

  RTCPeerConnection get _activePeer {
    _check();
    return _peer ?? (throw StateError('The media peer is not ready.'));
  }

  @override
  Future<Map<String, dynamic>> createOffer({bool iceRestart = false}) async {
    final peer = _activePeer;
    final offer = await peer.createOffer({'iceRestart': iceRestart});
    _check();
    await peer.setLocalDescription(offer);
    _check();
    return {'type': offer.type, 'sdp': offer.sdp};
  }

  @override
  Future<Map<String, dynamic>> createAnswer() async {
    final peer = _activePeer;
    final answer = await peer.createAnswer();
    _check();
    await peer.setLocalDescription(answer);
    _check();
    return {'type': answer.type, 'sdp': answer.sdp};
  }

  @override
  Future<void> setRemoteDescription(Map<String, dynamic> description) async {
    await _activePeer.setRemoteDescription(
      RTCSessionDescription(
        description['sdp'] as String,
        description['type'] as String,
      ),
    );
    _check();
  }

  @override
  Future<void> addCandidate(Map<String, dynamic> candidate) async {
    await _activePeer.addCandidate(
      RTCIceCandidate(
        candidate['candidate'] as String?,
        candidate['sdpMid'] as String?,
        (candidate['sdpMLineIndex'] as num?)?.toInt(),
      ),
    );
    _check();
  }

  @override
  void setMicrophoneEnabled(bool enabled) {
    if (!_disposed) {
      for (final track in _local?.getAudioTracks() ?? <MediaStreamTrack>[]) {
        track.enabled = enabled;
      }
    }
  }

  @override
  void setCameraEnabled(bool enabled) {
    if (!_disposed) {
      for (final track in _local?.getVideoTracks() ?? <MediaStreamTrack>[]) {
        track.enabled = enabled;
      }
    }
  }

  @override
  Widget buildView({required bool local}) {
    if (_disposed || !(local ? _localInitialized : _remoteInitialized)) {
      return const SizedBox.shrink();
    }
    return RTCVideoView(
      local ? _localRenderer : _remoteRenderer,
      mirror: local,
      objectFit: RTCVideoViewObjectFit.RTCVideoViewObjectFitContain,
    );
  }

  static Future<void> _safely(Future<void> Function() action) async {
    try {
      await action();
    } catch (_) {
      /* Continue releasing other media resources. */
    }
  }

  static Future<void> _stopStream(MediaStream stream) async {
    for (final track in stream.getTracks()) {
      await _safely(track.stop);
    }
    await _safely(stream.dispose);
  }

  @override
  Future<void> dispose() {
    final pending = _disposal;
    if (pending != null) return pending;
    _disposed = true;
    // In-flight permission/peer creation cleans up its own eventual result.
    final local = _local;
    final streams = _remote.values.toList();
    final peer = _peer;
    _local = null;
    _remote.clear();
    _peer = null;
    _disposal = () async {
      if (_localInitialized) _localRenderer.srcObject = null;
      if (_remoteInitialized) _remoteRenderer.srcObject = null;
      if (local != null) await _stopStream(local);
      for (final stream in streams) {
        await _stopStream(stream);
      }
      if (peer != null) {
        peer.onTrack = null;
        peer.onIceCandidate = null;
        peer.onConnectionState = null;
        await _safely(peer.close);
        await _safely(peer.dispose);
      }
      if (_localInitialized) await _safely(_localRenderer.dispose);
      if (_remoteInitialized) await _safely(_remoteRenderer.dispose);
      _localInitialized = false;
      _remoteInitialized = false;
    }();
    return _disposal!;
  }
}
