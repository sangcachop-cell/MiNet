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

Map<String, dynamic> _asMap(dynamic value) {
  if (value is Map<String, dynamic>) return value;
  if (value is Map) return Map<String, dynamic>.from(value);
  return const <String, dynamic>{};
}

class UserBrief {
  final int id;
  final String name;
  final String? userName;
  final String? profilePictureUrl;

  const UserBrief({
    required this.id,
    required this.name,
    this.userName,
    this.profilePictureUrl,
  });

  factory UserBrief.fromJson(Map<String, dynamic> json) {
    return UserBrief(
      id: _asInt(json['id']),
      name: (json['name'] ?? '').toString(),
      userName: json['userName']?.toString(),
      profilePictureUrl: json['profilePictureUrl']?.toString(),
    );
  }
}

class FriendItem {
  final int friendshipId;
  final DateTime? since;
  final UserBrief user;

  const FriendItem({
    required this.friendshipId,
    this.since,
    required this.user,
  });

  factory FriendItem.fromJson(Map<String, dynamic> json) {
    return FriendItem(
      friendshipId: _asInt(json['friendshipId']),
      since: DateFormatter.parseServerDate(json['since']),
      user: UserBrief.fromJson(_asMap(json['user'])),
    );
  }
}

class FriendRequestItem {
  final int id;
  final String status;
  final DateTime? dateCreated;
  final DateTime? dateUpdated;
  final UserBrief sender;
  final UserBrief receiver;

  const FriendRequestItem({
    required this.id,
    required this.status,
    this.dateCreated,
    this.dateUpdated,
    required this.sender,
    required this.receiver,
  });

  factory FriendRequestItem.fromJson(Map<String, dynamic> json) {
    return FriendRequestItem(
      id: _asInt(json['id']),
      status: (json['status'] ?? '').toString(),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      dateUpdated: DateFormatter.parseServerDate(json['dateUpdated']),
      sender: UserBrief.fromJson(_asMap(json['sender'])),
      receiver: UserBrief.fromJson(_asMap(json['receiver'])),
    );
  }
}

class FriendsRequestsOverview {
  final List<FriendRequestItem> received;
  final List<FriendRequestItem> sent;

  const FriendsRequestsOverview({
    this.received = const [],
    this.sent = const [],
  });

  int get totalPending => received.length + sent.length;

  factory FriendsRequestsOverview.fromJson(Map<String, dynamic> json) {
    final rawReceived = json['received'];
    final rawSent = json['sent'];

    return FriendsRequestsOverview(
      received: rawReceived is List
          ? rawReceived
                .whereType<Map>()
                .map(
                  (e) =>
                      FriendRequestItem.fromJson(Map<String, dynamic>.from(e)),
                )
                .toList()
          : const <FriendRequestItem>[],
      sent: rawSent is List
          ? rawSent
                .whereType<Map>()
                .map(
                  (e) =>
                      FriendRequestItem.fromJson(Map<String, dynamic>.from(e)),
                )
                .toList()
          : const <FriendRequestItem>[],
    );
  }
}

class SuggestedFriend {
  final UserBrief user;
  final int friendsCount;
  final int sharedLanguages;

  const SuggestedFriend({
    required this.user,
    required this.friendsCount,
    required this.sharedLanguages,
  });

  factory SuggestedFriend.fromJson(Map<String, dynamic> json) {
    return SuggestedFriend(
      user: UserBrief.fromJson(_asMap(json['user'])),
      friendsCount: _asInt(json['friendsCount']),
      sharedLanguages: _asInt(json['sharedLanguages']),
    );
  }
}

class NotificationItem {
  final int id;
  final String message;
  final bool isRead;
  final String type;
  final int? postId;
  final DateTime? dateCreated;
  final DateTime? dateUpdated;

  const NotificationItem({
    required this.id,
    required this.message,
    required this.isRead,
    required this.type,
    this.postId,
    this.dateCreated,
    this.dateUpdated,
  });

  NotificationItem copyWith({bool? isRead}) {
    return NotificationItem(
      id: id,
      message: message,
      isRead: isRead ?? this.isRead,
      type: type,
      postId: postId,
      dateCreated: dateCreated,
      dateUpdated: dateUpdated,
    );
  }

  factory NotificationItem.fromJson(Map<String, dynamic> json) {
    return NotificationItem(
      id: _asInt(json['id']),
      message: (json['message'] ?? '').toString(),
      isRead: _asBool(json['isRead']),
      type: (json['type'] ?? '').toString(),
      postId: _asNullableInt(json['postId']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      dateUpdated: DateFormatter.parseServerDate(json['dateUpdated']),
    );
  }
}

class NotificationsResponse {
  final int unreadCount;
  final List<NotificationItem> items;
  final int totalCount, skip, take;
  final bool hasMore;

  const NotificationsResponse({
    required this.unreadCount,
    this.items = const [],
    this.totalCount = 0,
    this.skip = 0,
    this.take = 20,
    this.hasMore = false,
  });

  factory NotificationsResponse.fromJson(Map<String, dynamic> json) {
    final rawItems = json['items'];
    return NotificationsResponse(
      unreadCount: _asInt(json['unreadCount']),
      totalCount: _asInt(json['totalCount']),
      skip: _asInt(json['skip']),
      take: _asInt(json['take'], fallback: 20),
      hasMore: _asBool(json['hasMore']),
      items: rawItems is List
          ? rawItems
                .whereType<Map>()
                .map(
                  (e) =>
                      NotificationItem.fromJson(Map<String, dynamic>.from(e)),
                )
                .toList()
          : const <NotificationItem>[],
    );
  }
}

class MarkNotificationReadResult {
  final int notificationId;
  final int unreadCount;

  const MarkNotificationReadResult({
    required this.notificationId,
    required this.unreadCount,
  });

  factory MarkNotificationReadResult.fromJson(Map<String, dynamic> json) {
    return MarkNotificationReadResult(
      notificationId: _asInt(json['notificationId']),
      unreadCount: _asInt(json['unreadCount']),
    );
  }
}

class DeviceTokenItem {
  final int id;
  final String platform;
  final String? deviceName;
  final String tokenSuffix;
  final DateTime? dateCreated;
  final DateTime? lastUsedAt;

  const DeviceTokenItem({
    required this.id,
    required this.platform,
    this.deviceName,
    required this.tokenSuffix,
    this.dateCreated,
    this.lastUsedAt,
  });

  factory DeviceTokenItem.fromJson(Map<String, dynamic> json) {
    return DeviceTokenItem(
      id: _asInt(json['id']),
      platform: (json['platform'] ?? '').toString(),
      deviceName: json['deviceName']?.toString(),
      tokenSuffix: (json['tokenSuffix'] ?? '').toString(),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      lastUsedAt: DateFormatter.parseServerDate(json['lastUsedAt']),
    );
  }
}

/// Lightweight post summary parsed from GET /api/users/{id}/posts so the social
/// module remains cleanly decoupled from features/feed/.
class UserPostSummary {
  final int id;
  final String content;
  final String? imageUrl;
  final String? language;
  final String? languageLabel;
  final bool isPrivate;
  final bool isEdited;
  final DateTime? dateCreated;
  final int likesCount;
  final int commentsCount;
  final String? repoFullName;

  const UserPostSummary({
    required this.id,
    required this.content,
    this.imageUrl,
    this.language,
    this.languageLabel,
    this.isPrivate = false,
    this.isEdited = false,
    this.dateCreated,
    this.likesCount = 0,
    this.commentsCount = 0,
    this.repoFullName,
  });

  factory UserPostSummary.fromJson(Map<String, dynamic> json) {
    final repoShare = json['repoShare'];
    String? repoFullName;
    if (repoShare is Map) {
      final raw = repoShare['repoFullName']?.toString();
      if (raw != null && raw.trim().isNotEmpty) {
        repoFullName = raw.trim();
      }
    } else if (json['repoFullName'] != null) {
      final raw = json['repoFullName'].toString().trim();
      if (raw.isNotEmpty) repoFullName = raw;
    }

    return UserPostSummary(
      id: _asInt(json['id']),
      content: (json['content'] ?? '').toString(),
      imageUrl: json['imageUrl']?.toString(),
      language: json['language']?.toString(),
      languageLabel: json['languageLabel']?.toString(),
      isPrivate: _asBool(json['isPrivate']),
      isEdited: _asBool(json['isEdited']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      likesCount: _asInt(json['likesCount']),
      commentsCount: _asInt(json['commentsCount']),
      repoFullName: repoFullName,
    );
  }
}
