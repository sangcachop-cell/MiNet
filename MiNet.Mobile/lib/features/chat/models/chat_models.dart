import '../../../core/utils/date_formatter.dart';

int _asInt(dynamic value, {int fallback = 0}) =>
    value is num ? value.toInt() : int.tryParse('$value') ?? fallback;
int? _asNullableInt(dynamic value) => value == null ? null : _asInt(value);
bool _asBool(dynamic value) => value == true || value == 'true';

/// Wire values match MiNet.Data.Models.MessageType.
class ChatMessageType {
  static const int text = 0;
  static const int image = 1;
  static const int file = 2;
  static const int system = 3;
  static const int callLog = 4;
}

class ConversationMember {
  final int userId;
  final String name;
  final String? userName;
  final String? profilePictureUrl;
  final bool isDeleted;
  final DateTime? joinedDate;
  final String role;
  final int? lastReadMessageId;
  final DateTime? lastReadAt;
  final bool isOnline;

  const ConversationMember({
    required this.userId,
    required this.name,
    this.userName,
    this.profilePictureUrl,
    this.isDeleted = false,
    this.joinedDate,
    this.role = 'Member',
    this.lastReadMessageId,
    this.lastReadAt,
    this.isOnline = false,
  });

  ConversationMember copyWith({
    int? lastReadMessageId,
    DateTime? lastReadAt,
    bool? isOnline,
  }) => ConversationMember(
    userId: userId,
    name: name,
    userName: userName,
    profilePictureUrl: profilePictureUrl,
    isDeleted: isDeleted,
    joinedDate: joinedDate,
    role: role,
    lastReadMessageId: lastReadMessageId ?? this.lastReadMessageId,
    lastReadAt: lastReadAt ?? this.lastReadAt,
    isOnline: isOnline ?? this.isOnline,
  );

  factory ConversationMember.fromJson(Map<String, dynamic> json) =>
      ConversationMember(
        userId: _asInt(json['userId'] ?? json['id']),
        name: (json['name'] ?? 'User unavailable').toString(),
        userName: json['userName']?.toString(),
        profilePictureUrl: json['profilePictureUrl']?.toString(),
        isDeleted: _asBool(json['isDeleted']),
        joinedDate: DateFormatter.parseServerDate(json['joinedDate']),
        role: (json['role'] ?? 'Member').toString(),
        lastReadMessageId: _asNullableInt(json['lastReadMessageId']),
        lastReadAt: DateFormatter.parseServerDate(json['lastReadAt']),
        isOnline: _asBool(json['isOnline']),
      );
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
  final bool isDeleted;
  final DateTime? dateEdited;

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
    this.isDeleted = false,
    this.dateEdited,
  });

  bool get isText => type == ChatMessageType.text;
  bool get isImage => type == ChatMessageType.image;
  bool get isFile => type == ChatMessageType.file;
  bool get isSystem => type == ChatMessageType.system;
  bool get isCallLog => type == ChatMessageType.callLog;
  String get previewText {
    if (isDeleted) return 'Message deleted';
    if (content.trim().isNotEmpty) return content.trim();
    if (isImage) return 'Image attachment';
    if (isFile) return 'File attachment';
    return '';
  }

  String get attachmentFileName {
    final raw = fileUrl?.trim() ?? '';
    final segment = raw.replaceAll('\\', '/').split('/').last;
    return segment.isEmpty ? 'Attachment' : segment;
  }

  factory ChatMessage.fromJson(Map<String, dynamic> json) => ChatMessage(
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
    isDeleted: _asBool(json['isDeleted']),
    dateEdited: DateFormatter.parseServerDate(json['dateEdited']),
  );
}

class ConversationSummary {
  final int id;
  final String? title;
  final bool isGroup;
  final DateTime? dateCreated;
  final List<ConversationMember> members;
  final ChatMessage? lastMessage;
  final int unreadCount;
  final bool isMuted;
  final int? lastReadMessageId;
  final DateTime? lastReadAt;
  final String myRole;
  final DateTime? updatedAt;

  const ConversationSummary({
    required this.id,
    this.title,
    required this.isGroup,
    this.dateCreated,
    this.members = const [],
    this.lastMessage,
    this.unreadCount = 0,
    this.isMuted = false,
    this.lastReadMessageId,
    this.lastReadAt,
    this.myRole = 'Member',
    this.updatedAt,
  });

  DateTime? get sortTimestamp => lastMessage?.dateSent ?? dateCreated;
  ConversationMember? otherMember(int currentUserId) {
    for (final member in members) {
      if (member.userId != currentUserId) return member;
    }
    return null;
  }

  String displayTitle(int currentUserId) {
    if (isGroup) {
      return title?.trim().isNotEmpty == true
          ? title!.trim()
          : 'Group conversation';
    }
    return otherMember(currentUserId)?.name ?? title ?? 'Direct message';
  }

  ConversationSummary copyWith({
    String? title,
    bool? isGroup,
    DateTime? dateCreated,
    List<ConversationMember>? members,
    ChatMessage? lastMessage,
    int? unreadCount,
    bool? isMuted,
    int? lastReadMessageId,
    DateTime? lastReadAt,
    String? myRole,
    DateTime? updatedAt,
  }) => ConversationSummary(
    id: id,
    title: title ?? this.title,
    isGroup: isGroup ?? this.isGroup,
    dateCreated: dateCreated ?? this.dateCreated,
    members: members ?? this.members,
    lastMessage: lastMessage ?? this.lastMessage,
    unreadCount: unreadCount ?? this.unreadCount,
    isMuted: isMuted ?? this.isMuted,
    lastReadMessageId: lastReadMessageId ?? this.lastReadMessageId,
    lastReadAt: lastReadAt ?? this.lastReadAt,
    myRole: myRole ?? this.myRole,
    updatedAt: updatedAt ?? this.updatedAt,
  );

  factory ConversationSummary.fromJson(Map<String, dynamic> json) =>
      ConversationSummary(
        id: _asInt(json['id']),
        title: json['title']?.toString(),
        isGroup: _asBool(json['isGroup']),
        dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
        members: (json['members'] as List? ?? const [])
            .whereType<Map>()
            .map(
              (e) => ConversationMember.fromJson(Map<String, dynamic>.from(e)),
            )
            .toList(),
        lastMessage: json['lastMessage'] is Map
            ? ChatMessage.fromJson(
                Map<String, dynamic>.from(json['lastMessage'] as Map),
              )
            : null,
        unreadCount: _asInt(json['unreadCount']),
        isMuted: _asBool(json['isMuted']),
        lastReadMessageId: _asNullableInt(json['lastReadMessageId']),
        lastReadAt: DateFormatter.parseServerDate(json['lastReadAt']),
        myRole: (json['myRole'] ?? 'Member').toString(),
        updatedAt: DateFormatter.parseServerDate(json['updatedAt']),
      );
}

class PagedConversations {
  final List<ConversationSummary> items;
  final int totalCount;
  final int totalUnreadCount;
  final bool hasMore;
  const PagedConversations({
    required this.items,
    required this.totalCount,
    required this.totalUnreadCount,
    required this.hasMore,
  });
  factory PagedConversations.fromJson(Map<String, dynamic> json) =>
      PagedConversations(
        items: (json['items'] as List? ?? const [])
            .whereType<Map>()
            .map(
              (e) => ConversationSummary.fromJson(Map<String, dynamic>.from(e)),
            )
            .toList(),
        totalCount: _asInt(json['totalCount']),
        totalUnreadCount: _asInt(json['totalUnreadCount']),
        hasMore: _asBool(json['hasMore']),
      );
}

class PagedMessages {
  final List<ChatMessage> items;
  final int skip;
  final int take;
  final int totalCount;
  final bool hasMore;
  final int? latestMessageId;
  final int? nextAfterId;
  final int? nextBeforeId;

  const PagedMessages({
    required this.items,
    required this.skip,
    required this.take,
    required this.totalCount,
    required this.hasMore,
    this.latestMessageId,
    this.nextAfterId,
    this.nextBeforeId,
  });

  factory PagedMessages.fromJson(Map<String, dynamic> json) {
    final items = (json['items'] as List? ?? const [])
        .whereType<Map>()
        .map((e) => ChatMessage.fromJson(Map<String, dynamic>.from(e)))
        .toList();
    final skip = _asInt(json['skip']);
    final total = _asInt(json['totalCount'], fallback: items.length);
    return PagedMessages(
      items: items,
      skip: skip,
      take: _asInt(json['take'], fallback: items.length),
      totalCount: total,
      hasMore: json.containsKey('hasMore')
          ? _asBool(json['hasMore'])
          : skip + items.length < total,
      latestMessageId: _asNullableInt(json['latestMessageId']),
      nextAfterId: _asNullableInt(json['nextAfterId']),
      nextBeforeId: _asNullableInt(json['nextBeforeId']),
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
  factory UploadResult.fromJson(Map<String, dynamic> json) => UploadResult(
    url: (json['url'] ?? '').toString(),
    fileName: (json['fileName'] ?? '').toString(),
    size: _asInt(json['size']),
    contentType: (json['contentType'] ?? 'application/octet-stream').toString(),
  );
}
