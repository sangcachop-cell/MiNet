import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/screens/post_detail_screen.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';
import 'package:minet_mobile/features/feed/widgets/connected_post_card.dart';
import 'package:minet_mobile/features/social/models/parity_models.dart';
import 'package:minet_mobile/features/social/providers/post_collection_controller.dart';
import 'package:minet_mobile/features/social/providers/search_controller.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';
import 'package:provider/provider.dart';

enum _Mutation { update, visibility }

const _original = PostItem(
  id: 41,
  content: 'Original post',
  isOwner: true,
  isFavoritedByMe: true,
  favoritesCount: 1,
  author: PostAuthor(id: 7, name: 'Owner'),
);

ApiClient _client() => ApiClient(tokenStorage: MemoryTokenStorage());

PagedPosts _page(PostItem post) =>
    PagedPosts(items: [post], skip: 0, take: 20, totalCount: 1, hasMore: false);

PostItem _snapshot(_Mutation mutation) => mutation == _Mutation.update
    ? _original.copyWith(content: 'Updated before delete', isEdited: true)
    : _original.copyWith(isPrivate: true);

Future<PostItem> _mutate(FeedProvider store, _Mutation mutation) =>
    mutation == _Mutation.update
    ? store.updatePost(_original.id, 'Updated before delete')
    : store.toggleVisibility(_original.id);

class _HeldFeed extends FeedRepository {
  final response = Completer<PostItem>();
  int updateCalls = 0, visibilityCalls = 0, deleteAcks = 0;

  _HeldFeed() : super(apiClient: _client());

  @override
  Future<PagedPosts> getFeed({
    String? language,
    int skip = 0,
    int take = 20,
  }) async => _page(_original);

  @override
  Future<List<FeedLanguageFacet>> getFeedLanguages() async => [];

  @override
  Future<PostItem> getPost(int postId) async => _original;

  @override
  Future<PostItem> updatePost(int postId, String content) {
    updateCalls++;
    return response.future;
  }

  @override
  Future<PostItem> toggleVisibility(int postId) {
    visibilityCalls++;
    return response.future;
  }

  @override
  Future<void> deletePost(int postId) async {
    deleteAcks++;
  }
}

class _SearchRepository extends SocialRepository {
  _SearchRepository()
    : super(apiClient: _client(), tokenStorage: MemoryTokenStorage());

  @override
  Future<SearchResponse> search({
    String query = '',
    String? hashtag,
    String type = 'all',
    int skip = 0,
    int take = 20,
  }) async => SearchResponse(
    query: query,
    posts: _page(_original),
    users: const SearchUserPage(),
  );
}

class _Surfaces {
  final FeedProvider store;
  late final PostCollectionController profile = PostCollectionController(
    store: store,
    fetch: (_) async => _page(_original),
    userId: _original.author.id,
  );
  late final PostCollectionController favorites = PostCollectionController(
    store: store,
    fetch: (_) async => _page(_original),
    favorites: true,
  );
  late final MiNetSearchController search = MiNetSearchController(
    repository: _SearchRepository(),
    store: store,
  );

  _Surfaces(this.store);

  Future<void> load() async {
    await store.loadInitial();
    await profile.load();
    await favorites.load();
    await search.search('post');
  }

  Map<String, Object?> get projection => {
    'cache': store.postById(_original.id)?.id,
    'tombstone': store.isDeleted(_original.id),
    'known': store.knownPosts.map((p) => p.id).toList(),
    'feed': store.posts.map((p) => p.id).toList(),
    'profile': profile.posts.map((p) => p.id).toList(),
    'favorites': favorites.posts.map((p) => p.id).toList(),
    'search': search.posts.map((p) => p.id).toList(),
  };

  void dispose() {
    profile.dispose();
    favorites.dispose();
    search.dispose();
  }
}

void main() {
  for (final mutation in _Mutation.values) {
    testWidgets(
      '${mutation.name} DTO held before DELETE ACK cannot revive Profile/Favorites/Search/Detail',
      (tester) async {
        final repo = _HeldFeed();
        final store = FeedProvider(repository: repo);
        final surfaces = _Surfaces(store);
        final storage = MemoryTokenStorage();
        final client = ApiClient(tokenStorage: storage);
        final signals = SignalRService(tokenStorage: storage);
        final auth = AuthProvider(
          repository: AuthRepository(apiClient: client),
          tokenStorage: storage,
          apiClient: client,
          signalRService: signals,
        );
        addTearDown(() async {
          surfaces.dispose();
          store.dispose();
          auth.dispose();
          await signals.dispose();
        });
        await surfaces.load();
        await tester.pumpWidget(
          MultiProvider(
            providers: [
              ChangeNotifierProvider<FeedProvider>.value(value: store),
              ChangeNotifierProvider<AuthProvider>.value(value: auth),
            ],
            child: MaterialApp(home: PostDetailScreen(postId: _original.id)),
          ),
        );
        await tester.pumpAndSettle();
        expect(find.byType(ConnectedPostCard), findsOneWidget);
        expect(surfaces.profile.posts.single.id, _original.id);
        expect(surfaces.favorites.posts.single.id, _original.id);
        expect(surfaces.search.posts.single.id, _original.id);

        // Capture the immutable full DTO before deletion, but hold its delivery.
        final staleDto = _snapshot(mutation);
        final operation = _mutate(store, mutation);
        expect(repo.updateCalls + repo.visibilityCalls, 1);
        expect(repo.response.isCompleted, isFalse);
        await store.deletePost(_original.id);
        expect(repo.deleteAcks, 1);
        await tester.pumpAndSettle();
        final afterDelete = surfaces.projection;
        final deleteVersion = store.captureVersions()[_original.id];
        expect(afterDelete, {
          'cache': null,
          'tombstone': true,
          'known': <int>[],
          'feed': <int>[],
          'profile': <int>[],
          'favorites': <int>[],
          'search': <int>[],
        });
        expect(find.byType(ConnectedPostCard), findsNothing);
        expect(find.text('This post is no longer available.'), findsOneWidget);

        repo.response.complete(staleDto);
        expect(await operation, same(staleDto));
        await tester.pumpAndSettle();
        expect(
          {
            ...surfaces.projection,
            'detailCards': find.byType(ConnectedPostCard).evaluate().length,
            'unavailable': find
                .text('This post is no longer available.')
                .evaluate()
                .length,
          },
          {...afterDelete, 'detailCards': 0, 'unavailable': 1},
        );
        expect(store.captureVersions()[_original.id], deleteVersion);
      },
    );

    test('${mutation.name} ACK still updates live shared surfaces', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      final surfaces = _Surfaces(store);
      addTearDown(() {
        surfaces.dispose();
        store.dispose();
      });
      await surfaces.load();
      final operation = _mutate(store, mutation);
      final result = _snapshot(mutation);
      repo.response.complete(result);
      await operation;
      expect(store.isDeleted(_original.id), isFalse);
      final accepted = store.postById(_original.id)!;
      expect(accepted.content, result.content);
      expect(accepted.isEdited, result.isEdited);
      expect(accepted.isPrivate, result.isPrivate);
      expect(accepted.isFavoritedByMe, _original.isFavoritedByMe);
      expect(accepted.favoritesCount, _original.favoritesCount);
      for (final items in [
        store.posts,
        surfaces.profile.posts,
        surfaces.favorites.posts,
        surfaces.search.posts,
      ]) {
        expect(items.single, same(accepted));
      }
    });

    test('${mutation.name} held ACK cannot overwrite a new session', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final operation = _mutate(store, mutation);
      store.reset();
      final newSessionPost = _original.copyWith(content: 'New session post');
      store.cachePosts([newSessionPost]);
      final before = store.captureVersions();
      repo.response.complete(_snapshot(mutation));
      await operation;
      expect(store.postById(_original.id), same(newSessionPost));
      expect(store.isDeleted(_original.id), isFalse);
      expect(store.captureVersions(), before);
    });

    test('${mutation.name} held ACK cannot write after dispose', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      store.cachePosts([_original]);
      final operation = _mutate(store, mutation);
      store.dispose();
      repo.response.complete(_snapshot(mutation));
      await operation;
      expect(store.postById(_original.id), same(_original));
      expect(store.captureVersions(), isEmpty);
    });
  }
}
