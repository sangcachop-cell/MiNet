import 'package:flutter/foundation.dart';

import '../../../core/network/api_exception.dart';
import '../../feed/models/post_models.dart';
import '../../feed/providers/feed_provider.dart';

/// Keeps server paging offsets independent of locally removed/filtered rows.
class PostCollectionController extends ChangeNotifier {
  final FeedProvider store;
  final Future<PagedPosts> Function(int skip) fetch;
  final int? userId;
  final bool favorites;
  List<int> _ids = [];
  int _nextSkip = 0, _generation = 0;
  int totalCount = 0;
  bool loading = false, hasMore = false, loaded = false, _disposed = false;
  String? error;
  late final int _session;
  PostCollectionController({
    required this.store,
    required this.fetch,
    this.userId,
    this.favorites = false,
  }) {
    _session = store.sessionGeneration;
    store.addListener(_changed);
  }
  List<PostItem> get posts {
    if (_session != store.sessionGeneration) return [];
    final extra = favorites ? store.favoriteChanges : store.createdIds;
    final ids = <int>{...extra, ..._ids};
    final items = ids
        .map(store.postById)
        .whereType<PostItem>()
        .where(
          (p) =>
              (userId == null || p.author.id == userId) &&
              (!favorites || p.isFavoritedByMe),
        )
        .toList();
    if (userId != null) {
      items.sort((a, b) {
        final byDate = (b.dateCreated ?? DateTime(1970)).compareTo(
          a.dateCreated ?? DateTime(1970),
        );
        return byDate == 0 ? b.id.compareTo(a.id) : byDate;
      });
    }
    return items;
  }

  /// Reflects locally created and deleted posts immediately before a server reload.
  int get effectiveCount {
    final currentPosts = posts;
    if (!loaded || !hasMore) return currentPosts.length;
    final serverIds = _ids.toSet();
    final added = currentPosts.where((p) => !serverIds.contains(p.id)).length;
    final removed = _ids.where((id) {
      final post = store.postById(id);
      if (post == null) return true;
      if (userId != null && post.author.id != userId) return true;
      if (favorites && !post.isFavoritedByMe) return true;
      return false;
    }).length;
    final adjusted = totalCount + added - removed;
    return adjusted < currentPosts.length ? currentPosts.length : adjusted;
  }

  void _changed() {
    if (!_disposed) notifyListeners();
  }

  Future<void> load({bool more = false}) async {
    if (_disposed ||
        _session != store.sessionGeneration ||
        (more && (loading || !hasMore))) {
      return;
    }
    final gen = more ? _generation : ++_generation;
    final before = store.captureVersions();
    loading = true;
    error = null;
    _changed();
    try {
      final page = await fetch(more ? _nextSkip : 0);
      if (_disposed ||
          gen != _generation ||
          _session != store.sessionGeneration) {
        return;
      }
      store.cachePosts(page.items, before: before);
      _ids = {
        ...(more ? _ids : <int>[]),
        ...page.items.map((p) => p.id),
      }.toList();
      _nextSkip = page.skip + page.items.length;
      totalCount = page.totalCount;
      hasMore = page.hasMore && page.items.isNotEmpty;
      loaded = true;
    } catch (e) {
      if (!_disposed &&
          gen == _generation &&
          _session == store.sessionGeneration) {
        error = e is ApiException
            ? e.message
            : 'Unable to load posts. Try again.';
      }
    } finally {
      if (!_disposed && gen == _generation) {
        loading = false;
        _changed();
      }
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _generation++;
    store.removeListener(_changed);
    super.dispose();
  }
}
