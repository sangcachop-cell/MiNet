import '../../../core/utils/date_formatter.dart';

int _asInt(dynamic value, {int fallback = 0}) {
  if (value is int) return value;
  if (value is num) return value.toInt();
  if (value is String) return int.tryParse(value) ?? fallback;
  return fallback;
}

int? _asNullableInt(dynamic value) {
  if (value == null) return null;
  if (value is int) return value;
  if (value is num) return value.toInt();
  if (value is String) return int.tryParse(value);
  return null;
}

bool _asBool(dynamic value, {bool fallback = false}) {
  if (value is bool) return value;
  if (value is String) {
    final lower = value.toLowerCase();
    if (lower == 'true') return true;
    if (lower == 'false') return false;
  }
  return fallback;
}

/// Message type constants matching MiNet.Data.Models.MessageType enum.
class ChatMessageType {
  static const int text = 0;
  static const int image = 1;
  static const int file = 2;
}

class ConversationMember {
  final int userId;
  final String name;
  final String? userName;
  final String? profilePictureUrl;
  final bool isDeleted;
  final DateTime? joinedDate;

  const ConversationMember({
    required this.userId,
    required this.name,
    this.userName,
    this.profilePictureUrl,
    this.isDeleted = false,
    this.joinedDate,
  });

  factory ConversationMember.fromJson(Map<String, dynamic> json) {
    return ConversationMember(
      userId: _asInt(json['userId']),
      name: (json['name'] ?? '').toString(),
      userName: json['userName']?.toString(),
      profilePictureUrl: json['profilePictureUrl']?.toString(),
      isDeleted: _asBool(json['isDeleted']),
      joinedDate: DateFormatter.parseServerDate(json['joinedDate']),
    );
  }
}

class ChatMessage {
  final int id;
  final int conversationId;
  final int? senderId;
  final String senderName;
  final String? senderProfilePicture;
  final String content;
  final int type;
  final String? fileUrl;
  final DateTime? dateSent;
  final bool isDeletedUser;

  const ChatMessage({
    required this.id,
    required this.conversationId,
    this.senderId,
    required this.senderName,
    this.senderProfilePicture,
    required this.content,
    required this.type,
    this.fileUrl,
    this.dateSent,
    this.isDeletedUser = false,
  });

  bool get isText => type == ChatMessageType.text;
  bool get isImage => type == ChatMessageType.image;
  bool get isFile => type == ChatMessageType.file;

  String get previewText {
    final trimmed = content.trim();
    if (trimmed.isNotEmpty) return trimmed;
    if (isImage) return 'Image attachment';
    if (isFile) return 'File attachment';
    return '';
  }

  String get attachmentFileName {
    final raw = fileUrl?.trim();
    if (raw == null || raw.isEmpty) return 'Attachment';
    final normalized = raw.replaceAll('\\', '/');
    final idx = normalized.lastIndexOf('/');
    final segment = idx >= 0 ? normalized.substring(idx + 1) : normalized;
    return segment.isEmpty ? 'Attachment' : segment;
  }

  factory ChatMessage.fromJson(Map<String, dynamic> json) {
    return ChatMessage(
      id: _asInt(json['id']),
      conversationId: _asInt(json['conversationId']),
      senderId: _asNullableInt(json['senderId']),
      senderName: (json['senderName'] ?? 'User unavailable').toString(),
      senderProfilePicture: json['senderProfilePicture']?.toString(),
      content: (json['content'] ?? '').toString(),
      type: _asInt(json['type']),
      fileUrl: json['fileUrl']?.toString(),
      dateSent: DateFormatter.parseServerDate(json['dateSent']),
      isDeletedUser: _asBool(json['isDeletedUser']),
    );
  }
}

class ConversationSummary {
  final int id;
  final String? title;
  final bool isGroup;
  final DateTime? dateCreated;
  final List<ConversationMember> members;
  final ChatMessage? lastMessage;

  const ConversationSummary({
    required this.id,
    this.title,
    required this.isGroup,
    this.dateCreated,
    this.members = const [],
    this.lastMessage,
  });

  DateTime? get sortTimestamp => lastMessage?.dateSent ?? dateCreated;

  ConversationMember? otherMember(int currentUserId) {
    for (final member in members) {
      if (member.userId != currentUserId) {
        return member;
      }
    }
    return members.isNotEmpty ? members.first : null;
  }

  String displayTitle(int currentUserId) {
    final trimmedTitle = title?.trim() ?? '';
    if (isGroup) {
      if (trimmedTitle.isNotEmpty) return trimmedTitle;
      final others = members
          .where((m) => m.userId != currentUserId)
          .map((m) => m.name.trim())
          .where((n) => n.isNotEmpty)
          .toList();
      if (others.isNotEmpty) return others.join(', ');
      return 'Group conversation';
    }

    final other = otherMember(currentUserId);
    if (other != null && other.name.trim().isNotEmpty) {
      return other.name.trim();
    }
    if (trimmedTitle.isNotEmpty) return trimmedTitle;
    return 'Direct message';
  }

  ConversationSummary copyWith({
    String? title,
    bool? isGroup,
    DateTime? dateCreated,
    List<ConversationMember>? members,
    ChatMessage? lastMessage,
  }) {
    return ConversationSummary(
      id: id,
      title: title ?? this.title,
      isGroup: isGroup ?? this.isGroup,
      dateCreated: dateCreated ?? this.dateCreated,
      members: members ?? this.members,
      lastMessage: lastMessage ?? this.lastMessage,
    );
  }

  factory ConversationSummary.fromJson(Map<String, dynamic> json) {
    final rawMembers = json['members'];
    final members = rawMembers is List
        ? rawMembers
            .whereType<Map>()
            .map((e) => ConversationMember.fromJson(Map<String, dynamic>.from(e)))
            .toList()
        : <ConversationMember>[];

    final rawLast = json['lastMessage'];
    final lastMessage = rawLast is Map
        ? ChatMessage.fromJson(Map<String, dynamic>.from(rawLast))
        : null;

    return ConversationSummary(
      id: _asInt(json['id']),
      title: json['title']?.toString(),
      isGroup: _asBool(json['isGroup']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      members: members,
      lastMessage: lastMessage,
    );
  }
}

class PagedMessages {
  final List<ChatMessage> items;
  final int skip;
  final int take;
  final int totalCount;
  final bool hasMore;

  const PagedMessages({
    required this.items,
    required this.skip,
    required this.take,
    required this.totalCount,
    required this.hasMore,
  });

  factory PagedMessages.fromJson(Map<String, dynamic> json) {
    final rawItems = json['items'];
    final items = rawItems is List
        ? rawItems
            .whereType<Map>()
            .map((e) => ChatMessage.fromJson(Map<String, dynamic>.from(e)))
            .toList()
        : <ChatMessage>[];

    final skip = _asInt(json['skip']);
    final take = _asInt(json['take'], fallback: items.length);
    final totalCount = _asInt(json['totalCount'], fallback: items.length);
    final hasMore = json.containsKey('hasMore')
        ? _asBool(json['hasMore'])
        : (skip + items.length < totalCount);

    return PagedMessages(
      items: items,
      skip: skip,
      take: take,
      totalCount: totalCount,
      hasMore: hasMore,
    );
  }
}

class UploadResult {
  final String url;
  final String fileName;
  final int size;
  final String contentType;

  const UploadResult({
    required this.url,
    required this.fileName,
    required this.size,
    required this.contentType,
  });

  factory UploadResult.fromJson(Map<String, dynamic> json) {
    return UploadResult(
      url: (json['url'] ?? '').toString(),
      fileName: (json['fileName'] ?? '').toString(),
      size: _asInt(json['size']),
      contentType: (json['contentType'] ?? 'application/octet-stream').toString(),
    );
  }
}
