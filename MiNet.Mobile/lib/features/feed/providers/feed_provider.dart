import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../models/post_models.dart';
import '../services/feed_repository.dart';

class FeedProvider extends ChangeNotifier {
  final FeedRepository _repository;

  List<PostItem> _posts = [];
  List<FeedLanguageFacet> _languages = [];
  String? _selectedLanguage;
  bool _isLoading = false;
  bool _isLoadingMore = false;
  bool _hasMore = false;
  int _totalCount = 0;
  String? _errorMessage;
  bool _hasLoaded = false;

  int _loadGeneration = 0;
  bool _disposed = false;
  final Set<int> _pendingLikes = {};
  final Set<int> _pendingFavorites = {};

  FeedProvider({required this._repository});

  List<PostItem> get posts => List.unmodifiable(_posts);
  List<FeedLanguageFacet> get languages => List.unmodifiable(_languages);
  String? get selectedLanguage => _selectedLanguage;
  bool get isLoading => _isLoading;
  bool get isLoadingMore => _isLoadingMore;
  bool get hasMore => _hasMore;
  int get totalCount => _totalCount;
  String? get errorMessage => _errorMessage;
  bool get hasLoaded => _hasLoaded;

  Future<void> loadInitial({String? language}) async {
    if (language != null) {
      final trimmed = language.trim();
      _selectedLanguage = trimmed.isEmpty ? null : trimmed;
    }

    final generation = ++_loadGeneration;
    _isLoading = true;
    _isLoadingMore = false;
    _errorMessage = null;
    _safeNotify();

    try {
      final feedFuture = _repository.getFeed(
        language: _selectedLanguage,
        skip: 0,
        take: AppConfig.defaultFeedPageSize,
      );
      final languagesFuture = _fetchLanguagesOrNull();

      final results = await Future.wait<Object?>([feedFuture, languagesFuture]);
      if (generation != _loadGeneration || _disposed) return;

      final page = results[0] as PagedPosts;
      final fetchedLanguages = results[1] as List<FeedLanguageFacet>?;

      _posts = List<PostItem>.from(page.items);
      if (fetchedLanguages != null) {
        _languages = fetchedLanguages;
      }
      _totalCount = page.totalCount;
      _hasMore = page.hasMore;
      _hasLoaded = true;
      _errorMessage = null;
    } catch (e) {
      if (generation != _loadGeneration || _disposed) return;
      _errorMessage = _messageFor(e);
    } finally {
      if (generation == _loadGeneration && !_disposed) {
        _isLoading = false;
        _safeNotify();
      }
    }
  }

  Future<void> loadMore() async {
    if (!_hasMore || _isLoadingMore || _isLoading) return;

    final generation = _loadGeneration;
    _isLoadingMore = true;
    _errorMessage = null;
    _safeNotify();

    try {
      final page = await _repository.getFeed(
        language: _selectedLanguage,
        skip: _posts.length,
        take: AppConfig.defaultFeedPageSize,
      );
      if (generation != _loadGeneration || _disposed) return;

      final existingIds = _posts.map((p) => p.id).toSet();
      final freshItems =
          page.items.where((item) => !existingIds.contains(item.id)).toList();

      _posts = [..._posts, ...freshItems];
      _totalCount = page.totalCount;
      _hasMore = page.hasMore;
      _errorMessage = null;
    } catch (e) {
      if (generation != _loadGeneration || _disposed) return;
      _errorMessage = _messageFor(e);
    } finally {
      if (generation == _loadGeneration && !_disposed) {
        _isLoadingMore = false;
        _safeNotify();
      }
    }
  }

  Future<void> selectLanguage(String? language) async {
    final trimmed = language?.trim();
    final normalized = (trimmed == null || trimmed.isEmpty) ? null : trimmed;

    if (_selectedLanguage == normalized && _hasLoaded && _errorMessage == null) {
      return;
    }

    _selectedLanguage = normalized;
    await loadInitial();
  }

  void prependPost(PostItem post) {
    final selected = _selectedLanguage?.trim().toLowerCase();
    final postLang = post.language?.trim().toLowerCase();
    if (selected != null && selected.isNotEmpty && postLang != selected) {
      unawaited(_refreshLanguagesSilently());
      return;
    }

    final existingIndex = _posts.indexWhere((p) => p.id == post.id);
    if (existingIndex >= 0) {
      final updated = List<PostItem>.from(_posts)..removeAt(existingIndex);
      updated.insert(0, post);
      _posts = updated;
    } else {
      _posts = [post, ..._posts];
      _totalCount += 1;
    }
    _safeNotify();
    unawaited(_refreshLanguagesSilently());
  }

  Future<PostItem> createPost({
    String? content,
    String? imageUrl,
    String? filePath,
    List<int>? fileBytes,
    String? fileName,
  }) async {
    final PostItem created;
    if (fileBytes != null && fileBytes.isNotEmpty) {
      final resolvedName = (fileName != null && fileName.trim().isNotEmpty)
          ? fileName.trim()
          : 'upload.jpg';
      created = await _repository.createPostMultipartBytes(
        content: content,
        bytes: fileBytes,
        fileName: resolvedName,
      );
    } else if (filePath != null && filePath.trim().isNotEmpty) {
      final resolvedName = (fileName != null && fileName.trim().isNotEmpty)
          ? fileName.trim()
          : _extractFileName(filePath);
      created = await _repository.createPostMultipart(
        content: content,
        filePath: filePath,
        fileName: resolvedName,
      );
    } else {
      created = await _repository.createPostJson(
        content: (content ?? '').trim(),
        imageUrl: imageUrl,
      );
    }

    prependPost(created);
    return created;
  }

  Future<PostItem> updatePost(int postId, String content) async {
    final updated = await _repository.updatePost(postId, content);
    _replacePost(updated);
    unawaited(_refreshLanguagesSilently());
    return updated;
  }

  Future<void> deletePost(int postId) async {
    await _repository.deletePost(postId);
    final beforeCount = _posts.length;
    _posts = _posts.where((p) => p.id != postId).toList();
    if (_posts.length < beforeCount && _totalCount > 0) {
      _totalCount -= 1;
    }
    _safeNotify();
    unawaited(_refreshLanguagesSilently());
  }

  Future<ToggleResult> toggleLike(int postId) async {
    final index = _posts.indexWhere((p) => p.id == postId);
    if (_pendingLikes.contains(postId) && index >= 0) {
      final current = _posts[index];
      return ToggleResult(
        isActive: current.isLikedByMe,
        count: current.likesCount,
      );
    }

    final generation = _loadGeneration;
    _pendingLikes.add(postId);
    bool? previousLiked;
    int? previousCount;

    if (index >= 0) {
      final previous = _posts[index];
      previousLiked = previous.isLikedByMe;
      previousCount = previous.likesCount;
      final nextLiked = !previous.isLikedByMe;
      final nextCount =
          (previous.likesCount + (nextLiked ? 1 : -1)).clamp(0, 1 << 30);
      _replaceAt(
        index,
        previous.copyWith(isLikedByMe: nextLiked, likesCount: nextCount),
      );
    }

    try {
      final result = await _repository.toggleLike(postId);
      if (generation == _loadGeneration && !_disposed) {
        final currentIdx = _posts.indexWhere((p) => p.id == postId);
        if (currentIdx >= 0) {
          _replaceAt(
            currentIdx,
            _posts[currentIdx].copyWith(
              isLikedByMe: result.isActive,
              likesCount: result.count,
            ),
          );
        }
      }
      return result;
    } catch (_) {
      if (generation == _loadGeneration &&
          !_disposed &&
          previousLiked != null &&
          previousCount != null) {
        final rollbackIdx = _posts.indexWhere((p) => p.id == postId);
        if (rollbackIdx >= 0) {
          _replaceAt(
            rollbackIdx,
            _posts[rollbackIdx].copyWith(
              isLikedByMe: previousLiked,
              likesCount: previousCount,
            ),
          );
        }
      }
      rethrow;
    } finally {
      if (generation == _loadGeneration) {
        _pendingLikes.remove(postId);
      }
    }
  }

  Future<ToggleResult> toggleFavorite(int postId) async {
    final index = _posts.indexWhere((p) => p.id == postId);
    if (_pendingFavorites.contains(postId) && index >= 0) {
      final current = _posts[index];
      return ToggleResult(
        isActive: current.isFavoritedByMe,
        count: current.favoritesCount,
      );
    }

    final generation = _loadGeneration;
    _pendingFavorites.add(postId);
    bool? previousFavorited;
    int? previousCount;

    if (index >= 0) {
      final previous = _posts[index];
      previousFavorited = previous.isFavoritedByMe;
      previousCount = previous.favoritesCount;
      final nextSaved = !previous.isFavoritedByMe;
      final nextCount =
          (previous.favoritesCount + (nextSaved ? 1 : -1)).clamp(0, 1 << 30);
      _replaceAt(
        index,
        previous.copyWith(
          isFavoritedByMe: nextSaved,
          favoritesCount: nextCount,
        ),
      );
    }

    try {
      final result = await _repository.toggleFavorite(postId);
      if (generation == _loadGeneration && !_disposed) {
        final currentIdx = _posts.indexWhere((p) => p.id == postId);
        if (currentIdx >= 0) {
          _replaceAt(
            currentIdx,
            _posts[currentIdx].copyWith(
              isFavoritedByMe: result.isActive,
              favoritesCount: result.count,
            ),
          );
        }
      }
      return result;
    } catch (_) {
      if (generation == _loadGeneration &&
          !_disposed &&
          previousFavorited != null &&
          previousCount != null) {
        final rollbackIdx = _posts.indexWhere((p) => p.id == postId);
        if (rollbackIdx >= 0) {
          _replaceAt(
            rollbackIdx,
            _posts[rollbackIdx].copyWith(
              isFavoritedByMe: previousFavorited,
              favoritesCount: previousCount,
            ),
          );
        }
      }
      rethrow;
    } finally {
      if (generation == _loadGeneration) {
        _pendingFavorites.remove(postId);
      }
    }
  }

  Future<PostComment> addComment(int postId, String content) async {
    final created = await _repository.addComment(postId, content);
    final index = _posts.indexWhere((p) => p.id == postId);
    if (index >= 0) {
      final current = _posts[index];
      final nextComments = [...current.comments, created];
      _replaceAt(
        index,
        current.copyWith(
          comments: nextComments,
          commentsCount: current.commentsCount + 1,
        ),
      );
    }
    return created;
  }

  Future<void> deleteComment(int postId, int commentId) async {
    await _repository.deleteComment(commentId);
    final index = _posts.indexWhere((p) => p.id == postId);
    if (index >= 0) {
      final current = _posts[index];
      final nextComments =
          current.comments.where((c) => c.id != commentId).toList();
      final removed = nextComments.length < current.comments.length;
      final nextCount = removed
          ? (current.commentsCount - 1).clamp(0, 1 << 30)
          : current.commentsCount;
      _replaceAt(
        index,
        current.copyWith(
          comments: nextComments,
          commentsCount: nextCount,
        ),
      );
    }
  }

  Future<void> reportPost(int postId) async {
    await _repository.reportPost(postId);
  }

  Future<PostItem> toggleVisibility(int postId) async {
    final updated = await _repository.toggleVisibility(postId);
    _replacePost(updated);
    return updated;
  }

  void reset() {
    _loadGeneration += 1;
    _posts = [];
    _languages = [];
    _selectedLanguage = null;
    _isLoading = false;
    _isLoadingMore = false;
    _hasMore = false;
    _totalCount = 0;
    _errorMessage = null;
    _hasLoaded = false;
    _pendingLikes.clear();
    _pendingFavorites.clear();
    _safeNotify();
  }

  Future<List<FeedLanguageFacet>?> _fetchLanguagesOrNull() async {
    try {
      return await _repository.getFeedLanguages();
    } catch (_) {
      return null;
    }
  }

  Future<void> _refreshLanguagesSilently() async {
    final generation = _loadGeneration;
    try {
      final fetched = await _repository.getFeedLanguages();
      if (generation != _loadGeneration || _disposed) return;
      _languages = fetched;
      _safeNotify();
    } catch (_) {
      // Non-fatal: keep existing facet list until next manual refresh.
    }
  }

  void _replacePost(PostItem updated) {
    final index = _posts.indexWhere((p) => p.id == updated.id);
    if (index >= 0) {
      _replaceAt(index, updated);
    }
  }

  void _replaceAt(int index, PostItem updated) {
    final copy = List<PostItem>.from(_posts);
    copy[index] = updated;
    _posts = copy;
    _safeNotify();
  }

  static String _extractFileName(String path) {
    final normalized = path.replaceAll('\\', '/');
    final slash = normalized.lastIndexOf('/');
    final name = slash >= 0 ? normalized.substring(slash + 1) : normalized;
    return name.isNotEmpty ? name : 'upload.jpg';
  }

  static String _messageFor(Object error) {
    if (error is ApiException) return error.message;
    return 'Something went wrong while loading the feed.';
  }

  void _safeNotify() {
    if (!_disposed) {
      notifyListeners();
    }
  }

  @override
  void dispose() {
    _disposed = true;
    super.dispose();
  }
}
