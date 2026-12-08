import 'dart:convert';

import '../../../core/utils/date_formatter.dart';

enum CallKind { audio, video }

enum CallStatus {
  ringing,
  accepted,
  connected,
  declined,
  cancelled,
  missed,
  ended,
  failed,
}

enum CallMediaStatus {
  idle,
  preparing,
  connecting,
  connected,
  disconnected,
  failed,
}

enum CallConnectionStatus { offline, connecting, connected, reconnecting }

int callInt(dynamic value) =>
    value is num ? value.toInt() : int.tryParse('$value') ?? 0;

class CallParticipant {
  final int userId;
  final String name;
  const CallParticipant({required this.userId, required this.name});
  factory CallParticipant.fromJson(Map<String, dynamic> json) =>
      CallParticipant(
        userId: callInt(json['userId']),
        name: '${json['name'] ?? 'User unavailable'}',
      );
}

class CallSession {
  final int id;
  final int conversationId;
  final int initiatedByUserId;
  final CallKind kind;
  final CallStatus status;
  final DateTime expiresAt;
  final List<CallParticipant> participants;
  const CallSession({
    required this.id,
    required this.conversationId,
    required this.initiatedByUserId,
    required this.kind,
    required this.status,
    required this.expiresAt,
    required this.participants,
  });

  bool get isTerminal => status.index >= CallStatus.declined.index;
  bool contains(int userId) => participants.any((p) => p.userId == userId);
  String peerName(int userId) =>
      participants
          .where((p) => p.userId != userId)
          .map((p) => p.name)
          .firstOrNull ??
      'Call';

  factory CallSession.fromJson(Map<String, dynamic> json) {
    final kind = callInt(json['kind']);
    final status = callInt(json['status']);
    final expiry = DateFormatter.parseServerDate(json['expiresAt']);
    if (kind < 0 ||
        kind >= CallKind.values.length ||
        status < 0 ||
        status >= CallStatus.values.length ||
        expiry == null ||
        callInt(json['id']) <= 0) {
      throw const FormatException('Invalid call session.');
    }
    return CallSession(
      id: callInt(json['id']),
      conversationId: callInt(json['conversationId']),
      initiatedByUserId: callInt(json['initiatedByUserId']),
      kind: CallKind.values[kind],
      status: CallStatus.values[status],
      expiresAt: expiry,
      participants: (json['participants'] as List? ?? const [])
          .whereType<Map>()
          .map((p) => CallParticipant.fromJson(Map<String, dynamic>.from(p)))
          .toList(),
    );
  }
}

class CallSignal {
  final int callId;
  final int senderId;
  final String signalType;
  final Map<String, dynamic> payload;
  const CallSignal({
    required this.callId,
    required this.senderId,
    required this.signalType,
    required this.payload,
  });
  factory CallSignal.fromJson(Map<String, dynamic> json) {
    final raw = json['payload'];
    if (raw is String && raw.length > 65536) {
      throw const FormatException('Signal too large.');
    }
    final decoded = raw is String ? jsonDecode(raw) : raw;
    final type = json['signalType'];
    if (decoded is! Map || !['offer', 'answer', 'ice'].contains(type)) {
      throw const FormatException('Invalid call signal.');
    }
    return CallSignal(
      callId: callInt(json['callId']),
      senderId: callInt(json['senderId']),
      signalType: type as String,
      payload: Map<String, dynamic>.from(decoded),
    );
  }
}

class CallEvent {
  final String name;
  final Map<String, dynamic> payload;
  const CallEvent(this.name, this.payload);
}
