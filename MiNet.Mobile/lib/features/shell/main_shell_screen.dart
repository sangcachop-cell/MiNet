import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../core/network/api_exception.dart';
import '../../core/realtime/push_notification_service.dart';
import '../../core/theme/app_theme.dart';
import '../../core/widgets/user_avatar.dart';
import '../auth/providers/auth_provider.dart';
import '../chat/models/chat_models.dart';
import '../chat/providers/chat_provider.dart';
import '../chat/screens/chat_room_screen.dart';
import '../chat/screens/conversations_screen.dart';
import '../explore/providers/explore_provider.dart';
import '../explore/screens/explore_screen.dart';
import '../feed/models/post_models.dart';
import '../feed/providers/feed_provider.dart';
import '../feed/screens/feed_screen.dart';
import '../social/models/social_models.dart';
import '../social/providers/social_provider.dart';
import '../social/screens/friends_screen.dart';
import '../social/screens/notifications_screen.dart';
import '../social/screens/profile_screen.dart';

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

    if (isAdmin) {
      return;
    }

    if (payload.type == 'FriendRequest' ||
        payload.type == 'FriendRequestApproved') {
      _openFriendsScreen();
      return;
    }

    if (payload.postId != null ||
        payload.type == 'Like' ||
        payload.type == 'Comment' ||
        payload.type == 'Favorite' ||
        payload.type == 'WeeklyDigest') {
      setState(() => _selectedIndex = 0);
      final feed = context.read<FeedProvider>();
      if (!feed.isLoading) {
        unawaited(feed.loadInitial());
      }
      return;
    }

    setState(() => _selectedIndex = 3);
    unawaited(context.read<SocialProvider>().loadNotifications(silent: true));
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
        SnackBar(
          content: Text(message),
          duration: const Duration(seconds: 2),
        ),
      );
  }

  Future<void> _startPrivateChatWithUser(int targetUserId) async {
    final currentUser = context.read<AuthProvider>().currentUser;
    if (currentUser == null || targetUserId <= 0 || targetUserId == currentUser.id) {
      return;
    }

    try {
      final conversation =
          await context.read<ChatProvider>().startPrivateChat(targetUserId);
      if (!mounted) return;
      await Navigator.of(context).push<void>(
        MaterialPageRoute<void>(
          builder: (_) => ChatRoomScreen(
            conversation: conversation,
            currentUserId: currentUser.id,
          ),
        ),
      );
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (_) {
      _showSnack('Could not open direct conversation.');
    }
  }

  Future<void> _openFriendsScreen() async {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) {
      return;
    }
    await Navigator.of(context).push<void>(
      MaterialPageRoute<void>(
        builder: (_) => FriendsScreen(
          onStartChat: _startPrivateChatWithUser,
        ),
      ),
    );
  }

  void _handleNotificationTap(NotificationItem item) {
    if (context.read<AuthProvider>().currentUser?.isAdmin ?? false) {
      return;
    }
    if (item.type == 'FriendRequest' || item.type == 'FriendRequestApproved') {
      _openFriendsScreen();
      return;
    }

    if (item.postId != null ||
        item.type == 'Like' ||
        item.type == 'Comment' ||
        item.type == 'Favorite' ||
        item.type == 'WeeklyDigest') {
      setState(() => _selectedIndex = 0);
      final postId = item.postId;
      if (postId != null) {
        final feed = context.read<FeedProvider>();
        final hasPost = feed.posts.any((post) => post.id == postId);
        if (!hasPost && !feed.isLoading) {
          unawaited(feed.loadInitial());
        }
      }
    }
  }

  void _handleAuthorTap(PostAuthor author) {
    final currentUser = context.read<AuthProvider>().currentUser;
    if (currentUser != null && author.id == currentUser.id) {
      setState(() => _selectedIndex = 4);
      return;
    }

    showModalBottomSheet<void>(
      context: context,
      builder: (sheetContext) {
        final theme = Theme.of(sheetContext);
        return SafeArea(
          child: Padding(
            padding: const EdgeInsets.all(AppSpacing.xl),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                Row(
                  children: [
                    UserAvatar(
                      name: author.name,
                      imageUrl: author.profilePictureUrl,
                      radius: 22,
                    ),
                    const SizedBox(width: AppSpacing.md),
                    Expanded(
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            author.name,
                            style: theme.textTheme.titleMedium,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          if (author.userName != null &&
                              author.userName!.isNotEmpty)
                            Text(
                              '@${author.userName}',
                              style: theme.textTheme.bodySmall
                                  ?.merge(AppTheme.monoStyle),
                            ),
                        ],
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.lg),
                FilledButton.icon(
                  onPressed: () {
                    Navigator.of(sheetContext).pop();
                    _startPrivateChatWithUser(author.id);
                  },
                  icon: const Icon(Icons.chat_bubble_outline, size: 18),
                  label: const Text('Send message'),
                ),
              ],
            ),
          ),
        );
      },
    );
  }

  Future<void> _handleSignOut() async {
    final pushService = context.read<PushNotificationService>();
    final feed = context.read<FeedProvider>();
    final explore = context.read<ExploreProvider>();
    final chat = context.read<ChatProvider>();
    final social = context.read<SocialProvider>();
    final auth = context.read<AuthProvider>();

    await pushService.unregisterCurrentDevice();
    await auth.logout();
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
        body: Center(
          child: CircularProgressIndicator(strokeWidth: 2),
        ),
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
          const NavigationDestination(
            icon: Icon(Icons.chat_bubble_outline),
            selectedIcon: Icon(Icons.chat_bubble),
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
