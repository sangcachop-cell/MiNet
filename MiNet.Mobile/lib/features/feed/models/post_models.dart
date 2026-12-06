import '../../../core/utils/date_formatter.dart';

int _asInt(dynamic value, [int fallback = 0]) {
  if (value is int) return value;
  if (value is num) return value.toInt();
  if (value is String) return int.tryParse(value) ?? fallback;
  return fallback;
}

bool _asBool(dynamic value, [bool fallback = false]) {
  if (value is bool) return value;
  if (value is String) {
    final lower = value.toLowerCase();
    if (lower == 'true') return true;
    if (lower == 'false') return false;
  }
  return fallback;
}

String? _asNullableString(dynamic value) {
  if (value == null) return null;
  final text = value.toString();
  return text.isEmpty ? null : text;
}

Map<String, dynamic> _asMap(dynamic value) {
  if (value is Map<String, dynamic>) return value;
  if (value is Map) {
    return value.map((key, val) => MapEntry(key.toString(), val));
  }
  return const <String, dynamic>{};
}

class PostAuthor {
  final int id;
  final String name;
  final String? userName;
  final String? profilePictureUrl;

  const PostAuthor({
    required this.id,
    required this.name,
    this.userName,
    this.profilePictureUrl,
  });

  factory PostAuthor.fromJson(Map<String, dynamic> json) {
    return PostAuthor(
      id: _asInt(json['id']),
      name: (json['name'] ?? '').toString(),
      userName: _asNullableString(json['userName']),
      profilePictureUrl: _asNullableString(json['profilePictureUrl']),
    );
  }
}

class PostComment {
  final int id;
  final String content;
  final DateTime? dateCreated;
  final DateTime? dateUpdated;
  final PostAuthor author;

  const PostComment({
    required this.id,
    required this.content,
    this.dateCreated,
    this.dateUpdated,
    required this.author,
  });

  factory PostComment.fromJson(Map<String, dynamic> json) {
    return PostComment(
      id: _asInt(json['id']),
      content: (json['content'] ?? '').toString(),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      dateUpdated: DateFormatter.parseServerDate(json['dateUpdated']),
      author: PostAuthor.fromJson(_asMap(json['author'])),
    );
  }
}

class PostRepoShare {
  final String repoFullName;
  final String repoHtmlUrl;
  final String? ownerAvatarUrl;
  final String? description;
  final String? language;
  final int stars;
  final int forks;
  final DateTime? dateCreated;

  const PostRepoShare({
    required this.repoFullName,
    required this.repoHtmlUrl,
    this.ownerAvatarUrl,
    this.description,
    this.language,
    this.stars = 0,
    this.forks = 0,
    this.dateCreated,
  });

  factory PostRepoShare.fromJson(Map<String, dynamic> json) {
    return PostRepoShare(
      repoFullName: (json['repoFullName'] ?? '').toString(),
      repoHtmlUrl: (json['repoHtmlUrl'] ?? '').toString(),
      ownerAvatarUrl: _asNullableString(json['ownerAvatarUrl']),
      description: _asNullableString(json['description']),
      language: _asNullableString(json['language']),
      stars: _asInt(json['stars']),
      forks: _asInt(json['forks']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
    );
  }
}

class PostItem {
  final int id;
  final String content;
  final String? imageUrl;
  final String? language;
  final String? languageLabel;
  final bool isPrivate;
  final bool isEdited;
  final DateTime? dateCreated;
  final DateTime? dateUpdate;
  final int likesCount;
  final int commentsCount;
  final int favoritesCount;
  final bool isLikedByMe;
  final bool isFavoritedByMe;
  final bool isOwner;
  final PostAuthor author;
  final PostRepoShare? repoShare;
  final List<PostComment> comments;

  const PostItem({
    required this.id,
    required this.content,
    this.imageUrl,
    this.language,
    this.languageLabel,
    this.isPrivate = false,
    this.isEdited = false,
    this.dateCreated,
    this.dateUpdate,
    this.likesCount = 0,
    this.commentsCount = 0,
    this.favoritesCount = 0,
    this.isLikedByMe = false,
    this.isFavoritedByMe = false,
    this.isOwner = false,
    required this.author,
    this.repoShare,
    this.comments = const [],
  });

  factory PostItem.fromJson(Map<String, dynamic> json) {
    final rawComments = json['comments'];
    final parsedComments = rawComments is List
        ? rawComments
            .whereType<Map>()
            .map((e) => PostComment.fromJson(_asMap(e)))
            .toList()
        : <PostComment>[];

    final rawRepoShare = json['repoShare'];
    final repoShare = rawRepoShare is Map
        ? PostRepoShare.fromJson(_asMap(rawRepoShare))
        : null;

    return PostItem(
      id: _asInt(json['id']),
      content: (json['content'] ?? '').toString(),
      imageUrl: _asNullableString(json['imageUrl']),
      language: _asNullableString(json['language']),
      languageLabel: _asNullableString(json['languageLabel']),
      isPrivate: _asBool(json['isPrivate']),
      isEdited: _asBool(json['isEdited']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
      dateUpdate: DateFormatter.parseServerDate(json['dateUpdate']),
      likesCount: _asInt(json['likesCount']),
      commentsCount: _asInt(json['commentsCount'], parsedComments.length),
      favoritesCount: _asInt(json['favoritesCount']),
      isLikedByMe: _asBool(json['isLikedByMe']),
      isFavoritedByMe: _asBool(json['isFavoritedByMe']),
      isOwner: _asBool(json['isOwner']),
      author: PostAuthor.fromJson(_asMap(json['author'])),
      repoShare: repoShare,
      comments: parsedComments,
    );
  }

  PostItem copyWith({
    int? id,
    String? content,
    String? imageUrl,
    bool clearImageUrl = false,
    String? language,
    bool clearLanguage = false,
    String? languageLabel,
    bool clearLanguageLabel = false,
    bool? isPrivate,
    bool? isEdited,
    DateTime? dateCreated,
    DateTime? dateUpdate,
    int? likesCount,
    int? commentsCount,
    int? favoritesCount,
    bool? isLikedByMe,
    bool? isFavoritedByMe,
    bool? isOwner,
    PostAuthor? author,
    PostRepoShare? repoShare,
    bool clearRepoShare = false,
    List<PostComment>? comments,
  }) {
    return PostItem(
      id: id ?? this.id,
      content: content ?? this.content,
      imageUrl: clearImageUrl ? null : (imageUrl ?? this.imageUrl),
      language: clearLanguage ? null : (language ?? this.language),
      languageLabel:
          clearLanguageLabel ? null : (languageLabel ?? this.languageLabel),
      isPrivate: isPrivate ?? this.isPrivate,
      isEdited: isEdited ?? this.isEdited,
      dateCreated: dateCreated ?? this.dateCreated,
      dateUpdate: dateUpdate ?? this.dateUpdate,
      likesCount: likesCount ?? this.likesCount,
      commentsCount: commentsCount ?? this.commentsCount,
      favoritesCount: favoritesCount ?? this.favoritesCount,
      isLikedByMe: isLikedByMe ?? this.isLikedByMe,
      isFavoritedByMe: isFavoritedByMe ?? this.isFavoritedByMe,
      isOwner: isOwner ?? this.isOwner,
      author: author ?? this.author,
      repoShare: clearRepoShare ? null : (repoShare ?? this.repoShare),
      comments: comments ?? this.comments,
    );
  }
}

class PagedPosts {
  final List<PostItem> items;
  final int skip;
  final int take;
  final int totalCount;
  final bool hasMore;

  const PagedPosts({
    required this.items,
    required this.skip,
    required this.take,
    required this.totalCount,
    required this.hasMore,
  });

  factory PagedPosts.fromJson(Map<String, dynamic> json) {
    final rawItems = json['items'];
    final items = rawItems is List
        ? rawItems
            .whereType<Map>()
            .map((e) => PostItem.fromJson(_asMap(e)))
            .toList()
        : <PostItem>[];

    final skip = _asInt(json['skip']);
    final take = _asInt(json['take']);
    final totalCount = _asInt(json['totalCount'], items.length);
    final hasMore = json.containsKey('hasMore')
        ? _asBool(json['hasMore'])
        : (skip + items.length < totalCount);

    return PagedPosts(
      items: items,
      skip: skip,
      take: take,
      totalCount: totalCount,
      hasMore: hasMore,
    );
  }
}

class FeedLanguageFacet {
  final String language;
  final String label;
  final int count;

  const FeedLanguageFacet({
    required this.language,
    required this.label,
    required this.count,
  });

  factory FeedLanguageFacet.fromJson(Map<String, dynamic> json) {
    final language = (json['language'] ?? '').toString();
    final rawLabel = (json['label'] ?? '').toString().trim();
    return FeedLanguageFacet(
      language: language,
      label: rawLabel.isNotEmpty ? rawLabel : language,
      count: _asInt(json['count']),
    );
  }
}

class ToggleResult {
  final bool isActive;
  final int count;

  const ToggleResult({
    required this.isActive,
    required this.count,
  });

  factory ToggleResult.fromJson(Map<String, dynamic> json) {
    return ToggleResult(
      isActive: _asBool(json['isActive']),
      count: _asInt(json['count']),
    );
  }
}
