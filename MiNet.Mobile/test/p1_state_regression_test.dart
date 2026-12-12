import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';
import 'package:minet_mobile/features/social/models/parity_models.dart';
import 'package:minet_mobile/features/social/models/social_models.dart';
import 'package:minet_mobile/features/social/providers/search_controller.dart';
import 'package:minet_mobile/features/social/providers/social_provider.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';

ApiClient _client() => ApiClient(tokenStorage: MemoryTokenStorage());
PostItem _post(int id, {String? language}) => PostItem(
  id: id,
  content: 'Post $id',
  language: language,
  author: const PostAuthor(id: 1, name: 'Member'),
);
PagedPosts _posts(
  List<PostItem> items, {
  int skip = 0,
  int take = 20,
  bool more = false,
}) => PagedPosts(
  items: items,
  skip: skip,
  take: take,
  totalCount: more ? 100 : items.length,
  hasMore: more,
);
NotificationItem _notification(int id, {bool read = false}) => NotificationItem(
  id: id,
  message: 'Activity $id',
  isRead: read,
  type: 'Like',
);

class _Signals extends SignalRService {
  final unread = StreamController<int>.broadcast(sync: true);
  final removed = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  _Signals() : super(tokenStorage: MemoryTokenStorage());
  @override
  Stream<int> get onUnreadNotificationCount => unread.stream;
  @override
  Stream<Map<String, dynamic>> get onConversationRemoved => removed.stream;
  @override
  Future<void> dispose() async {
    await unread.close();
    await removed.close();
    await super.dispose();
  }
}

class _Feed extends FeedRepository {
  Future<PagedPosts> Function() fetch = () async => _posts([]);
  _Feed() : super(apiClient: _client());
  @override
  Future<PagedPosts> getFeed({String? language, int skip = 0, int take = 20}) =>
      fetch();
  @override
  Future<List<FeedLanguageFacet>> getFeedLanguages() async => [];
}

class _Social extends SocialRepository {
  Future<NotificationsResponse> Function(int skip) fetch = (_) async =>
      const NotificationsResponse(unreadCount: 0);
  Future<int> Function() readAll = () async => 0;
  Future<MarkNotificationReadResult> Function(int id) readOne = (id) async =>
      MarkNotificationReadResult(notificationId: id, unreadCount: 0);
  Future<SearchResponse> Function(int skip) searchPage = (_) async =>
      SearchResponse(
        query: '',
        posts: _posts([]),
        users: const SearchUserPage(),
      );
  final skips = <int>[];
  _Social()
    : super(apiClient: _client(), tokenStorage: MemoryTokenStorage());
  @override
  Future<NotificationsResponse> getNotifications({
    int skip = 0,
    int take = 20,
  }) {
    skips.add(skip);
    return fetch(skip);
  }

  @override
  Future<int> markAllNotificationsRead() => readAll();
  @override
  Future<MarkNotificationReadResult> markNotificationRead(int id) =>
      readOne(id);
  @override
  Future<SearchResponse> search({
    String query = '',
    String? hashtag,
    String type = 'all',
    int skip = 0,
    int take = 20,
  }) => searchPage(skip);
}

class _Chat extends ChatRepository {
  Future<PagedConversations> Function() fetch = () async =>
      const PagedConversations(
        items: [],
        totalCount: 0,
        totalUnreadCount: 0,
        hasMore: false,
      );
  _Chat() : super(apiClient: _client());
  @override
  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) => fetch();
}

Future<void> _settleAsync() => Future<void>.delayed(Duration.zero);

void main() {
  for (final readAll in [false, true]) {
    test(
      'Live unread survives ${readAll ? "read-all" : "single-read"} response while follow-up GET waits',
      () async {
        final repo = _Social();
        final signals = _Signals();
        final provider = SocialProvider(repository: repo, signalR: signals);
        addTearDown(() async {
          provider.dispose();
          await signals.dispose();
        });
        repo.fetch = (_) async =>
            NotificationsResponse(unreadCount: 1, items: [_notification(1)]);
        await provider.loadNotifications();
        final read = Completer<int>();
        final followUp = Completer<NotificationsResponse>();
        repo.fetch = (_) => followUp.future;
        repo.readAll = () => read.future;
        repo.readOne = (id) async => MarkNotificationReadResult(
          notificationId: id,
          unreadCount: await read.future,
        );
        final operation = readAll
            ? provider.markAllNotificationsRead()
            : provider.markNotificationRead(1);
        signals.unread.add(7);
        read.complete(0);
        await operation;
        expect(provider.unreadCount, 7);
        expect(provider.notifications.single.isRead, true);
        expect(repo.skips, [0, 0]);
        followUp.complete(
          NotificationsResponse(
            unreadCount: 7,
            items: [_notification(2), _notification(1, read: true)],
          ),
        );
        await _settleAsync();
        expect(provider.unreadCount, 7);
        expect(provider.notifications.first.isRead, false);
      },
    );
  }

  test(
    'Feed keeps a post created while refresh is waiting, respecting language',
    () async {
      final repo = _Feed();
      final store = FeedProvider(repository: repo);
      addTearDown(store.dispose);
      final pending = Completer<PagedPosts>();
      repo.fetch = () => pending.future;
      final refresh = store.loadInitial(language: 'csharp');
      store.prependPost(_post(2, language: 'csharp'));
      store.prependPost(_post(3, language: 'dart'));
      pending.complete(_posts([_post(1, language: 'csharp')]));
      await refresh;
      expect(store.posts.map((p) => p.id), [2, 1]);
      expect(store.knownPosts.map((p) => p.id), contains(3));
    },
  );

  test('Read-all overtakes stale silent refresh and keeps a new unread notification', () async {
    final repo = _Social();
    final signals = _Signals();
    final provider = SocialProvider(repository: repo, signalR: signals);
    addTearDown(() async {
      provider.dispose();
      await signals.dispose();
    });
    repo.fetch = (_) async =>
        NotificationsResponse(unreadCount: 1, items: [_notification(1)]);
    await provider.loadNotifications();
    final obsolete = Completer<NotificationsResponse>();
    repo.fetch = (_) => obsolete.future;
    final refresh = provider.loadNotifications(silent: true);
    repo.readAll = () async => 1;
    await provider.markAllNotificationsRead();
    repo.fetch = (_) async => NotificationsResponse(
      unreadCount: 1,
      items: [_notification(2), _notification(1, read: true)],
    );
    obsolete.complete(
      NotificationsResponse(unreadCount: 5, items: [_notification(1)]),
    );
    await refresh;
    await _settleAsync();
    expect(provider.unreadCount, 1);
    expect(provider.notifications.first.id, 2);
    expect(provider.notifications.first.isRead, false);
    expect(provider.notifications.last.isRead, true);
    expect(provider.isLoadingNotifications, false);
    expect(provider.isBusy('read_all'), false);
    expect(repo.skips, [0, 0, 0]);
  });

  test('Unread events during fetch coalesce another refresh instead of restoring stale count', () async {
    final repo = _Social();
    final signals = _Signals();
    final provider = SocialProvider(repository: repo, signalR: signals);
    addTearDown(() async {
      provider.dispose();
      await signals.dispose();
    });
    final obsolete = Completer<NotificationsResponse>();
    repo.fetch = (_) => obsolete.future;
    final request = provider.loadNotifications();
    signals.unread.add(4);
    signals.unread.add(5);
    repo.fetch = (_) async =>
        NotificationsResponse(unreadCount: 5, items: [_notification(5)]);
    obsolete.complete(const NotificationsResponse(unreadCount: 1));
    await request;
    await _settleAsync();
    expect(provider.unreadCount, 5);
    expect(provider.notifications.single.id, 5);
    expect(repo.skips, [0, 0]);
  });

  test(
    'Reset rejects a pending read-all response from the previous account',
    () async {
      final repo = _Social();
      final signals = _Signals();
      final provider = SocialProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });
      final pending = Completer<int>();
      repo.readAll = () => pending.future;
      final operation = provider.markAllNotificationsRead();
      provider.reset();
      pending.complete(10);
      await operation;
      expect(provider.unreadCount, 0);
      expect(provider.notifications, isEmpty);
      expect(repo.skips, isEmpty);
    },
  );

  test('Chat removal wins over an in-flight page and uses aggregate unread outside loaded page', () async {
    final repo = _Chat();
    final signals = _Signals();
    final provider = ChatProvider(repository: repo, signalR: signals);
    addTearDown(() async {
      provider.dispose();
      await signals.dispose();
    });
    repo.fetch = () async => const PagedConversations(
      items: [ConversationSummary(id: 1, isGroup: true, unreadCount: 3)],
      totalCount: 40,
      totalUnreadCount: 100,
      hasMore: true,
    );
    await provider.loadConversations();
    final obsolete = Completer<PagedConversations>();
    repo.fetch = () => obsolete.future;
    final request = provider.loadConversations();
    signals.removed.add({'conversationId': 44, 'totalUnreadCount': 7});
    obsolete.complete(
      const PagedConversations(
        items: [ConversationSummary(id: 44, isGroup: true, unreadCount: 93)],
        totalCount: 40,
        totalUnreadCount: 100,
        hasMore: true,
      ),
    );
    await request;
    expect(provider.conversationById(44), isNull);
    expect(provider.totalUnreadCount, 7);
  });

  test(
    'Search follows server page size and discards results after session reset',
    () async {
      final repo = _Social();
      final store = FeedProvider(repository: _Feed());
      final controller = MiNetSearchController(repository: repo, store: store);
      addTearDown(() {
        controller.dispose();
        store.dispose();
      });
      final skips = <int>[];
      repo.searchPage = (skip) async {
        skips.add(skip);
        return SearchResponse(
          query: 'post',
          posts: _posts([_post(skip + 1)], skip: skip, take: 5, more: true),
          users: const SearchUserPage(),
        );
      };
      await controller.search('post');
      await controller.loadMore();
      expect(skips, [0, 5]);
      final pending = Completer<SearchResponse>();
      repo.searchPage = (_) => pending.future;
      final request = controller.loadMore();
      store.reset();
      pending.complete(
        SearchResponse.fromJson({
          'query': 'post',
          'users': {
            'items': [
              {'id': 9, 'name': 'Old account result'},
            ],
          },
        }),
      );
      await request;
      expect(controller.posts, isEmpty);
      expect(controller.users, isEmpty);
      expect(controller.loading, false);
      expect(controller.hasMore, false);
    },
  );
}
