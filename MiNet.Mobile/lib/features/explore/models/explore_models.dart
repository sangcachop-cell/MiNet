import '../../../core/utils/date_formatter.dart';

int _parseInt(dynamic value, [int fallback = 0]) {
  if (value is int) return value;
  if (value is num) return value.toInt();
  if (value is String) return int.tryParse(value.trim()) ?? fallback;
  return fallback;
}

int? _parseNullableInt(dynamic value) {
  if (value == null) return null;
  if (value is int) return value;
  if (value is num) return value.toInt();
  if (value is String) return int.tryParse(value.trim());
  return null;
}

double _parseDouble(dynamic value, [double fallback = 0]) {
  if (value is double) return value;
  if (value is num) return value.toDouble();
  if (value is String) return double.tryParse(value.trim()) ?? fallback;
  return fallback;
}

String? _parseNullableString(dynamic value) {
  if (value == null) return null;
  final text = value.toString().trim();
  return text.isEmpty ? null : text;
}

/// Repository item returned by GET /api/explore and GET /api/explore/repo-of-the-day.
class ExploreRepo {
  final String fullName;
  final String htmlUrl;
  final String? ownerAvatarUrl;
  final String? description;
  final String? language;
  final int stars;
  final int forks;
  final double starsPerDay;
  final DateTime? createdAt;
  final bool isBookmarked;
  final int networkShareCount;

  const ExploreRepo({
    required this.fullName,
    required this.htmlUrl,
    this.ownerAvatarUrl,
    this.description,
    this.language,
    required this.stars,
    required this.forks,
    required this.starsPerDay,
    this.createdAt,
    required this.isBookmarked,
    required this.networkShareCount,
  });

  factory ExploreRepo.fromJson(Map<String, dynamic> json) {
    return ExploreRepo(
      fullName: (json['fullName'] ?? '').toString().trim(),
      htmlUrl: (json['htmlUrl'] ?? '').toString().trim(),
      ownerAvatarUrl: _parseNullableString(json['ownerAvatarUrl']),
      description: _parseNullableString(json['description']),
      language: _parseNullableString(json['language']),
      stars: _parseInt(json['stars']),
      forks: _parseInt(json['forks']),
      starsPerDay: _parseDouble(json['starsPerDay']),
      createdAt: DateFormatter.parseServerDate(json['createdAt']),
      isBookmarked: json['isBookmarked'] == true,
      networkShareCount: _parseInt(json['networkShareCount']),
    );
  }

  ExploreRepo copyWith({
    String? fullName,
    String? htmlUrl,
    String? ownerAvatarUrl,
    String? description,
    String? language,
    int? stars,
    int? forks,
    double? starsPerDay,
    DateTime? createdAt,
    bool? isBookmarked,
    int? networkShareCount,
  }) {
    return ExploreRepo(
      fullName: fullName ?? this.fullName,
      htmlUrl: htmlUrl ?? this.htmlUrl,
      ownerAvatarUrl: ownerAvatarUrl ?? this.ownerAvatarUrl,
      description: description ?? this.description,
      language: language ?? this.language,
      stars: stars ?? this.stars,
      forks: forks ?? this.forks,
      starsPerDay: starsPerDay ?? this.starsPerDay,
      createdAt: createdAt ?? this.createdAt,
      isBookmarked: isBookmarked ?? this.isBookmarked,
      networkShareCount: networkShareCount ?? this.networkShareCount,
    );
  }
}

/// Paginated/ranked GitHub search envelope returned by GET /api/explore.
class ExploreResponse {
  final DateTime? from;
  final DateTime? to;
  final String? language;
  final String sort;
  final int candidatePool;
  final int totalCount;
  final bool rateLimited;
  final bool fromCache;
  final String? error;
  final int? remainingRequests;
  final DateTime? rateLimitResetAt;
  final ExploreRepo? repoOfTheDay;
  final List<ExploreRepo> items;

  const ExploreResponse({
    this.from,
    this.to,
    this.language,
    required this.sort,
    required this.candidatePool,
    required this.totalCount,
    required this.rateLimited,
    required this.fromCache,
    this.error,
    this.remainingRequests,
    this.rateLimitResetAt,
    this.repoOfTheDay,
    required this.items,
  });

  factory ExploreResponse.fromJson(Map<String, dynamic> json) {
    final rawDaily = json['repoOfTheDay'];
    final rawItems = json['items'];
    final parsedItems = rawItems is List
        ? rawItems
            .whereType<Map>()
            .map((e) => ExploreRepo.fromJson(Map<String, dynamic>.from(e)))
            .toList()
        : <ExploreRepo>[];

    return ExploreResponse(
      from: DateFormatter.parseServerDate(json['from']),
      to: DateFormatter.parseServerDate(json['to']),
      language: _parseNullableString(json['language']),
      sort: _parseNullableString(json['sort']) ?? 'stars',
      candidatePool: _parseInt(json['candidatePool']),
      totalCount: _parseInt(json['totalCount']),
      rateLimited: json['rateLimited'] == true,
      fromCache: json['fromCache'] == true,
      error: _parseNullableString(json['error']),
      remainingRequests: _parseNullableInt(json['remainingRequests']),
      rateLimitResetAt: DateFormatter.parseServerDate(json['rateLimitResetAt']),
      repoOfTheDay: rawDaily is Map
          ? ExploreRepo.fromJson(Map<String, dynamic>.from(rawDaily))
          : null,
      items: parsedItems,
    );
  }

  ExploreResponse copyWith({
    DateTime? from,
    DateTime? to,
    String? language,
    String? sort,
    int? candidatePool,
    int? totalCount,
    bool? rateLimited,
    bool? fromCache,
    String? error,
    int? remainingRequests,
    DateTime? rateLimitResetAt,
    ExploreRepo? repoOfTheDay,
    List<ExploreRepo>? items,
  }) {
    return ExploreResponse(
      from: from ?? this.from,
      to: to ?? this.to,
      language: language ?? this.language,
      sort: sort ?? this.sort,
      candidatePool: candidatePool ?? this.candidatePool,
      totalCount: totalCount ?? this.totalCount,
      rateLimited: rateLimited ?? this.rateLimited,
      fromCache: fromCache ?? this.fromCache,
      error: error ?? this.error,
      remainingRequests: remainingRequests ?? this.remainingRequests,
      rateLimitResetAt: rateLimitResetAt ?? this.rateLimitResetAt,
      repoOfTheDay: repoOfTheDay ?? this.repoOfTheDay,
      items: items ?? this.items,
    );
  }
}

/// Saved repository snapshot returned by GET /api/bookmarks.
class RepoBookmark {
  final int id;
  final String repoFullName;
  final String repoHtmlUrl;
  final String? ownerAvatarUrl;
  final String? description;
  final String? language;
  final int stars;
  final DateTime? dateCreated;

  const RepoBookmark({
    required this.id,
    required this.repoFullName,
    required this.repoHtmlUrl,
    this.ownerAvatarUrl,
    this.description,
    this.language,
    required this.stars,
    this.dateCreated,
  });

  factory RepoBookmark.fromJson(Map<String, dynamic> json) {
    return RepoBookmark(
      id: _parseInt(json['id']),
      repoFullName: (json['repoFullName'] ?? '').toString().trim(),
      repoHtmlUrl: (json['repoHtmlUrl'] ?? '').toString().trim(),
      ownerAvatarUrl: _parseNullableString(json['ownerAvatarUrl']),
      description: _parseNullableString(json['description']),
      language: _parseNullableString(json['language']),
      stars: _parseInt(json['stars']),
      dateCreated: DateFormatter.parseServerDate(json['dateCreated']),
    );
  }
}

/// Response payload returned by POST /api/bookmarks.
class BookmarkToggleResult {
  final bool isSaved;
  final String repoFullName;

  const BookmarkToggleResult({
    required this.isSaved,
    required this.repoFullName,
  });

  factory BookmarkToggleResult.fromJson(Map<String, dynamic> json) {
    return BookmarkToggleResult(
      isSaved: json['isSaved'] == true,
      repoFullName: (json['repoFullName'] ?? '').toString().trim(),
    );
  }
}
