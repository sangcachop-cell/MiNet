import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/network/api_exception.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/screens/post_detail_screen.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';
import 'package:minet_mobile/features/feed/widgets/post_card.dart';
import 'package:minet_mobile/features/social/models/parity_models.dart';
import 'package:minet_mobile/features/social/providers/post_collection_controller.dart';
import 'package:minet_mobile/features/social/providers/search_controller.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';

const _postId = 11;
const _original = PostItem(
  id: _postId,
  content: 'Original owned post',
  language: 'dart',
  isOwner: true,
  isFavoritedByMe: true,
  favoritesCount: 1,
  author: PostAuthor(id: 1, name: 'Member'),
);

ApiClient _client() => ApiClient(tokenStorage: MemoryTokenStorage());
PagedPosts _page() => const PagedPosts(
  items: [_original],
  skip: 0,
  take: 20,
  totalCount: 1,
  hasMore: false,
);

enum _Mutation { updatePost, toggleVisibility }

PostItem _mutationDto(_Mutation mutation) => _original.copyWith(
  content: mutation == _Mutation.updatePost
      ? 'Updated before delete'
      : _original.content,
  isEdited: mutation == _Mutation.updatePost,
  isPrivate: mutation == _Mutation.toggleVisibility,
);

Future<PostItem> _start(FeedProvider store, _Mutation mutation) =>
    switch (mutation) {
      _Mutation.updatePost => store.updatePost(
        _postId,
        'Updated before delete',
      ),
      _Mutation.toggleVisibility => store.toggleVisibility(_postId),
    };

class _Feed extends FeedRepository {
  final mutation = Completer<PostItem>();
  final deleteAck = Completer<void>();
  final calls = <String>[];
  int languageRequests = 0;

  _Feed() : super(apiClient: _client());

  @override
  Future<PagedPosts> getFeed({
    String? language,
    int skip = 0,
    int take = 20,
  }) async {
    calls.add('feed');
    return _page();
  }

  @override
  Future<PostItem> getPost(int postId) async {
    calls.add('detail:$postId');
    return _original;
  }

  @override
  Future<List<FeedLanguageFacet>> getFeedLanguages() async {
    languageRequests++;
    return const [];
  }

  @override
  Future<PostItem> updatePost(int postId, String content) {
    calls.add('updatePost:$postId');
    return mutation.future;
  }

  @override
  Future<PostItem> toggleVisibility(int postId) {
    calls.add('toggleVisibility:$postId');
    return mutation.future;
  }

  @override
  Future<void> deletePost(int postId) {
    calls.add('deletePost:$postId');
    return deleteAck.future;
  }
}

class _Social extends SocialRepository {
  final calls = <String>[];

  _Social() : super(apiClient: _client(), tokenStorage: MemoryTokenStorage());

  @override
  Future<PagedPosts> getUserPosts(
    int userId, {
    int skip = 0,
    int take = 20,
  }) async {
    calls.add('profile:$userId');
    return _page();
  }

  @override
  Future<PagedPosts> getFavorites({int skip = 0, int take = 20}) async {
    calls.add('favorites');
    return _page();
  }

  @override
  Future<SearchResponse> search({
    String query = '',
    String? hashtag,
    String type = 'all',
    int skip = 0,
    int take = 20,
  }) async {
    calls.add('search');
    return SearchResponse(
      query: query,
      posts: _page(),
      users: const SearchUserPage(),
    );
  }
}

class _Fixture {
  final repository = _Feed();
  final social = _Social();
  late final FeedProvider store;
  late final PostCollectionController profile, favorites;
  late final MiNetSearchController search;
  bool _controllersDisposed = false, _storeDisposed = false;

  _Fixture() {
    store = FeedProvider(repository: repository);
    profile = PostCollectionController(
      store: store,
      userId: 1,
      fetch: (skip) => social.getUserPosts(1, skip: skip),
    );
    favorites = PostCollectionController(
      store: store,
      favorites: true,
      fetch: (skip) => social.getFavorites(skip: skip),
    );
    search = MiNetSearchController(repository: social, store: store);
  }

  Future<void> load() async {
    await store.loadInitial();
    await profile.load();
    await favorites.load();
    await search.search('post');
    expect(surfaces(), {
      'cache': [_postId],
      'known': [_postId],
      'feed': [_postId],
      'profile': [_postId],
      'favorites': [_postId],
      'search': [_postId],
      'deleted': false,
    });
  }

  Map<String, Object> surfaces() => {
    'cache': [if (store.postById(_postId) != null) _postId],
    'known': store.knownPosts.map((p) => p.id).toList(),
    'feed': store.posts.map((p) => p.id).toList(),
    'profile': profile.posts.map((p) => p.id).toList(),
    'favorites': favorites.posts.map((p) => p.id).toList(),
    'search': search.posts.map((p) => p.id).toList(),
    'deleted': store.isDeleted(_postId),
  };

  void disposeControllers() {
    if (_controllersDisposed) return;
    _controllersDisposed = true;
    profile.dispose();
    favorites.dispose();
    search.dispose();
  }

  void disposeStore() {
    if (_storeDisposed) return;
    _storeDisposed = true;
    store.dispose();
  }

  void dispose() {
    disposeControllers();
    disposeStore();
  }
}

Map<String, Object?> _storeState(FeedProvider store) => {
  'post': store.postById(_postId),
  'known': store.knownPosts,
  'feed': store.posts,
  'versions': store.captureVersions(),
  'deleted': store.isDeleted(_postId),
  'created': store.createdIds,
  'total': store.totalCount,
  'session': store.sessionGeneration,
};

const _deletedSurfaces = <String, Object>{
  'cache': <int>[],
  'known': <int>[],
  'feed': <int>[],
  'profile': <int>[],
  'favorites': <int>[],
  'search': <int>[],
  'deleted': true,
};

void main() {
  for (final mutation in _Mutation.values) {
    testWidgets(
      '${mutation.name} DTO arriving after DELETE ACK cannot revive retained profile/favorites/search/detail IDs',
      (tester) async {
        final fixture = _Fixture();
        addTearDown(fixture.dispose);
        await fixture.load();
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
          auth.dispose();
          await signals.dispose();
        });
        await tester.pumpWidget(
          MultiProvider(
            providers: [
              ChangeNotifierProvider<FeedProvider>.value(value: fixture.store),
              ChangeNotifierProvider<AuthProvider>.value(value: auth),
            ],
            child: const MaterialApp(home: PostDetailScreen(postId: _postId)),
          ),
        );
        await tester.pumpAndSettle();
        expect(find.byType(PostCard), findsOneWidget);
        expect(find.text(_original.content), findsOneWidget);

        final notifications = <Map<String, Object>>[];
        void record() => notifications.add(fixture.surfaces());
        fixture.store.addListener(record);
        fixture.profile.addListener(record);
        fixture.favorites.addListener(record);
        fixture.search.addListener(record);

        // The full mutation DTO exists before DELETE, but its delivery is held.
        final lateDto = _mutationDto(mutation);
        final request = _start(fixture.store, mutation);
        final deletion = fixture.store.deletePost(_postId);
        expect(fixture.repository.calls, [
          'feed',
          'detail:$_postId',
          '${mutation.name}:$_postId',
          'deletePost:$_postId',
        ]);
        expect(notifications, isEmpty);
        expect(fixture.store.postById(_postId), same(_original));
        fixture.repository.deleteAck.complete();
        await deletion;
        await tester.pump();
        expect(fixture.surfaces(), _deletedSurfaces);
        expect(fixture.store.totalCount, 0);
        expect(find.byType(PostCard), findsNothing);
        expect(find.text('This post is no longer available.'), findsOneWidget);
        expect(notifications, isNotEmpty);
        expect(notifications, everyElement(equals(_deletedSurfaces)));

        final versions = fixture.store.captureVersions();
        final facetRequests = fixture.repository.languageRequests;
        notifications.clear();
        fixture.repository.mutation.complete(lateDto);
        expect(await request, same(lateDto));
        await tester.pump();

        // Controllers and the mounted detail retain their IDs without reload.
        expect(
          {
            ...fixture.surfaces(),
            'detailCards': find.byType(PostCard).evaluate().length,
          },
          {..._deletedSurfaces, 'detailCards': 0},
        );
        expect(find.text('This post is no longer available.'), findsOneWidget);
        expect(fixture.store.captureVersions(), versions);
        expect(fixture.store.totalCount, 0);
        expect(notifications, isEmpty);
        expect(fixture.repository.languageRequests, facetRequests);
        expect(fixture.social.calls, ['profile:1', 'favorites', 'search']);
        expect(fixture.repository.calls.where((c) => c.startsWith('detail:')), [
          'detail:$_postId',
        ]);
        await tester.pumpWidget(const SizedBox.shrink());
      },
    );

    test('${mutation.name} remains accepted after failed DELETE', () async {
      final fixture = _Fixture();
      addTearDown(fixture.dispose);
      await fixture.load();
      final lateDto = _mutationDto(mutation);
      final request = _start(fixture.store, mutation);
      final deletion = fixture.store.deletePost(_postId);
      const error = ApiException(
        statusCode: 500,
        title: 'Request failed',
        message: 'Delete failed.',
      );
      final failure = expectLater(deletion, throwsA(same(error)));
      final before = _storeState(fixture.store);
      final facetRequests = fixture.repository.languageRequests;
      fixture.repository.deleteAck.completeError(error);
      await failure;
      expect(_storeState(fixture.store), before);
      expect(fixture.repository.languageRequests, facetRequests);

      final notifiedPosts = <PostItem?>[];
      fixture.store.addListener(() {
        notifiedPosts.add(fixture.store.postById(_postId));
      });
      fixture.repository.mutation.complete(lateDto);
      expect(await request, same(lateDto));
      final accepted = fixture.store.postById(_postId)!;
      expect(accepted.content, lateDto.content);
      expect(accepted.isEdited, lateDto.isEdited);
      expect(accepted.isPrivate, lateDto.isPrivate);
      expect(accepted.language, lateDto.language);
      expect(accepted.isFavoritedByMe, _original.isFavoritedByMe);
      expect(fixture.profile.posts.single, same(accepted));
      expect(fixture.favorites.posts.single, same(accepted));
      expect(fixture.search.posts.single, same(accepted));
      expect(fixture.store.posts.single, same(accepted));
      expect(fixture.store.isDeleted(_postId), false);
      expect(fixture.store.totalCount, 1);
      expect(fixture.store.captureVersions()[_postId], 1);
      expect(notifiedPosts, isNotEmpty);
      expect(notifiedPosts, everyElement(same(accepted)));
      expect(
        fixture.repository.languageRequests,
        facetRequests + (mutation == _Mutation.updatePost ? 1 : 0),
      );
    });

    test(
      '${mutation.name} is accepted while DELETE is pending, then ACK wins',
      () async {
        final fixture = _Fixture();
        addTearDown(fixture.dispose);
        await fixture.load();
        final lateDto = _mutationDto(mutation);
        final request = _start(fixture.store, mutation);
        final deletion = fixture.store.deletePost(_postId);
        fixture.repository.mutation.complete(lateDto);
        await request;
        final accepted = fixture.store.postById(_postId)!;
        expect(accepted.content, lateDto.content);
        expect(accepted.isEdited, lateDto.isEdited);
        expect(accepted.isPrivate, lateDto.isPrivate);
        expect(accepted.language, lateDto.language);
        expect(accepted.isFavoritedByMe, _original.isFavoritedByMe);
        expect(fixture.store.isDeleted(_postId), false);
        expect(fixture.profile.posts.single, same(accepted));
        expect(fixture.favorites.posts.single, same(accepted));
        expect(fixture.search.posts.single, same(accepted));
        fixture.repository.deleteAck.complete();
        await deletion;
        expect(fixture.surfaces(), _deletedSurfaces);
        expect(fixture.store.totalCount, 0);
      },
    );

    for (final ackBeforeBoundary in [false, true]) {
      final timing = ackBeforeBoundary ? 'after' : 'before';
      test(
        '${mutation.name} reset $timing DELETE ACK fences old responses',
        () async {
          final fixture = _Fixture();
          addTearDown(fixture.dispose);
          await fixture.load();
          final lateDto = _mutationDto(mutation);
          final request = _start(fixture.store, mutation);
          final deletion = fixture.store.deletePost(_postId);
          if (ackBeforeBoundary) {
            fixture.repository.deleteAck.complete();
            await deletion;
            expect(fixture.surfaces(), _deletedSurfaces);
          }
          final oldSession = fixture.store.sessionGeneration;
          fixture.store.reset();
          final replacement = _original.copyWith(content: 'New session post');
          fixture.store.prependPost(replacement);
          await Future<void>.value();
          expect(fixture.store.sessionGeneration, oldSession + 1);
          expect(fixture.store.isDeleted(_postId), false);
          expect(fixture.store.postById(_postId), same(replacement));
          final before = _storeState(fixture.store);
          final facetRequests = fixture.repository.languageRequests;
          var notifications = 0;
          fixture.store.addListener(() => notifications++);
          fixture.repository.mutation.complete(lateDto);
          expect(await request, same(lateDto));
          if (!ackBeforeBoundary) fixture.repository.deleteAck.complete();
          await deletion;
          expect(_storeState(fixture.store), before);
          expect(fixture.store.postById(_postId), same(replacement));
          expect(fixture.profile.posts, isEmpty);
          expect(fixture.favorites.posts, isEmpty);
          expect(fixture.search.posts, isEmpty);
          expect(fixture.repository.languageRequests, facetRequests);
          expect(notifications, 0);
        },
      );

      test(
        '${mutation.name} dispose $timing DELETE ACK fences old responses',
        () async {
          final fixture = _Fixture();
          addTearDown(fixture.dispose);
          await fixture.load();
          final lateDto = _mutationDto(mutation);
          final request = _start(fixture.store, mutation);
          final deletion = fixture.store.deletePost(_postId);
          if (ackBeforeBoundary) {
            fixture.repository.deleteAck.complete();
            await deletion;
            expect(fixture.surfaces(), _deletedSurfaces);
          }
          fixture.disposeControllers();
          final before = _storeState(fixture.store);
          final facetRequests = fixture.repository.languageRequests;
          var notifications = 0;
          fixture.store.addListener(() => notifications++);
          fixture.disposeStore();
          fixture.repository.mutation.complete(lateDto);
          expect(await request, same(lateDto));
          if (!ackBeforeBoundary) fixture.repository.deleteAck.complete();
          await deletion;
          expect(_storeState(fixture.store), before);
          expect(fixture.repository.languageRequests, facetRequests);
          expect(notifications, 0);
        },
      );
    }
  }
}
