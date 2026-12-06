import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';
import 'package:minet_mobile/features/explore/models/explore_models.dart';
import 'package:minet_mobile/features/explore/providers/explore_provider.dart';
import 'package:minet_mobile/features/explore/services/explore_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';
import 'package:minet_mobile/features/social/models/social_models.dart';
import 'package:minet_mobile/features/social/providers/post_collection_controller.dart';
import 'package:minet_mobile/features/social/providers/social_provider.dart';
import 'package:minet_mobile/features/social/screens/search_screen.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';

class _OfflineSignalR extends SignalRService {
  final notifEvents = StreamController<Map<String, dynamic>>.broadcast(
    sync: true,
  );
  final unreadCounts = StreamController<int>.broadcast(sync: true);

  _OfflineSignalR() : super(tokenStorage: MemoryTokenStorage());

  @override
  bool get isChatConnected => false;

  @override
  ChatConnectionStatus get chatStatus => ChatConnectionStatus.offline;

  @override
  Stream<Map<String, dynamic>> get onNotificationEvent => notifEvents.stream;

  @override
  Stream<int> get onUnreadNotificationCount => unreadCounts.stream;

  @override
  Future<void> joinConversation(int conversationId) async {
    throw StateError('Chat connection is not connected.');
  }

  @override
  Future<void> leaveConversation(int conversationId) async {}

  @override
  Future<void> setActiveConversation(int id, bool active) async {}

  @override
  Future<void> dispose() async {
    await notifEvents.close();
    await unreadCounts.close();
    await super.dispose();
  }
}

class _FakeChatRepo extends ChatRepository {
  _FakeChatRepo() : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));

  @override
  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async {
    return PagedMessages(
      items: [
        ChatMessage(
          id: 10,
          conversationId: conversationId,
          senderId: 2,
          senderName: 'Alice',
          content: 'Historical message while offline',
          type: ChatMessageType.text,
        ),
      ],
      skip: 0,
      take: 50,
      totalCount: 1,
      hasMore: false,
      latestMessageId: 10,
      nextAfterId: 10,
    );
  }
}

class _FakeSocialRepo extends SocialRepository {
  int friendsLoadCount = 0;
  int notificationsLoadCount = 0;

  _FakeSocialRepo()
    : super(
        apiClient: ApiClient(tokenStorage: MemoryTokenStorage()),
        tokenStorage: MemoryTokenStorage(),
      );

  @override
  Future<NotificationsResponse> getNotifications({
    int skip = 0,
    int take = 20,
  }) async {
    notificationsLoadCount++;
    return const NotificationsResponse(
      items: [],
      unreadCount: 1,
      totalCount: 0,
      skip: 0,
      take: 20,
      hasMore: false,
    );
  }

  @override
  Future<List<FriendItem>> getFriends() async {
    friendsLoadCount++;
    return const [];
  }

  @override
  Future<List<SuggestedFriend>> getSuggestions() async => const [];

  @override
  Future<FriendsRequestsOverview> getFriendRequests() async =>
      const FriendsRequestsOverview();
}

class _FakeFeedRepo extends FeedRepository {
  _FakeFeedRepo()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));

  @override
  Future<PostItem> createPostJson({
    required String content,
    String? imageUrl,
  }) async => PostItem(
    id: 99,
    content: content,
    author: const PostAuthor(id: 7, name: 'Dev'),
    dateCreated: DateTime(2026, 12, 6, 12),
    isOwner: true,
  );
}

class _FakeExploreRepo extends ExploreRepository {
  DateTime? lastFrom;
  DateTime? lastTo;

  _FakeExploreRepo()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));

  @override
  Future<ExploreResponse> getExplore({
    DateTime? from,
    DateTime? to,
    String? language,
    String sort = 'stars',
    int limit = 20,
  }) async {
    lastFrom = from;
    lastTo = to;
    return ExploreResponse(
      items: const [],
      from: DateTime(2026, 11, 1),
      to: DateTime(2026, 11, 15),
      sort: 'stars',
      totalCount: 0,
      candidatePool: 0,
      fromCache: false,
      rateLimited: false,
    );
  }
}

void main() {
  test(
    'BUG-01: openConversation loads HTTP message history even when SignalR is offline',
    () async {
      final signals = _OfflineSignalR();
      final repo = _FakeChatRepo();
      final provider = ChatProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });

      await provider.openConversation(42);

      expect(provider.messagesFor(42), hasLength(1));
      expect(
        provider.messagesFor(42).first.content,
        'Historical message while offline',
      );
      expect(provider.roomError(42), isNull);
    },
  );

  test(
    'BUG-02: SocialProvider refreshes friends overview on friend notification event',
    () async {
      final signals = _OfflineSignalR();
      final repo = _FakeSocialRepo();
      final provider = SocialProvider(repository: repo, signalR: signals);
      addTearDown(() async {
        provider.dispose();
        await signals.dispose();
      });

      signals.notifEvents.add({
        'unreadCount': 1,
        'type': 'FriendRequest',
        'postId': null,
      });
      await Future<void>.delayed(Duration.zero);

      expect(repo.notificationsLoadCount, greaterThanOrEqualTo(1));
      expect(repo.friendsLoadCount, greaterThanOrEqualTo(1));
    },
  );

  test(
    'BUG-02: PostCollectionController.effectiveCount reflects newly created posts immediately',
    () async {
      final feed = FeedProvider(repository: _FakeFeedRepo());
      final controller = PostCollectionController(
        store: feed,
        userId: 7,
        fetch: (_) async => const PagedPosts(
          items: [],
          totalCount: 0,
          skip: 0,
          take: 20,
          hasMore: false,
        ),
      );
      addTearDown(() {
        controller.dispose();
        feed.dispose();
      });

      await controller.load();
      expect(controller.effectiveCount, 0);

      await feed.createPost(content: 'Hello #flutter');
      expect(controller.effectiveCount, 1);
    },
  );

  test('BUG-05: SearchScreen normalizes hashtags without double ##', () {
    expect(SearchScreen.normalizeHashtagQuery('flutter'), '#flutter');
    expect(SearchScreen.normalizeHashtagQuery('#flutter'), '#flutter');
    expect(SearchScreen.normalizeHashtagQuery('##flutter'), '#flutter');
    expect(SearchScreen.normalizeHashtagQuery('  ###dart  '), '#dart');
    expect(SearchScreen.normalizeHashtagQuery('###'), '');
  });

  test(
    'FEAT-04: ExploreProvider custom date range forwards exact dates and resets on preset',
    () async {
      final repo = _FakeExploreRepo();
      final provider = ExploreProvider(repository: repo);
      addTearDown(provider.dispose);

      final from = DateTime(2026, 11, 1);
      final to = DateTime(2026, 11, 15);
      await provider.setCustomDateRange(from, to);

      expect(provider.hasCustomRange, isTrue);
      expect(repo.lastFrom, from);
      expect(repo.lastTo, to);

      await provider.setRangeDays(7);
      expect(provider.hasCustomRange, isFalse);
      expect(provider.rangeDays, 7);
    },
  );
}
