import '../../../core/network/api_client.dart';
import '../models/explore_models.dart';

/// Repository wrapping MiNet's Explore and Bookmarks REST endpoints.
class ExploreRepository {
  final ApiClient _apiClient;

  ExploreRepository({required this._apiClient});

  static String _formatDate(DateTime date) {
    final year = date.year.toString().padLeft(4, '0');
    final month = date.month.toString().padLeft(2, '0');
    final day = date.day.toString().padLeft(2, '0');
    return '$year-$month-$day';
  }

  static String? _truncate(String? raw, int maxLength) {
    if (raw == null) return null;
    final trimmed = raw.trim();
    if (trimmed.isEmpty) return null;
    if (trimmed.length <= maxLength) return trimmed;
    return trimmed.substring(0, maxLength);
  }

  Future<ExploreResponse> getExplore({
    DateTime? from,
    DateTime? to,
    String? language,
    String sort = 'stars',
  }) async {
    final query = <String, dynamic>{
      'sort': sort,
    };
    if (from != null) {
      query['from'] = _formatDate(from);
    }
    if (to != null) {
      query['to'] = _formatDate(to);
    }
    final trimmedLang = language?.trim();
    if (trimmedLang != null && trimmedLang.isNotEmpty) {
      query['language'] = trimmedLang;
    }

    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/explore',
      queryParameters: query,
    );
    return ExploreResponse.fromJson(data);
  }

  Future<ExploreRepo> getRepoOfTheDay() async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/explore/repo-of-the-day',
    );
    return ExploreRepo.fromJson(data);
  }

  Future<Map<String, dynamic>> shareRepo({
    required ExploreRepo repo,
    String? comment,
  }) async {
    final safeDesc = _truncate(repo.description, 1000);
    final safeLang = _truncate(repo.language, 100);
    final safeComment = _truncate(comment, 2000);

    final payload = <String, dynamic>{
      'repoFullName': repo.fullName,
      'repoHtmlUrl': repo.htmlUrl,
      if (repo.ownerAvatarUrl != null && repo.ownerAvatarUrl!.isNotEmpty)
        'ownerAvatarUrl': repo.ownerAvatarUrl,
      'description': ?safeDesc,
      'language': ?safeLang,
      'stars': repo.stars,
      'forks': repo.forks,
      'comment': ?safeComment,
    };

    return _apiClient.post<Map<String, dynamic>>(
      '/api/explore/share',
      data: payload,
    );
  }

  Future<List<RepoBookmark>> getBookmarks() async {
    final data = await _apiClient.get<List<dynamic>>('/api/bookmarks');
    return data
        .whereType<Map>()
        .map((e) => RepoBookmark.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<BookmarkToggleResult> toggleBookmark(ExploreRepo repo) async {
    final safeDesc = _truncate(repo.description, 1000);
    final safeLang = _truncate(repo.language, 100);

    final payload = <String, dynamic>{
      'repoFullName': repo.fullName,
      'repoHtmlUrl': repo.htmlUrl,
      if (repo.ownerAvatarUrl != null && repo.ownerAvatarUrl!.isNotEmpty)
        'ownerAvatarUrl': repo.ownerAvatarUrl,
      'description': ?safeDesc,
      'language': ?safeLang,
      'stars': repo.stars,
    };

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/bookmarks',
      data: payload,
    );
    return BookmarkToggleResult.fromJson(data);
  }

  Future<void> removeBookmark(String repoFullName) async {
    await _apiClient.delete(
      '/api/bookmarks',
      queryParameters: {'repoFullName': repoFullName.trim()},
    );
  }
}
