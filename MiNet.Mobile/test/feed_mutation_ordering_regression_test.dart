import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';

const _original = PostItem(
  id: 41,
  content: 'Original post',
  isOwner: true,
  author: PostAuthor(id: 7, name: 'Owner'),
);

enum _Mutation { update, visibility }

Future<PostItem> _mutate(FeedProvider store, _Mutation mutation, {int? id}) =>
    mutation == _Mutation.update
    ? store.updatePost(id ?? _original.id, 'Edited post')
    : store.toggleVisibility(id ?? _original.id);

class _HeldFeed extends FeedRepository {
  final responses = <Completer<PostItem>>[];
  final secondStarted = Completer<void>();
  int deleteAcks = 0;

  _HeldFeed() : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));

  Future<PostItem> _hold() {
    final response = Completer<PostItem>();
    responses.add(response);
    if (responses.length == 2) secondStarted.complete();
    return response.future;
  }

  @override
  Future<PostItem> updatePost(int postId, String content) => _hold();

  @override
  Future<PostItem> toggleVisibility(int postId) => _hold();

  @override
  Future<ToggleResult> toggleLike(int postId) async =>
      const ToggleResult(isActive: true, count: 1);

  @override
  Future<ToggleResult> toggleFavorite(int postId) async =>
      const ToggleResult(isActive: true, count: 1);

  @override
  Future<PostComment> addComment(int postId, String content) async => PostComment(
    id: 81,
    content: content,
    author: _original.author,
  );

  @override
  Future<void> deletePost(int postId) async {
    deleteAcks++;
  }

  @override
  Future<List<FeedLanguageFacet>> getFeedLanguages() async => [];
}

void main() {
  for (final mutation in _Mutation.values) {
    test('${mutation.name} requests serialize server writes for the same field', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final firstDto = mutation == _Mutation.update
          ? _original.copyWith(content: 'First edit', isEdited: true)
          : _original.copyWith(isPrivate: true);
      final first = _mutate(store, mutation);
      final second = _mutate(store, mutation);
      // Do not guess server commit order from locally issued request IDs.
      expect(repo.responses, hasLength(1));
      repo.responses[0].complete(firstDto);
      await first;
      await repo.secondStarted.future;
      final secondDto = firstDto.copyWith(
        content: mutation == _Mutation.update ? 'Second edit' : firstDto.content,
        isPrivate: false,
      );
      repo.responses[1].complete(secondDto);
      await second;
      final accepted = store.postById(_original.id)!;
      expect(accepted.content, secondDto.content);
      expect(accepted.isPrivate, secondDto.isPrivate);
      // Once settled, a subsequent call starts immediately; no sticky queue.
      final third = _mutate(store, mutation);
      expect(repo.responses, hasLength(3));
      repo.responses[2].complete(secondDto);
      await third;
    });

    test('${mutation.name} queue continues after a failed predecessor', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final first = _mutate(store, mutation);
      final failure = expectLater(first, throwsStateError);
      final second = _mutate(store, mutation);
      expect(repo.responses, hasLength(1));
      repo.responses[0].completeError(StateError('Server rejected the first write'));
      await failure;
      await repo.secondStarted.future;
      repo.responses[1].complete(_original);
      await second;
      expect(store.postById(_original.id), isNotNull);
    });

    for (final boundary in ['reset', 'delete', 'dispose']) {
      test('${mutation.name} queued write is cancelled after $boundary', () async {
        final repo = _HeldFeed();
        final store = FeedProvider(repository: repo);
        if (boundary != 'dispose') addTearDown(store.dispose);
        store.cachePosts([_original]);
        final first = _mutate(store, mutation);
        final queued = _mutate(store, mutation);
        final cancellation = expectLater(queued, throwsStateError);
        expect(repo.responses, hasLength(1));
        if (boundary == 'reset') {
          store.reset();
        } else if (boundary == 'delete') {
          await store.deletePost(_original.id);
          expect(repo.deleteAcks, 1);
        } else {
          store.dispose();
        }
        repo.responses[0].complete(_original);
        await first;
        await cancellation;
        expect(repo.responses, hasLength(1));
        if (boundary != 'dispose') {
          expect(store.postById(_original.id), isNull);
          expect(store.isDeleted(_original.id), boundary == 'delete');
        }
      });
    }

    test('${mutation.name} new-session queue does not wait for or reuse the old queue', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final old = _mutate(store, mutation);
      final oldQueued = _mutate(store, mutation);
      final cancellation = expectLater(oldQueued, throwsStateError);
      store.reset();
      final newPost = _original.copyWith(content: 'New session');
      store.cachePosts([newPost]);
      final current = _mutate(store, mutation);
      expect(repo.responses, hasLength(2));
      repo.responses[0].complete(_original);
      await old;
      await cancellation;
      expect(store.postById(_original.id), same(newPost));
      final currentQueued = _mutate(store, mutation);
      // The old finally must not remove the new session's in-flight queue.
      expect(repo.responses, hasLength(2));
      repo.responses[1].complete(newPost);
      await current;
      // Awaiting current lets the next queued write start at the same barrier.
      await Future<void>.delayed(Duration.zero);
      expect(repo.responses, hasLength(3));
      repo.responses[2].complete(newPost);
      await currentQueued;
    });

    test('${mutation.name} writes to separate posts do not block each other', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final first = _mutate(store, mutation);
      final other = _mutate(store, mutation, id: 42);
      expect(repo.responses, hasLength(2));
      repo.responses[1].complete(_original.copyWith(id: 42));
      await other;
      repo.responses[0].complete(_original);
      await first;
      expect(store.knownPosts.map((p) => p.id), containsAll([41, 42]));
    });
  }

  for (final updateFirst in [true, false]) {
    test('cross-field DTOs preserve both ACKs, ${updateFirst ? 'update' : 'visibility'} completes first', () async {
      final repo = _HeldFeed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      store.cachePosts([_original]);
      final edited = _original.copyWith(
        content: 'Edited post',
        isEdited: true,
        dateUpdate: DateTime(2026, 12, 6, 8, 1),
        language: 'dart',
        languageLabel: 'Dart',
      );
      final private = _original.copyWith(isPrivate: true);
      final update = store.updatePost(_original.id, edited.content);
      final visibility = store.toggleVisibility(_original.id);
      expect(repo.responses, hasLength(2));
      if (updateFirst) {
        repo.responses[0].complete(edited);
        await update;
        repo.responses[1].complete(private);
        await visibility;
      } else {
        repo.responses[1].complete(private);
        await visibility;
        repo.responses[0].complete(edited);
        await update;
      }
      final accepted = store.postById(_original.id)!;
      expect(accepted.content, edited.content);
      expect(accepted.isPrivate, isTrue);
      expect(accepted.isEdited, isTrue);
      expect(accepted.dateUpdate, edited.dateUpdate);
      expect(accepted.language, 'dart');
      expect(accepted.languageLabel, 'Dart');
    });
  }

  test('full mutation DTOs do not roll back newer likes, favorites, comments or author', () async {
    final repo = _HeldFeed();
    final store = FeedProvider(repository: repo);
    addTearDown(store.dispose);
    store.cachePosts([_original]);
    final update = store.updatePost(_original.id, 'Edited post');
    final visibility = store.toggleVisibility(_original.id);
    await store.toggleLike(_original.id);
    await store.toggleFavorite(_original.id);
    final comment = await store.addComment(_original.id, 'Accepted comment');
    const author = PostAuthor(id: 7, name: 'Renamed owner');
    store.updateAuthor(author);
    repo.responses[0].complete(_original.copyWith(content: 'Edited post'));
    await update;
    repo.responses[1].complete(_original.copyWith(isPrivate: true));
    await visibility;
    final accepted = store.postById(_original.id)!;
    expect(accepted.content, 'Edited post');
    expect(accepted.isPrivate, isTrue);
    expect(accepted.isLikedByMe, isTrue);
    expect(accepted.likesCount, 1);
    expect(accepted.isFavoritedByMe, isTrue);
    expect(accepted.favoritesCount, 1);
    expect(accepted.commentsCount, 1);
    expect(accepted.comments.single.id, comment.id);
    expect(accepted.comments.single.author.name, author.name);
    expect(accepted.author.name, author.name);
  });

  test('content update can clear stale language and its label', () async {
    final repo = _HeldFeed();
    final store = FeedProvider(repository: repo);
    addTearDown(store.dispose);
    store.cachePosts([_original.copyWith(language: 'dart', languageLabel: 'Dart')]);
    final update = store.updatePost(_original.id, 'No code fence');
    repo.responses[0].complete(_original.copyWith(content: 'No code fence'));
    await update;
    expect(store.postById(_original.id)?.language, isNull);
    expect(store.postById(_original.id)?.languageLabel, isNull);
  });
}
