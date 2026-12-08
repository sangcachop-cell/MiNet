import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/network/api_exception.dart';
import '../../core/realtime/push_notification_service.dart';
import '../../core/theme/app_theme.dart';
import '../auth/providers/auth_provider.dart';
import '../calls/call_controller.dart';
import '../chat/models/chat_models.dart';
import '../chat/providers/chat_provider.dart';
import '../chat/screens/chat_room_screen.dart';
import '../chat/screens/conversations_screen.dart';
import '../explore/providers/explore_provider.dart';
import '../explore/screens/explore_screen.dart';
import '../feed/models/post_models.dart';
import '../feed/providers/feed_provider.dart';
import '../feed/screens/feed_screen.dart';
import '../feed/screens/post_detail_screen.dart';
import '../social/models/social_models.dart';
import '../social/providers/social_provider.dart';
import '../social/screens/edit_profile_screen.dart';
import '../social/screens/favorites_screen.dart';
import '../social/screens/friends_screen.dart';
import '../social/screens/notifications_screen.dart';
import '../social/screens/profile_screen.dart';
import '../social/screens/search_screen.dart';
import '../social/screens/user_profile_screen.dart';

class MainShellScreen extends StatefulWidget {
  const MainShellScreen({super.key});

  @override
  State<MainShellScreen> createState() => _MainShellScreenState();
}

class _MainShellScreenState extends State<MainShellScreen> {
  int _selectedIndex = 0;
  int? _bootstrappedUserId;
  StreamSubscription<PushNotificationPayload>? _pushOpenSub;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _bootstrapUserDataIfNeeded();
      _bindPushNavigation();
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final user = context.watch<AuthProvider>().currentUser;
    if (user != null && user.id > 0 && _bootstrappedUserId != user.id) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        _bootstrapUserDataIfNeeded();
      });
    }
  }

  @override
  void dispose() {
    unawaited(_pushOpenSub?.cancel());
    super.dispose();
  }

  void _bindPushNavigation() {
    if (!mounted || _pushOpenSub != null) return;
    final pushService = context.read<PushNotificationService>();
    final pending = pushService.consumePendingOpenedNotification();
    if (pending != null) {
      _handlePushPayloadTap(pending);
    }
    _pushOpenSub = pushService.onNotificationOpened.listen((payload) {
      if (!mounted) return;
      _handlePushPayloadTap(payload);
    });
  }

  void _handlePushPayloadTap(PushNotificationPayload payload) {
    final isAdmin = context.read<AuthProvider>().currentUser?.isAdmin ?? false;
    final notificationId = payload.notificationId;
    if (notificationId != null && !isAdmin) {
      unawaited(
        context
            .read<SocialProvider>()
            .markNotificationRead(notificationId)
            .catchError((_) {}),
      );
    }

    if (isAdmin) return;

    if (payload.type == 'FriendRequest') {
      Navigator.of(context).popUntil((route) => route.isFirst);
      _openFriendsScreen(showRequests: true);
      return;
    }
    if (payload.type == 'FriendRequestApproved') {
      Navigator.of(context).popUntil((route) => route.isFirst);
      _openFriendsScreen();
      return;
    }
    if (payload.conversationId != null) {
      unawaited(_openConversation(payload.conversationId!));
      return;
    }
    if (payload.postId != null) {
      _openPostDetail(payload.postId!);
      return;
    }
    if (payload.type == 'WeeklyDigest') {
      Navigator.of(context).popUntil((route) => route.isFirst);
      setState(() => _selectedIndex = 1);
      return;
    }
    if (payload.type == 'Like' ||
        payload.type == 'Comment' ||
        payload.type == 'Favorite') {
      Navigator.of(context).popUntil((route) => route.isFirst);
      setState(() => _selectedIndex = 0);
      final feed = context.read<FeedProvider>();
      if (!feed.isLoading) unawaited(feed.loadInitial());
      return;
    }

    Navigator.of(context).popUntil((route) => route.isFirst);
    setState(() => _selectedIndex = 3);
    unawaited(context.read<SocialProvider>().loadNotifications(silent: true));
  }

  void _openPostDetail(int postId) {
    Navigator.of(context).popUntil((route) => route.isFirst);
    setState(() => _selectedIndex = 0);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      Navigator.of(context).push<void>(
        MaterialPageRoute<void>(
          builder: (_) => PostDetailScreen(postId: postId),
        ),
      );
    });
  }

  Future<void> _openConversation(int conversationId) async {
    Navigator.of(context).popUntil((route) => route.isFirst);
    setState(() => _selectedIndex = 2);
    try {
      final conversation = await context.read<ChatProvider>().getConversation(
        conversationId,
      );
      if (!mounted || conversation == null) return;
      final currentUserId = context.read<AuthProvider>().currentUser?.id;
      if (currentUserId == null) return;
      await Navigator.of(context).push<void>(
        MaterialPageRoute<void>(
          builder: (_) => ChatRoomScreen(
            conversation: conversation,
            currentUserId: currentUserId,
            onUserTap: _openPublicProfile,
          ),
        ),
      );
    } on ApiException catch (e) {
      if (mounted) _showSnack(e.message);
    } catch (_) {
      if (mounted) _showSnack('Could not open this conversation.');
    }
  }

  void _bootstrapUserDataIfNeeded() {
    if (!mounted) return;
    final user = context.read<AuthProvider>().currentUser;
    if (user == null || user.id <= 0 || _bootstrappedUserId == user.id) return;
    _bootstrappedUserId = user.id;

    // Feed and social endpoints require the standard User role.
    if (user.isAdmin) return;

    // Explore lazy-loads when tab 1 becomes active (preserving GitHub search
    // quota). Conversations, Notifications (unread badge), and Profile screens
    // trigger their own initial loads when mounted inside IndexedStack.
    final feed = context.read<FeedProvider>();
    final social = context.read<SocialProvider>();

    if (!feed.hasLoaded && !feed.isLoading) {
      unawaited(feed.loadInitial());
    }
    if (!social.isLoadingFriends && social.friends.isEmpty) {
      unawaited(social.loadFriendsOverview());
    }
  }

  void _showSnack(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(content: Text(message), duration: const Duration(seconds: 2)),
      );
  }

  Future<void> _startPrivateChatWithUser(int targetUserId) async {
    final currentUser = context.read<AuthProvider>().currentUser;
    if (currentUser == null ||
        targetUserId <= 0 ||
        targetUserId == currentUser.id) {
      return;
    }

    try {
      final conversation = await context.read<ChatProvider>().startPrivateChat(
        targetUserId,
      );
      if (!mounted) return;
      await Navigator.of(context).push<void>(
        MaterialPageRoute<void>(
          builder: (_) => ChatRoomScreen(
            conversation: conversation,
            currentUserId: currentUser.id,
            onUserTap: _openPublicProfile,
          ),
        ),
      );
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (_) {
      _showSnack('Could not open direct conversation.');
    }
  }

  Future<void> _openSearchScreen({String? hashtag}) async {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) return;
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(builder: (_) => SearchScreen(hashtag: hashtag)),
    );
  }

  Future<void> _openFavoritesScreen() async {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) return;
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(builder: (_) => const FavoritesScreen()),
    );
  }

  Future<void> _openEditProfileScreen() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(builder: (_) => const EditProfileScreen()),
    );
  }

  Future<void> _openPublicProfile(int userId) async {
    final currentUser = context.read<AuthProvider>().currentUser;
    if (currentUser == null || userId <= 0) return;
    if (currentUser.id == userId) {
      Navigator.of(context).popUntil((route) => route.isFirst);
      setState(() => _selectedIndex = 4);
      return;
    }
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(
        builder: (_) => UserProfileScreen(
          userId: userId,
          onStartChat: _startPrivateChatWithUser,
        ),
      ),
    );
  }

  Future<void> _openFriendsScreen({bool showRequests = false}) async {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) {
      return;
    }
    final social = context.read<SocialProvider>();
    if (!social.isLoadingFriends) {
      unawaited(social.loadFriendsOverview());
    }
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(
        builder: (_) => FriendsScreen(
          onStartChat: _startPrivateChatWithUser,
          initialTabIndex: showRequests ? 1 : 0,
        ),
      ),
    );
  }

  void _handleNotificationTap(NotificationItem item) {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) return;
    if (item.type == 'FriendRequest') {
      _openFriendsScreen(showRequests: true);
      return;
    }
    if (item.type == 'FriendRequestApproved') {
      _openFriendsScreen();
      return;
    }
    if (item.type == 'WeeklyDigest') {
      setState(() => _selectedIndex = 1);
      return;
    }
    if (item.postId != null) {
      _openPostDetail(item.postId!);
      return;
    }
    if (item.type == 'Like' ||
        item.type == 'Comment' ||
        item.type == 'Favorite') {
      setState(() => _selectedIndex = 0);
      final feed = context.read<FeedProvider>();
      if (!feed.isLoading) unawaited(feed.loadInitial());
    }
  }

  void _handleAuthorTap(PostAuthor author) {
    unawaited(_openPublicProfile(author.id));
  }

  Future<void> _handleSignOut() async {
    final pushService = context.read<PushNotificationService>();
    final feed = context.read<FeedProvider>();
    final explore = context.read<ExploreProvider>();
    final chat = context.read<ChatProvider>();
    final social = context.read<SocialProvider>();
    final auth = context.read<AuthProvider>();

    final calls = context.read<CallController?>();
    if (calls != null) {
      try {
        await calls.end().timeout(const Duration(seconds: 2));
      } catch (_) {
        /* Local media already stopped. */
      }
      calls.setSession(0, -1);
    }
    final signedOut = await auth.logoutAfterCleanup(
      pushService.unregisterCurrentDevice,
    );
    if (!signedOut) return;
    feed.reset();
    explore.reset();
    chat.reset();
    social.reset();
    _bootstrappedUserId = null;
  }

  @override
  Widget build(BuildContext context) {
    final auth = context.watch<AuthProvider>();
    final social = context.watch<SocialProvider>();
    final user = auth.currentUser;

    if (user == null) {
      return const Scaffold(
        body: Center(child: CircularProgressIndicator(strokeWidth: 2)),
      );
    }

    final suggestedChatMembers = user.isAdmin
        ? const <ConversationMember>[]
        : social.friends
              .map(
                (friend) => ConversationMember(
                  userId: friend.user.id,
                  name: friend.user.name,
                  profilePictureUrl: friend.user.profilePictureUrl,
                ),
              )
              .toList(growable: false);

    final profileLanguages = user.languages
        .map((lang) => MapEntry<String, int>(lang.language, lang.repoCount))
        .toList(growable: false);

    final unreadCount = user.isAdmin ? 0 : social.unreadCount;
    final chatUnreadCount = context.watch<ChatProvider>().totalUnreadCount;

    return Scaffold(
      body: Column(
        children: [
          if (user.isAdmin) const _AdminNoticeBanner(),
          Expanded(
            child: MediaQuery.removePadding(
              context: context,
              removeTop: user.isAdmin,
              child: IndexedStack(
                index: _selectedIndex,
                children: [
                  FeedScreen(
                    currentUserId: user.id,
                    onAuthorTap: _handleAuthorTap,
                    onSearchTap: () => _openSearchScreen(),
                  ),
                  ExploreScreen(
                    isActive: _selectedIndex == 1,
                    onRepoShared: () {
                      if (!user.isAdmin) {
                        context.read<FeedProvider>().loadInitial();
                      }
                    },
                  ),
                  ConversationsScreen(
                    currentUserId: user.id,
                    suggestedMembers: suggestedChatMembers,
                    onUserTap: _openPublicProfile,
                  ),
                  NotificationsScreen(
                    onNotificationTap: _handleNotificationTap,
                  ),
                  ProfileScreen(
                    userId: user.id,
                    name: user.name,
                    email: user.email,
                    userName: user.userName,
                    bio: user.bio,
                    profilePictureUrl: user.profilePictureUrl,
                    gitHubLogin: user.gitHubLogin,
                    gitHubSyncedAt: user.gitHubSyncedAt,
                    languages: profileLanguages,
                    onRefreshProfile: auth.refreshProfile,
                    onSignOut: _handleSignOut,
                    onOpenFriends: _openFriendsScreen,
                    onOpenFavorites: _openFavoritesScreen,
                    onEditProfile: _openEditProfileScreen,
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
      bottomNavigationBar: NavigationBar(
        selectedIndex: _selectedIndex,
        onDestinationSelected: (index) {
          setState(() => _selectedIndex = index);
          if (index == 3 && !user.isAdmin) {
            unawaited(social.loadNotifications(silent: true));
            if (!social.isLoadingFriends) {
              unawaited(social.loadFriendsOverview());
            }
          } else if (index == 4) {
            unawaited(auth.refreshProfile());
            if (!user.isAdmin && !social.isLoadingFriends) {
              unawaited(social.loadFriendsOverview());
            }
          }
        },
        destinations: [
          const NavigationDestination(
            icon: Icon(Icons.dynamic_feed_outlined),
            selectedIcon: Icon(Icons.dynamic_feed),
            label: 'Feed',
          ),
          const NavigationDestination(
            icon: Icon(Icons.explore_outlined),
            selectedIcon: Icon(Icons.explore),
            label: 'Explore',
          ),
          NavigationDestination(
            icon: Badge(
              isLabelVisible: chatUnreadCount > 0,
              label: Text(chatUnreadCount > 99 ? '99+' : '$chatUnreadCount'),
              child: const Icon(Icons.chat_bubble_outline),
            ),
            selectedIcon: Badge(
              isLabelVisible: chatUnreadCount > 0,
              label: Text(chatUnreadCount > 99 ? '99+' : '$chatUnreadCount'),
              child: const Icon(Icons.chat_bubble),
            ),
            label: 'Chat',
          ),
          NavigationDestination(
            icon: Badge(
              isLabelVisible: unreadCount > 0,
              label: Text(unreadCount > 99 ? '99+' : '$unreadCount'),
              child: const Icon(Icons.notifications_outlined),
            ),
            selectedIcon: Badge(
              isLabelVisible: unreadCount > 0,
              label: Text(unreadCount > 99 ? '99+' : '$unreadCount'),
              child: const Icon(Icons.notifications),
            ),
            label: 'Alerts',
          ),
          const NavigationDestination(
            icon: Icon(Icons.person_outline),
            selectedIcon: Icon(Icons.person),
            label: 'Profile',
          ),
        ],
      ),
    );
  }
}

class _AdminNoticeBanner extends StatelessWidget {
  const _AdminNoticeBanner();

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final isDark = theme.brightness == Brightness.dark;
    final amber = isDark ? const Color(0xFFFBBF24) : AppPalette.warning;
    final background = Color.alphaBlend(
      amber.withValues(alpha: isDark ? 0.12 : 0.09),
      theme.colorScheme.surface,
    );

    return DecoratedBox(
      decoration: BoxDecoration(
        color: background,
        border: Border(
          bottom: BorderSide(color: amber.withValues(alpha: 0.30)),
        ),
      ),
      child: SafeArea(
        bottom: false,
        child: Padding(
          padding: const EdgeInsets.symmetric(
            horizontal: AppSpacing.lg,
            vertical: AppSpacing.sm,
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Padding(
                padding: const EdgeInsets.only(top: 1),
                child: Icon(
                  Icons.admin_panel_settings_outlined,
                  size: 18,
                  color: amber,
                ),
              ),
              const SizedBox(width: AppSpacing.sm),
              Expanded(
                child: Text(
                  'Signed in as administrator. Manage MiNet via the Web Admin portal; Chat, Profile, and Devices remain available.',
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.onSurface,
                    height: 1.35,
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
