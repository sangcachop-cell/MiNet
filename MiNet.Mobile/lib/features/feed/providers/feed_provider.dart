import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../models/post_models.dart';
import '../services/feed_repository.dart';

/// Canonical post state shared by feed, profile, favorites, search and details.
class FeedProvider extends ChangeNotifier {
  final FeedRepository _repository;
  final Map<int, PostItem> _cache = {};
  final Map<int, int> _versions = {};
  final Set<int> _deleted = {};
  final Set<int> _created = {};
  final Set<int> _favoriteChanges = {};
  final Set<String> _pending = {};
  final Map<String, Future<void>> _mutationQueues = {};
  List<int> _feedIds = [];
  List<FeedLanguageFacet> _languages = [];
  String? _selectedLanguage;
  bool _isLoading = false, _isLoadingMore = false, _hasMore = false;
  bool _hasLoaded = false, _disposed = false;
  int _totalCount = 0, _nextSkip = 0, _loadGeneration = 0, _session = 0;
  String? _errorMessage;

  FeedProvider({required this._repository});
  List<PostItem> get posts => _feedIds
      .map((id) => _cache[id])
      .whereType<PostItem>()
      .where(
        (p) => _selectedLanguage == null || p.language == _selectedLanguage,
      )
      .toList(growable: false);
  List<PostItem> get knownPosts => List.unmodifiable(_cache.values);
  Set<int> get createdIds => Set.unmodifiable(_created);
  Set<int> get favoriteChanges => Set.unmodifiable(_favoriteChanges);
  List<FeedLanguageFacet> get languages => List.unmodifiable(_languages);
  String? get selectedLanguage => _selectedLanguage;
  bool get isLoading => _isLoading;
  bool get isLoadingMore => _isLoadingMore;
  bool get hasMore => _hasMore;
  bool get hasLoaded => _hasLoaded;
  int get totalCount => _totalCount;
  int get sessionGeneration => _session;
  String? get errorMessage => _errorMessage;
  PostItem? postById(int id) => _cache[id];
  bool isDeleted(int id) => _deleted.contains(id);
  Map<int, int> captureVersions() => Map.of(_versions);

  void cachePosts(Iterable<PostItem> items, {Map<int, int>? before}) {
    for (final post in items) {
      if (_deleted.contains(post.id)) continue;
      if (before != null &&
          (_versions[post.id] ?? 0) != (before[post.id] ?? 0)) {
        continue;
      }
      _cache[post.id] = post;
    }
    _notify();
  }

  bool _put(PostItem post) {
    // A confirmed delete wins over older full mutation responses.
    if (_deleted.contains(post.id)) return false;
    _cache[post.id] = post;
    _versions[post.id] = (_versions[post.id] ?? 0) + 1;
    _notify();
    return true;
  }

  Future<void> loadInitial({String? language}) async {
    if (language != null) {
      _selectedLanguage = language.trim().isEmpty ? null : language.trim();
    }
    final generation = ++_loadGeneration;
    final session = _session;
    final before = captureVersions();
    final createdBefore = Set<int>.of(_created);
    _isLoading = true;
    _isLoadingMore = false;
    _errorMessage = null;
    _notify();
    try {
      final pageFuture = _repository.getFeed(
        language: _selectedLanguage,
        take: AppConfig.defaultFeedPageSize,
      );
      final facetsFuture = _repository.getFeedLanguages().catchError(
        (_) => _languages,
      );
      final page = await pageFuture;
      final facets = await facetsFuture;
      if (_disposed || generation != _loadGeneration || session != _session) {
        return;
      }
      cachePosts(page.items, before: before);
      final createdDuringLoad = _feedIds.where((id) {
        if (createdBefore.contains(id) || !_created.contains(id)) return false;
        final post = _cache[id];
        return post != null &&
            (_selectedLanguage == null || post.language == _selectedLanguage);
      });
      _feedIds = {
        ...createdDuringLoad,
        ...page.items.map((p) => p.id),
      }.where((id) => !_deleted.contains(id)).toList();
      _languages = facets;
      _totalCount = page.totalCount;
      _nextSkip = page.skip + page.items.length;
      _hasMore = page.hasMore;
      _hasLoaded = true;
    } catch (e) {
      if (generation == _loadGeneration && session == _session) {
        _errorMessage = _message(e);
      }
    } finally {
      if (generation == _loadGeneration && session == _session) {
        _isLoading = false;
        _notify();
      }
    }
  }

  Future<void> loadMore() async {
    if (!_hasMore || _isLoading || _isLoadingMore) return;
    final generation = _loadGeneration, session = _session;
    final before = captureVersions();
    _isLoadingMore = true;
    _errorMessage = null;
    _notify();
    try {
      final page = await _repository.getFeed(
        language: _selectedLanguage,
        skip: _nextSkip,
        take: AppConfig.defaultFeedPageSize,
      );
      if (_disposed || generation != _loadGeneration || session != _session) {
        return;
      }
      cachePosts(page.items, before: before);
      _feedIds = {
        ..._feedIds,
        ...page.items.map((p) => p.id),
      }.where((id) => !_deleted.contains(id)).toList();
      _nextSkip = page.skip + page.items.length;
      _totalCount = page.totalCount;
      _hasMore = page.hasMore && page.items.isNotEmpty;
    } catch (e) {
      if (generation == _loadGeneration && session == _session) {
        _errorMessage = _message(e);
      }
    } finally {
      if (generation == _loadGeneration && session == _session) {
        _isLoadingMore = false;
        _notify();
      }
    }
  }

  Future<void> selectLanguage(String? language) async {
    final normalized = language?.trim();
    _selectedLanguage = normalized == null || normalized.isEmpty
        ? null
        : normalized;
    await loadInitial();
  }

  void prependPost(PostItem post) {
    _created.add(post.id);
    _deleted.remove(post.id);
    _put(post);
    if (_selectedLanguage == null || post.language == _selectedLanguage) {
      if (!_feedIds.contains(post.id)) _totalCount++;
      _feedIds = [post.id, ..._feedIds.where((id) => id != post.id)];
    }
    _notify();
    unawaited(_refreshLanguages());
  }

  Future<PostItem> createPost({
    String? content,
    String? imageUrl,
    String? filePath,
    List<int>? fileBytes,
    String? fileName,
  }) async {
    final session = _session;
    final PostItem created;
    if (fileBytes != null && fileBytes.isNotEmpty) {
      created = await _repository.createPostMultipartBytes(
        content: content,
        bytes: fileBytes,
        fileName: fileName ?? 'upload.jpg',
      );
    } else if (filePath != null && filePath.isNotEmpty) {
      created = await _repository.createPostMultipart(
        content: content,
        filePath: filePath,
        fileName: fileName ?? filePath.replaceAll('\\', '/').split('/').last,
      );
    } else {
      created = await _repository.createPostJson(
        content: (content ?? '').trim(),
        imageUrl: imageUrl,
      );
    }
    if (session == _session && !_disposed) prependPost(created);
    return created;
  }

  Future<PostItem> loadPost(int id) async {
    final session = _session, version = _versions[id] ?? 0;
    try {
      final post = await _repository.getPost(id);
      if (session == _session &&
          !_disposed &&
          (_versions[id] ?? 0) == version) {
        _deleted.remove(id);
        _cache[id] = post;
        _notify();
      }
      return _cache[id] ?? post;
    } on ApiException catch (e) {
      if (session == _session && (e.statusCode == 403 || e.statusCode == 404)) {
        _remove(id);
      }
      rethrow;
    }
  }

  Future<PostItem> updatePost(int id, String content) => _mutatePost(
    id,
    'content',
    () => _repository.updatePost(id, content),
    (current, result) => current.copyWith(
      content: result.content,
      dateUpdate: result.dateUpdate,
      isEdited: result.isEdited,
      language: result.language,
      clearLanguage: result.language == null,
      languageLabel: result.languageLabel,
      clearLanguageLabel: result.languageLabel == null,
    ),
    refreshLanguages: true,
  );

  Future<PostItem> toggleVisibility(int id) => _mutatePost(
    id,
    'visibility',
    () => _repository.toggleVisibility(id),
    (current, result) => current.copyWith(isPrivate: result.isPrivate),
  );

  Future<PostItem> _mutatePost(
    int id,
    String field,
    Future<PostItem> Function() send,
    PostItem Function(PostItem current, PostItem result) merge, {
    bool refreshLanguages = false,
  }) async {
    final session = _session;
    final key = '${field}_$id';
    final previous = _mutationQueues[key];
    final settled = Completer<void>();
    final barrier = settled.future;
    _mutationQueues[key] = barrier;
    try {
      // Serialize writes to the same field; request IDs cannot order SQL commits.
      if (previous != null) await previous;
      if (_disposed || session != _session || _deleted.contains(id)) {
        throw StateError(
          'This post is no longer available in the current session.',
        );
      }
      final result = await send();
      if (!_disposed && session == _session && !_deleted.contains(id)) {
        // A full DTO also carries fields captured before other accepted writes.
        final current = _cache[id];
        if (_put(current == null ? result : merge(current, result)) &&
            refreshLanguages) {
          unawaited(_refreshLanguages());
        }
      }
      return result;
    } finally {
      // An old session must not release or remove a new session's queue.
      if (identical(_mutationQueues[key], barrier)) {
        _mutationQueues.remove(key);
      }
      settled.complete();
    }
  }

  Future<void> deletePost(int id) async {
    final session = _session;
    await _repository.deletePost(id);
    if (session == _session && !_disposed) {
      _remove(id);
      unawaited(_refreshLanguages());
    }
  }

  void _remove(int id) {
    _cache.remove(id);
    _deleted.add(id);
    _created.remove(id);
    _versions[id] = (_versions[id] ?? 0) + 1;
    if (_feedIds.remove(id)) {
      _totalCount = (_totalCount - 1).clamp(0, 1 << 30);
      _nextSkip = (_nextSkip - 1).clamp(0, 1 << 30);
    }
    _notify();
  }

  Future<ToggleResult> toggleLike(int id) => _toggle(id, favorite: false);
  Future<ToggleResult> toggleFavorite(int id) => _toggle(id, favorite: true);
  Future<ToggleResult> _toggle(int id, {required bool favorite}) async {
    final key = '${favorite ? 'favorite' : 'like'}_$id';
    final original = _cache[id];
    if (_pending.contains(key)) {
      return ToggleResult(
        isActive: favorite
            ? original?.isFavoritedByMe ?? false
            : original?.isLikedByMe ?? false,
        count: favorite
            ? original?.favoritesCount ?? 0
            : original?.likesCount ?? 0,
      );
    }
    final session = _session;
    _pending.add(key);
    if (favorite) _favoriteChanges.add(id);
    void patch(bool active, int count) {
      final current = _cache[id];
      if (current == null) return;
      _put(
        favorite
            ? current.copyWith(isFavoritedByMe: active, favoritesCount: count)
            : current.copyWith(isLikedByMe: active, likesCount: count),
      );
    }

    final wasActive = favorite
        ? original?.isFavoritedByMe ?? false
        : original?.isLikedByMe ?? false;
    final oldCount = favorite
        ? original?.favoritesCount ?? 0
        : original?.likesCount ?? 0;
    patch(!wasActive, (oldCount + (wasActive ? -1 : 1)).clamp(0, 1 << 30));
    try {
      final result = favorite
          ? await _repository.toggleFavorite(id)
          : await _repository.toggleLike(id);
      if (session == _session && !_disposed) {
        patch(result.isActive, result.count);
      }
      return result;
    } catch (_) {
      if (session == _session && !_disposed) patch(wasActive, oldCount);
      rethrow;
    } finally {
      if (session == _session) _pending.remove(key);
    }
  }

  Future<PostComment> addComment(int id, String content) async {
    final session = _session;
    final created = await _repository.addComment(id, content);
    final current = _cache[id];
    if (session == _session && !_disposed && current != null) {
      final comments = [
        ...current.comments.where((c) => c.id != created.id),
        created,
      ];
      _put(
        current.copyWith(
          comments: comments,
          commentsCount: current.commentsCount + 1,
        ),
      );
    }
    return created;
  }

  Future<void> deleteComment(int id, int commentId) async {
    final session = _session;
    await _repository.deleteComment(commentId);
    final current = _cache[id];
    if (session == _session && !_disposed && current != null) {
      _put(
        current.copyWith(
          comments: current.comments.where((c) => c.id != commentId).toList(),
          commentsCount: (current.commentsCount - 1).clamp(0, 1 << 30),
        ),
      );
    }
  }

  Future<void> reportPost(int id) => _repository.reportPost(id);

  void updateAuthor(PostAuthor author) {
    for (final post in _cache.values.toList()) {
      final comments = post.comments
          .map(
            (c) => c.author.id == author.id
                ? PostComment(
                    id: c.id,
                    content: c.content,
                    dateCreated: c.dateCreated,
                    dateUpdated: c.dateUpdated,
                    author: author,
                  )
                : c,
          )
          .toList();
      if (post.author.id == author.id ||
          comments.any((c) => c.author.id == author.id)) {
        _put(
          post.copyWith(
            author: post.author.id == author.id ? author : post.author,
            comments: comments,
          ),
        );
      }
    }
  }

  Future<void> _refreshLanguages() async {
    final session = _session;
    try {
      final result = await _repository.getFeedLanguages();
      if (session == _session && !_disposed) {
        _languages = result;
        _notify();
      }
    } catch (_) {
      /* Keep the last successful facets on a transient error. */
    }
  }

  void reset() {
    _session++;
    _loadGeneration++;
    _cache.clear();
    _versions.clear();
    _deleted.clear();
    _created.clear();
    _favoriteChanges.clear();
    _pending.clear();
    _mutationQueues.clear();
    _feedIds = [];
    _languages = [];
    _selectedLanguage = null;
    _isLoading = false;
    _isLoadingMore = false;
    _hasMore = false;
    _totalCount = 0;
    _nextSkip = 0;
    _errorMessage = null;
    _hasLoaded = false;
    _notify();
  }

  static String _message(Object error) => error is ApiException
      ? error.message
      : 'Unable to load posts. Try again.';
  void _notify() {
    if (!_disposed) notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
