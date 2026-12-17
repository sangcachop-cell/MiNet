import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:image_picker/image_picker.dart';
import 'package:minet_mobile/core/config/app_config.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/network/api_exception.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/stories/models/story_models.dart';
import 'package:minet_mobile/features/stories/providers/stories_provider.dart';
import 'package:minet_mobile/features/stories/screens/story_viewer_screen.dart';
import 'package:minet_mobile/features/stories/services/stories_repository.dart';
import 'package:minet_mobile/features/stories/widgets/create_story_sheet.dart';
import 'package:minet_mobile/features/stories/widgets/stories_rail.dart';

final _now = DateTime(2026, 12, 6, 3);
final _png = base64Decode(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+aWQ0AAAAASUVORK5CYII=',
);

Map<String, dynamic> _json(int id, {int author = 1, bool owner = true}) => {
  'id': id,
  'imageUrl': '/images/stories/story-$id.png',
  'dateCreated': _now.subtract(Duration(minutes: id)).toIso8601String(),
  'expiresAt': _now.add(const Duration(hours: 23)).toIso8601String(),
  'isOwner': owner,
  'author': {'id': author, 'name': 'Author $author', 'profilePictureUrl': null},
};
StoryItem _story(int id, {int author = 1, bool owner = true}) =>
    StoryItem.fromJson(_json(id, author: author, owner: owner));
const _failure = ApiException(
  statusCode: 503,
  title: 'Unavailable',
  message: 'Stories are unavailable. Try again.',
);

class _Repository extends StoriesRepository {
  int epoch = 0;
  int reads = 0;
  int creates = 0;
  int deletes = 0;
  Future<List<StoryItem>> Function()? read;
  Future<StoryItem> Function()? create;
  Future<void> Function()? remove;
  _Repository()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));
  @override
  int get sessionEpoch => epoch;
  @override
  Future<List<StoryItem>> getStories() async {
    reads++;
    return await (read?.call() ?? Future.value([]));
  }

  @override
  Future<StoryItem> createStory({
    required List<int> bytes,
    required String fileName,
  }) async {
    creates++;
    return await (create?.call() ?? Future.value(_story(9)));
  }

  @override
  Future<void> deleteStory(int id) async {
    deletes++;
    await remove?.call();
  }
}

class _Adapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions, List<int>) reply;
  _Adapter(this.reply);
  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    final bytes = <int>[];
    if (requestStream != null) {
      await for (final part in requestStream) {
        bytes.addAll(part);
      }
    }
    return reply(options, bytes);
  }

  @override
  void close({bool force = false}) {}
}

ResponseBody _body(dynamic data, {int status = 200}) => ResponseBody.fromString(
  jsonEncode(data),
  status,
  headers: {
    Headers.contentTypeHeader: ['application/json'],
  },
);
StoriesProvider _provider(_Repository repo) =>
    StoriesProvider(repository: repo, now: () => _now)
      ..setSession(1, repo.epoch);

void main() {
  group('story parser and repository', () {
    test('parses DTO wall clock, ownership and safe relative media', () {
      final json = _json(1);
      json['dateCreated'] = '2026-12-06T02:10:30';
      json['expiresAt'] = '2026-12-07T02:10:30';
      json['imageUrl'] = 'images/stories/story-1.png';
      final story = StoryItem.fromJson(json);
      expect(story.dateCreated, DateTime(2026, 12, 6, 2, 10, 30));
      expect(
        story.expiresAt.difference(story.dateCreated),
        const Duration(hours: 24),
      );
      expect(story.imageUrl, '/images/stories/story-1.png');
      expect(story.isOwner, isTrue);
      expect(story.author.id, 1);
    });

    test('rejects external traversal malformed dates and IDs without leaking email', () {
      for (final url in [
        'https://evil.invalid/a.png',
        '//evil.invalid/a.png',
        '/images/stories/../a.png',
        '/images/stories/a.svg',
        '/images/stories/a.png?secret=x',
      ]) {
        expect(
          () => StoryItem.fromJson({..._json(1), 'imageUrl': url}),
          throwsFormatException,
        );
      }
      for (final extra in [
        {'id': 0},
        {'dateCreated': 'bad'},
        {'expiresAt': '2020-01-01'},
        {'author': null},
      ]) {
        expect(
          () => StoryItem.fromJson({..._json(1), ...extra}),
          throwsFormatException,
        );
      }
      final author = StoryAuthor.fromJson({
        'id': 1,
        'name': 'secret@example.invalid',
        'profilePictureUrl': 'javascript:alert(1)',
      });
      expect(author.name, 'User');
      expect(author.profilePictureUrl, isNull);
    });

    test(
      'repository sends Bearer GET multipart image POST and DELETE contract',
      () async {
        final storage = MemoryTokenStorage();
        await storage.saveTokens(
          accessToken: 'test-user',
          refreshToken: 'test-refresh',
        );
        final methods = <String>[];
        final dio = Dio();
        dio.httpClientAdapter = _Adapter((options, bytes) async {
          expect(options.headers['Authorization'], 'Bearer test-user');
          methods.add('${options.method} ${options.path}');
          if (options.method == 'GET') return _body([_json(1)]);
          if (options.method == 'POST') {
            final wire = latin1.decode(bytes);
            expect(wire, contains('name="image"'));
            expect(wire, contains('filename="photo.png"'));
            expect(wire, contains('image/png'));
            expect(options.contentType, startsWith('multipart/form-data'));
            return _body(_json(2), status: 201);
          }
          return ResponseBody.fromString('', 204);
        });
        addTearDown(() => dio.close(force: true));
        final repo = StoriesRepository(
          apiClient: ApiClient(tokenStorage: storage, dio: dio),
        );
        expect((await repo.getStories()).single.id, 1);
        expect(
          (await repo.createStory(bytes: _png, fileName: 'photo.png')).id,
          2,
        );
        await repo.deleteStory(2);
        expect(methods, [
          'GET /api/stories',
          'POST /api/stories',
          'DELETE /api/stories/2',
        ]);
      },
    );

    test(
      'repository rejects empty oversized and unsupported images before HTTP',
      () async {
        final dio = Dio();
        var calls = 0;
        dio.httpClientAdapter = _Adapter((_, _) async {
          calls++;
          return _body(_json(1));
        });
        addTearDown(() => dio.close(force: true));
        final repo = StoriesRepository(
          apiClient: ApiClient(tokenStorage: MemoryTokenStorage(), dio: dio),
        );
        await expectLater(
          repo.createStory(bytes: [], fileName: 'a.png'),
          throwsA(isA<ApiException>()),
        );
        await expectLater(
          repo.createStory(
            bytes: Uint8List(AppConfig.maxUploadBytes + 1),
            fileName: 'a.png',
          ),
          throwsA(isA<ApiException>()),
        );
        await expectLater(
          repo.createStory(bytes: _png, fileName: 'a.svg'),
          throwsA(isA<ApiException>()),
        );
        expect(calls, 0);
      },
    );
  });

  group('story provider', () {
    test('load coalesces loading and error is retryable', () async {
      final repo = _Repository();
      final pending = Completer<List<StoryItem>>();
      repo.read = () => pending.future;
      final provider = _provider(repo);
      addTearDown(provider.dispose);
      final first = provider.load();
      await provider.load();
      expect(provider.isLoading, isTrue);
      expect(repo.reads, 1);
      pending.completeError(_failure);
      await first;
      expect(provider.isLoading, isFalse);
      expect(provider.hasLoaded, isFalse);
      expect(provider.errorMessage, _failure.message);
      repo.read = () async => [_story(2), _story(1)];
      await provider.load();
      expect(provider.items.map((s) => s.id), [1, 2]);
      expect(provider.errorMessage, isNull);
      expect(provider.hasLoaded, isTrue);
    });

    test(
      'GET create and DELETE are blocked without an active session',
      () async {
        final repo = _Repository();
        final provider = StoriesProvider(repository: repo);
        addTearDown(provider.dispose);
        await provider.load();
        expect(await provider.create(bytes: _png, fileName: 'a.png'), isFalse);
        expect(await provider.delete(_story(1)), isFalse);
        expect([repo.reads, repo.creates, repo.deletes], [0, 0, 0]);
      },
    );

    for (final sameUser in [false, true]) {
      test(
        'old GET cannot replace a new ${sameUser ? 'same-user' : 'other-user'} session',
        () async {
          final repo = _Repository();
          final old = Completer<List<StoryItem>>();
          final fresh = Completer<List<StoryItem>>();
          repo.read = () => old.future;
          final provider = _provider(repo);
          addTearDown(provider.dispose);
          final first = provider.load();
          repo.epoch++;
          provider.setSession(sameUser ? 1 : 2, repo.epoch);
          repo.read = () => fresh.future;
          final second = provider.load();
          old.completeError(_failure);
          await first;
          expect(provider.errorMessage, isNull);
          expect(provider.isLoading, isTrue);
          fresh.complete([_story(2)]);
          await second;
          expect(provider.items.single.id, 2);
        },
      );
    }

    test(
      'pending create cannot populate next session or clear its loading state',
      () async {
        final repo = _Repository();
        final held = Completer<StoryItem>();
        repo.create = () => held.future;
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        final old = provider.create(bytes: _png, fileName: 'a.png');
        expect(provider.isCreating, isTrue);
        repo.epoch++;
        provider.setSession(2, repo.epoch);
        held.complete(_story(1));
        expect(await old, isFalse);
        expect(provider.items, isEmpty);
        expect(provider.isCreating, isFalse);
      },
    );

    test(
      'pending delete cannot remove matching ID from next session',
      () async {
        final repo = _Repository()..read = () async => [_story(1)];
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await provider.load();
        final held = Completer<void>();
        repo.remove = () => held.future;
        final old = provider.delete(provider.items.single);
        repo.epoch++;
        provider.setSession(1, repo.epoch);
        await provider.load();
        held.complete();
        expect(await old, isFalse);
        expect(provider.items.single.id, 1);
      },
    );

    test(
      'create and delete survive immutable GET captured before mutations',
      () async {
        final repo = _Repository()..read = () async => [_story(1)];
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await provider.load();
        final old = Completer<List<StoryItem>>();
        repo.read = () => old.future;
        final loading = provider.load();
        expect(await provider.create(bytes: _png, fileName: 'a.png'), isTrue);
        expect(await provider.delete(_story(1)), isTrue);
        old.complete([_story(1)]);
        await loading;
        expect(provider.items.map((s) => s.id), [9]);
        repo.read = () async => [];
        await provider.load();
        expect(provider.items, isEmpty);
      },
    );

    test('delete enforces owner and busy guard and can retry error or missing story', () async {
      final repo = _Repository()..read = () async => [_story(1)];
      final provider = _provider(repo);
      addTearDown(provider.dispose);
      await provider.load();
      expect(await provider.delete(_story(2, author: 2)), isFalse);
      expect(await provider.delete(_story(2, owner: false)), isFalse);
      final pending = Completer<void>();
      repo.remove = () => pending.future;
      final first = provider.delete(provider.items.single);
      expect(await provider.delete(provider.items.single), isFalse);
      pending.completeError(_failure);
      await expectLater(first, throwsA(isA<ApiException>()));
      expect(provider.items.single.id, 1);
      expect(provider.isDeleting(1), isFalse);
      repo.remove = () async => throw const ApiException(
        statusCode: 404,
        title: 'Missing',
        message: 'Missing',
      );
      expect(await provider.delete(provider.items.single), isTrue);
      expect(provider.items, isEmpty);
      expect(repo.deletes, 2);
    });

    test(
      'epoch invalidation and expiry hide cached stories immediately',
      () async {
        final repo = _Repository()..read = () async => [_story(1)];
        var now = _now;
        final provider = StoriesProvider(repository: repo, now: () => now)
          ..setSession(1, 0);
        addTearDown(provider.dispose);
        await provider.load();
        expect(provider.items, hasLength(1));
        now = _now.add(const Duration(hours: 25));
        expect(provider.items, isEmpty);
        now = _now;
        repo.epoch++;
        expect(provider.items, isEmpty);
        expect(provider.find(1), isNull);
      },
    );

    test('late completion after dispose does not notify or throw', () async {
      final repo = _Repository();
      final pending = Completer<List<StoryItem>>();
      repo.read = () => pending.future;
      final provider = _provider(repo);
      final loading = provider.load();
      provider.dispose();
      pending.complete([_story(1)]);
      await loading;
    });
  });

  group('Stories UI', () {
    testWidgets('rail shows loading error retry create and view controls', (
      tester,
    ) async {
      final repo = _Repository();
      final pending = Completer<List<StoryItem>>();
      repo.read = () => pending.future;
      final provider = _provider(repo);
      addTearDown(provider.dispose);
      await tester.pumpWidget(
        MaterialApp(
          home: Scaffold(body: StoriesRail(provider: provider)),
        ),
      );
      await tester.pump();
      expect(find.byType(LinearProgressIndicator), findsOneWidget);
      pending.completeError(_failure);
      await tester.pumpAndSettle();
      expect(find.text(_failure.message), findsOneWidget);
      repo.read = () async => [_story(1)];
      await tester.tap(find.text('Retry stories'));
      await tester.pumpAndSettle();
      expect(find.byTooltip('Create story'), findsOneWidget);
      expect(find.byTooltip('View story by Author 1'), findsOneWidget);
      await tester.tap(find.byTooltip('View story by Author 1'));
      await tester.pumpAndSettle();
      expect(find.byType(StoryViewerScreen), findsOneWidget);
      expect(find.byTooltip('Delete story'), findsOneWidget);
      await tester.pumpWidget(const SizedBox.shrink());
    });

    testWidgets(
      'viewer hides delete for another author and clears on session change',
      (tester) async {
        final repo = _Repository()
          ..read = () async => [_story(1, author: 2, owner: false)];
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await provider.load();
        await tester.pumpWidget(
          MaterialApp(home: StoryViewerScreen(storyId: 1, provider: provider)),
        );
        await tester.pumpAndSettle();
        expect(find.byTooltip('Delete story'), findsNothing);
        repo.epoch++;
        provider.setSession(2, repo.epoch);
        await tester.pump();
        expect(find.text('This story is no longer available.'), findsOneWidget);
        expect(find.byType(Image), findsNothing);
        await tester.pumpWidget(const SizedBox.shrink());
      },
    );

    testWidgets(
      'create keeps selected image and error for retry then publishes',
      (tester) async {
        final repo = _Repository()..create = () async => throw _failure;
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await tester.pumpWidget(
          MaterialApp(
            home: Builder(
              builder: (context) => Scaffold(
                body: TextButton(
                  onPressed: () => showModalBottomSheet<bool>(
                    context: context,
                    isScrollControlled: true,
                    builder: (_) => CreateStorySheet(
                      provider: provider,
                      pickImage: () async =>
                          XFile.fromData(_png, name: 'story.png', path: 'story.png'),
                    ),
                  ),
                  child: const Text('Open create'),
                ),
              ),
            ),
          ),
        );
        await tester.tap(find.text('Open create'));
        await tester.pumpAndSettle();
        await tester.tap(find.text('Choose image'));
        await tester.pumpAndSettle();
        expect(find.text('Change image'), findsOneWidget);
        await tester.tap(find.text('Publish story'));
        await tester.pumpAndSettle();
        expect(find.text(_failure.message), findsOneWidget);
        expect(find.text('Change image'), findsOneWidget);
        repo.create = () async => _story(9);
        await tester.tap(find.text('Publish story'));
        await tester.pumpAndSettle();
        expect(find.byType(CreateStorySheet), findsNothing);
        expect(provider.items.single.id, 9);
      },
    );

    testWidgets(
      'late image picker cannot preview or publish in a new session',
      (tester) async {
        final repo = _Repository();
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        final picked = Completer<XFile?>();
        await tester.pumpWidget(
          MaterialApp(
            home: Scaffold(
              body: CreateStorySheet(
                provider: provider,
                pickImage: () => picked.future,
              ),
            ),
          ),
        );
        await tester.tap(find.text('Choose image'));
        await tester.pump();
        repo.epoch++;
        provider.setSession(2, repo.epoch);
        picked.complete(XFile.fromData(_png, name: 'story.png', path: 'story.png'));
        await tester.pumpAndSettle();
        expect(
          find.text('Your session changed. Reopen Stories to continue.'),
          findsOneWidget,
        );
        expect(find.byType(Image), findsNothing);
        expect(
          tester
              .widget<FilledButton>(
                find.widgetWithText(FilledButton, 'Publish story'),
              )
              .onPressed,
          isNull,
        );
        expect(repo.creates, 0);
      },
    );

    testWidgets(
      'delete error remains retryable and successful retry closes viewer',
      (tester) async {
        final repo = _Repository()..read = () async => [_story(1)];
        repo.remove = () async => throw _failure;
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await provider.load();
        await tester.pumpWidget(
          MaterialApp(
            home: Builder(
              builder: (context) => Scaffold(
                body: TextButton(
                  onPressed: () => Navigator.push(
                    context,
                    MaterialPageRoute<void>(
                      builder: (_) =>
                          StoryViewerScreen(storyId: 1, provider: provider),
                    ),
                  ),
                  child: const Text('Open viewer'),
                ),
              ),
            ),
          ),
        );
        await tester.tap(find.text('Open viewer'));
        await tester.pumpAndSettle();
        await tester.tap(find.byTooltip('Delete story'));
        await tester.pumpAndSettle();
        await tester.tap(find.widgetWithText(FilledButton, 'Delete'));
        await tester.pumpAndSettle();
        expect(find.text(_failure.message), findsOneWidget);
        expect(provider.items, hasLength(1));
        repo.remove = () async {};
        await tester.tap(find.byTooltip('Delete story'));
        await tester.pumpAndSettle();
        await tester.tap(find.widgetWithText(FilledButton, 'Delete'));
        await tester.pumpAndSettle();
        expect(find.byType(StoryViewerScreen), findsNothing);
        expect(provider.items, isEmpty);
      },
    );

    testWidgets(
      'viewer navigates next/previous across stories, scopes progress to author, and opens profile on tap',
      (tester) async {
        final repo = _Repository()
          ..read = () async => [
            _story(1, author: 1, owner: true),
            _story(2, author: 1, owner: true),
            _story(3, author: 2, owner: false),
          ];
        final provider = _provider(repo);
        addTearDown(provider.dispose);
        await provider.load();
        final tappedAuthors = <int>[];
        await tester.pumpWidget(
          MaterialApp(
            home: StoryViewerScreen(
              storyId: 1,
              provider: provider,
              onAuthorTap: (author) => tappedAuthors.add(author.id),
            ),
          ),
        );
        await tester.pumpAndSettle();

        // Author 1 has 2 stories -> progress bar & 1 / 2 counter are shown.
        expect(find.text('Author 1'), findsOneWidget);
        expect(find.text('1 / 2'), findsOneWidget);
        expect(find.byKey(const ValueKey('story-author-progress')), findsOneWidget);
        expect(find.byTooltip('Delete story'), findsOneWidget);

        await tester.tap(find.byKey(const ValueKey('story-author-profile-link')));
        await tester.pump();
        expect(tappedAuthors, [1]);

        await tester.tap(find.byTooltip('Next story'));
        await tester.pumpAndSettle();
        expect(find.text('Author 1'), findsOneWidget);
        expect(find.text('2 / 2'), findsOneWidget);

        // Author 2 has only 1 story -> progress bar & counter are hidden.
        await tester.tap(find.byTooltip('Next story'));
        await tester.pumpAndSettle();
        expect(find.text('Author 2'), findsOneWidget);
        expect(find.byKey(const ValueKey('story-author-progress')), findsNothing);
        expect(find.text('1 / 1'), findsNothing);
        expect(find.byTooltip('Delete story'), findsNothing);

        await tester.tap(find.byKey(const ValueKey('story-author-profile-link')));
        await tester.pump();
        expect(tappedAuthors, [1, 2]);

        await tester.tap(find.byTooltip('Previous story'));
        await tester.pumpAndSettle();
        expect(find.text('Author 1'), findsOneWidget);
        expect(find.text('2 / 2'), findsOneWidget);
        await tester.pumpWidget(const SizedBox.shrink());
      },
    );
  });
}
