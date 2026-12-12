import '../../auth/models/auth_models.dart';
import '../../feed/models/post_models.dart';

/// A public profile deliberately has no email, roles, or Identity fields.
class PublicUserProfile {
  final UserProfile profile;
  final int postsCount;
  final int friendsCount;
  final String relationshipStatus;
  final int? friendshipId;
  final int? pendingRequestId;

  const PublicUserProfile({
    required this.profile,
    this.postsCount = 0,
    this.friendsCount = 0,
    this.relationshipStatus = 'none',
    this.friendshipId,
    this.pendingRequestId,
  });

  factory PublicUserProfile.fromJson(Map<String, dynamic> json) {
    final safe = Map<String, dynamic>.from(json)
      ..remove('email')
      ..remove('roles');
    return PublicUserProfile(
      profile: UserProfile.fromJson(safe),
      postsCount: (json['postsCount'] as num?)?.toInt() ?? 0,
      friendsCount: (json['friendsCount'] as num?)?.toInt() ?? 0,
      relationshipStatus: json['relationshipStatus']?.toString() ?? 'none',
      friendshipId: (json['friendshipId'] as num?)?.toInt(),
      pendingRequestId: (json['pendingRequestId'] as num?)?.toInt(),
    );
  }
}

class SearchUserPage {
  final List<UserProfile> items;
  final int totalCount;
  final int skip;
  final int take;
  final bool hasMore;
  const SearchUserPage({
    this.items = const [],
    this.totalCount = 0,
    this.skip = 0,
    this.take = 20,
    this.hasMore = false,
  });
  factory SearchUserPage.fromJson(Map<String, dynamic> json) => SearchUserPage(
    items: (json['items'] as List? ?? []).whereType<Map>().map((item) {
      final safe = Map<String, dynamic>.from(item)
        ..remove('email')
        ..remove('roles');
      return UserProfile.fromJson(safe);
    }).toList(),
    totalCount: (json['totalCount'] as num?)?.toInt() ?? 0,
    skip: (json['skip'] as num?)?.toInt() ?? 0,
    take: (json['take'] as num?)?.toInt() ?? 20,
    hasMore: json['hasMore'] == true,
  );
}

class SearchResponse {
  final String query;
  final String? hashtag;
  final PagedPosts posts;
  final SearchUserPage users;
  const SearchResponse({
    required this.query,
    this.hashtag,
    required this.posts,
    required this.users,
  });
  factory SearchResponse.fromJson(Map<String, dynamic> json) => SearchResponse(
    query: json['query']?.toString() ?? '',
    hashtag: json['hashtag']?.toString(),
    posts: PagedPosts.fromJson(
      Map<String, dynamic>.from(json['posts'] as Map? ?? {}),
    ),
    users: SearchUserPage.fromJson(
      Map<String, dynamic>.from(json['users'] as Map? ?? {}),
    ),
  );
}
