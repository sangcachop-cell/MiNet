import 'package:flutter/foundation.dart';

import '../../../core/network/api_exception.dart';
import '../../auth/models/auth_models.dart';
import '../../feed/models/post_models.dart';
import '../../feed/providers/feed_provider.dart';
import '../services/social_repository.dart';

class MiNetSearchController extends ChangeNotifier {
  final SocialRepository repository;
  final FeedProvider store;
  String query = '', type = 'all';
  String? hashtag, error;
  bool loading = false, loaded = false, hasMore = false, _disposed = false;
  int postsTotal = 0, usersTotal = 0, _skip = 0, _generation = 0;
  List<int> _postIds = [];
  List<UserProfile> users = [];
  late final int _session;
  MiNetSearchController({required this.repository, required this.store}) {
    _session = store.sessionGeneration;
    store.addListener(_notify);
  }
  List<PostItem> get posts => _session == store.sessionGeneration
      ? _postIds.map(store.postById).whereType<PostItem>().toList()
      : [];
  Future<void> search(
    String value, {
    String resultType = 'all',
    String? exactHashtag,
  }) async {
    _generation++;
    query = value.trim();
    type = resultType;
    hashtag = exactHashtag;
    if (query.startsWith('#') && exactHashtag == null) {
      hashtag = query.substring(1);
      query = '';
    }
    _postIds = [];
    users = [];
    _skip = 0;
    loaded = false;
    hasMore = false;
    error = null;
    if (query.isEmpty && (hashtag?.isEmpty ?? true)) {
      loading = false;
      _notify();
      return;
    }
    await _load(more: false);
  }

  Future<void> loadMore() async {
    if (hasMore && !loading) await _load(more: true);
  }

  Future<void> _load({required bool more}) async {
    final generation = _generation;
    final before = store.captureVersions();
    loading = true;
    _notify();
    try {
      final response = await repository.search(
        query: query,
        hashtag: hashtag,
        type: type,
        skip: more ? _skip : 0,
      );
      if (_disposed ||
          generation != _generation ||
          _session != store.sessionGeneration) {
        return;
      }
      store.cachePosts(response.posts.items, before: before);
      _postIds = {
        ..._postIds,
        ...response.posts.items.map((p) => p.id),
      }.toList();
      users = {
        for (final u in [...users, ...response.users.items]) u.id: u,
      }.values.toList();
      _skip = response.posts.hasMore
          ? response.posts.skip + response.posts.take
          : response.users.skip + response.users.take;
      postsTotal = response.posts.totalCount;
      usersTotal = response.users.totalCount;
      hasMore = response.posts.hasMore || response.users.hasMore;
      loaded = true;
      error = null;
    } catch (e) {
      if (!_disposed &&
          generation == _generation &&
          _session == store.sessionGeneration) {
        error = e is ApiException ? e.message : 'Unable to search. Try again.';
      }
    } finally {
      if (!_disposed &&
          generation == _generation &&
          _session == store.sessionGeneration) {
        loading = false;
        _notify();
      }
    }
  }

  void _notify() {
    if (_disposed) return;
    if (_session != store.sessionGeneration) {
      _generation++;
      _postIds = [];
      users = [];
      postsTotal = 0;
      usersTotal = 0;
      loading = false;
      loaded = false;
      hasMore = false;
      error = null;
    }
    notifyListeners();
  }

  @override
  void dispose() {
    _disposed = true;
    _generation++;
    store.removeListener(_notify);
    super.dispose();
  }
}
