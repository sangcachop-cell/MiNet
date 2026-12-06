import 'package:flutter/foundation.dart';
import '../../../core/network/api_exception.dart';
import '../models/explore_models.dart';
import '../services/explore_repository.dart';

/// State controller for GitHub repository discovery and saved bookmarks.
class ExploreProvider extends ChangeNotifier {
  static const List<String> supportedLanguages = [
    'C#',
    'Python',
    'TypeScript',
    'JavaScript',
    'Rust',
    'Go',
    'Dart',
    'Java',
    'C++',
    'Kotlin',
    'Swift',
  ];

  static const String sortStars = 'stars';
  static const String sortRising = 'rising';
  static const List<int> rangeOptions = [7, 30, 90];

  final ExploreRepository _repository;

  ExploreResponse? _explore;
  List<RepoBookmark> _bookmarks = [];
  String _sort = sortStars;
  int _rangeDays = 7;
  DateTime? _customFrom;
  DateTime? _customTo;
  String? _selectedLanguage;
  bool _isLoadingExplore = false;
  bool _isLoadingBookmarks = false;
  String? _errorMessage;
  String? _bookmarksError;

  final Set<String> _togglingBookmarks = {};
  final Set<String> _removingBookmarks = {};
  bool _hasLoadedBookmarks = false;
  int _sessionGeneration = 0;
  int _exploreRequestSeq = 0;
  int _bookmarksRequestSeq = 0;
  bool _disposed = false;

  ExploreProvider({required this._repository});

  ExploreResponse? get explore => _explore;
  List<RepoBookmark> get bookmarks => List.unmodifiable(_bookmarks);
  String get sort => _sort;
  int get rangeDays => _rangeDays;
  DateTime? get customFrom => _customFrom;
  DateTime? get customTo => _customTo;
  bool get hasCustomRange => _customFrom != null && _customTo != null;
  String? get selectedLanguage => _selectedLanguage;
  bool get isLoadingExplore => _isLoadingExplore;
  bool get isLoadingBookmarks => _isLoadingBookmarks;
  bool get hasLoadedBookmarks => _hasLoadedBookmarks;
  String? get errorMessage => _errorMessage;
  String? get bookmarksError => _bookmarksError;

  bool isTogglingBookmark(String repoFullName) =>
      _togglingBookmarks.contains(repoFullName.trim().toLowerCase());

  bool isRemovingBookmark(String repoFullName) =>
      _removingBookmarks.contains(repoFullName.trim().toLowerCase());

  Future<void> loadExplore() async {
    final seq = ++_exploreRequestSeq;
    _isLoadingExplore = true;
    _errorMessage = null;
    _notify();

    try {
      final to = _customTo ?? DateTime.now();
      final from = _customFrom ?? to.subtract(Duration(days: _rangeDays - 1));
      final response = await _repository.getExplore(
        from: from,
        to: to,
        language: _selectedLanguage,
        sort: _sort,
      );
      if (seq != _exploreRequestSeq || _disposed) return;
      _explore = response;
    } on ApiException catch (e) {
      if (seq != _exploreRequestSeq || _disposed) return;
      _errorMessage = e.message;
    } catch (_) {
      if (seq != _exploreRequestSeq || _disposed) return;
      _errorMessage = 'Could not load repositories. Pull to try again.';
    } finally {
      if (seq == _exploreRequestSeq && !_disposed) {
        _isLoadingExplore = false;
        _notify();
      }
    }
  }

  Future<void> loadBookmarks() async {
    final seq = ++_bookmarksRequestSeq;
    _isLoadingBookmarks = true;
    _bookmarksError = null;
    _notify();

    try {
      final list = await _repository.getBookmarks();
      if (seq != _bookmarksRequestSeq || _disposed) return;
      _bookmarks = list;
      _hasLoadedBookmarks = true;
      _syncExploreBookmarkFlags();
    } on ApiException catch (e) {
      if (seq != _bookmarksRequestSeq || _disposed) return;
      _bookmarksError = e.message;
    } catch (_) {
      if (seq != _bookmarksRequestSeq || _disposed) return;
      _bookmarksError = 'Could not load saved repositories.';
    } finally {
      if (seq == _bookmarksRequestSeq && !_disposed) {
        _isLoadingBookmarks = false;
        _notify();
      }
    }
  }

  Future<void> setSort(String newSort) async {
    if (newSort != sortStars && newSort != sortRising) return;
    if (_sort == newSort) return;
    _sort = newSort;
    await loadExplore();
  }

  Future<void> setRangeDays(int days) async {
    if (days <= 0) return;
    if (_rangeDays == days && !hasCustomRange) return;
    _rangeDays = days;
    _customFrom = null;
    _customTo = null;
    await loadExplore();
  }

  Future<void> setCustomDateRange(DateTime from, DateTime to) async {
    final start = from.isAfter(to) ? to : from;
    final end = from.isAfter(to) ? from : to;
    _customFrom = DateTime(start.year, start.month, start.day);
    _customTo = DateTime(end.year, end.month, end.day);
    await loadExplore();
  }

  Future<void> setLanguage(String? lang) async {
    final normalized =
        (lang == null || lang.trim().isEmpty) ? null : lang.trim();
    if (_selectedLanguage == normalized) return;
    _selectedLanguage = normalized;
    await loadExplore();
  }

  Future<bool> toggleBookmark(ExploreRepo repo) async {
    final key = repo.fullName.trim().toLowerCase();
    if (_togglingBookmarks.contains(key)) {
      return repo.isBookmarked;
    }

    final gen = _sessionGeneration;
    _togglingBookmarks.add(key);
    _notify();

    try {
      final result = await _repository.toggleBookmark(repo);
      if (gen != _sessionGeneration || _disposed) {
        return result.isSaved;
      }

      final canonicalName =
          result.repoFullName.isNotEmpty ? result.repoFullName : repo.fullName;

      _updateExploreBookmarkState(key, result.isSaved);

      if (result.isSaved) {
        _bookmarks = [
          RepoBookmark(
            id: 0,
            repoFullName: canonicalName,
            repoHtmlUrl: repo.htmlUrl,
            ownerAvatarUrl: repo.ownerAvatarUrl,
            description: repo.description,
            language: repo.language,
            stars: repo.stars,
            dateCreated: DateTime.now(),
          ),
          ..._bookmarks.where(
            (b) => b.repoFullName.trim().toLowerCase() != key,
          ),
        ];
      } else {
        _bookmarks = _bookmarks
            .where((b) => b.repoFullName.trim().toLowerCase() != key)
            .toList();
      }

      return result.isSaved;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _togglingBookmarks.remove(key);
        _notify();
      }
    }
  }

  Future<void> removeBookmark(String repoFullName) async {
    final key = repoFullName.trim().toLowerCase();
    if (_removingBookmarks.contains(key)) return;

    final gen = _sessionGeneration;
    _removingBookmarks.add(key);
    _notify();

    try {
      await _repository.removeBookmark(repoFullName);
      if (gen != _sessionGeneration || _disposed) return;

      _bookmarks = _bookmarks
          .where((b) => b.repoFullName.trim().toLowerCase() != key)
          .toList();
      _updateExploreBookmarkState(key, false);
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _removingBookmarks.remove(key);
        _notify();
      }
    }
  }

  Future<void> shareRepo(ExploreRepo repo, {String? comment}) async {
    await _repository.shareRepo(repo: repo, comment: comment);
  }

  void reset() {
    _sessionGeneration++;
    _exploreRequestSeq++;
    _bookmarksRequestSeq++;
    _explore = null;
    _bookmarks = [];
    _hasLoadedBookmarks = false;
    _sort = sortStars;
    _rangeDays = 7;
    _customFrom = null;
    _customTo = null;
    _selectedLanguage = null;
    _isLoadingExplore = false;
    _isLoadingBookmarks = false;
    _errorMessage = null;
    _bookmarksError = null;
    _togglingBookmarks.clear();
    _removingBookmarks.clear();
    _notify();
  }

  void _updateExploreBookmarkState(String normalizedKey, bool isBookmarked) {
    final current = _explore;
    if (current == null) return;

    final daily = current.repoOfTheDay;
    final updatedDaily = daily != null &&
            daily.fullName.trim().toLowerCase() == normalizedKey
        ? daily.copyWith(isBookmarked: isBookmarked)
        : daily;

    final updatedItems = current.items.map((item) {
      if (item.fullName.trim().toLowerCase() == normalizedKey) {
        return item.copyWith(isBookmarked: isBookmarked);
      }
      return item;
    }).toList();

    _explore = current.copyWith(
      repoOfTheDay: updatedDaily,
      items: updatedItems,
    );
  }

  void _syncExploreBookmarkFlags() {
    final current = _explore;
    if (current == null) return;

    final savedKeys =
        _bookmarks.map((b) => b.repoFullName.trim().toLowerCase()).toSet();

    final daily = current.repoOfTheDay;
    final updatedDaily = daily?.copyWith(
      isBookmarked: savedKeys.contains(
        daily.fullName.trim().toLowerCase(),
      ),
    );

    final updatedItems = current.items
        .map(
          (item) => item.copyWith(
            isBookmarked: savedKeys.contains(
              item.fullName.trim().toLowerCase(),
            ),
          ),
        )
        .toList();

    _explore = current.copyWith(
      repoOfTheDay: updatedDaily,
      items: updatedItems,
    );
  }

  void _notify() {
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
