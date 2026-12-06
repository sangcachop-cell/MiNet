import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/social_models.dart';
import '../providers/social_provider.dart';

class FriendsScreen extends StatefulWidget {
  final FutureOr<void> Function(int userId)? onStartChat;
  final int initialTabIndex;

  const FriendsScreen({
    super.key,
    this.onStartChat,
    this.initialTabIndex = 0,
  });

  @override
  State<FriendsScreen> createState() => _FriendsScreenState();
}

class _FriendsScreenState extends State<FriendsScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      final provider = context.read<SocialProvider>();
      if (!provider.hasLoadedFriends && !provider.isLoadingFriends) {
        provider.loadFriendsOverview();
      }
    });
  }

  void _showSnack(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(message)),
    );
  }

  Future<void> _runAction(Future<void> Function() action) async {
    try {
      await action();
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (e) {
      _showSnack(e.toString());
    }
  }

  Future<void> _confirmRemoveFriend(FriendItem item) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        final dialogTheme = Theme.of(dialogContext);
        return AlertDialog(
          title: const Text('Remove friend'),
          content: Text(
            'Remove ${item.user.name} from your friends list.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              style: FilledButton.styleFrom(
                backgroundColor: dialogTheme.colorScheme.error,
                foregroundColor: dialogTheme.colorScheme.onError,
              ),
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: const Text('Remove'),
            ),
          ],
        );
      },
    );

    if (confirmed != true || !mounted) return;
    await _runAction(
      () => context.read<SocialProvider>().removeFriend(item.friendshipId),
    );
  }

  Future<void> _startChatWith(int userId) async {
    final callback = widget.onStartChat;
    if (callback == null) return;
    await _runAction(() async => await callback(userId));
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final provider = context.watch<SocialProvider>();
    final receivedCount = provider.requests.received.length;

    return DefaultTabController(
      length: 3,
      initialIndex: widget.initialTabIndex,
      child: Scaffold(
        appBar: AppBar(
          title: const Text('Friends'),
          bottom: TabBar(
            isScrollable: true,
            tabAlignment: TabAlignment.start,
            labelColor: theme.colorScheme.primary,
            unselectedLabelColor: theme.colorScheme.onSurfaceVariant,
            indicatorColor: theme.colorScheme.primary,
            indicatorWeight: 2,
            labelStyle: const TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w600,
            ),
            unselectedLabelStyle: const TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w400,
            ),
            tabs: [
              Tab(text: 'Friends (${provider.friends.length})'),
              Tab(
                text: receivedCount > 0
                    ? 'Requests ($receivedCount)'
                    : 'Requests',
              ),
              const Tab(text: 'Suggestions'),
            ],
          ),
        ),
        body: provider.isLoadingFriends &&
                provider.friends.isEmpty &&
                provider.requests.totalPending == 0 &&
                provider.suggestions.isEmpty
            ? const Center(child: CircularProgressIndicator(strokeWidth: 2))
            : provider.friendsError != null &&
                    provider.friends.isEmpty &&
                    provider.requests.totalPending == 0 &&
                    provider.suggestions.isEmpty
                ? _buildErrorState(theme, provider.friendsError!)
                : Center(
                    child: ConstrainedBox(
                      constraints: const BoxConstraints(maxWidth: 840),
                      child: TabBarView(
                        children: [
                          _buildFriendsTab(theme, provider),
                          _buildRequestsTab(theme, provider),
                          _buildSuggestionsTab(theme, provider),
                        ],
                      ),
                    ),
                  ),
      ),
    );
  }

  Widget _buildErrorState(ThemeData theme, String error) {
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.xxl),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              Icons.error_outline,
              size: 36,
              color: theme.colorScheme.onSurfaceVariant,
            ),
            const SizedBox(height: AppSpacing.md),
            Text(
              error,
              textAlign: TextAlign.center,
              style: theme.textTheme.bodyMedium?.copyWith(
                color: theme.colorScheme.onSurfaceVariant,
              ),
            ),
            const SizedBox(height: AppSpacing.lg),
            OutlinedButton.icon(
              onPressed: () =>
                  context.read<SocialProvider>().loadFriendsOverview(),
              icon: const Icon(Icons.refresh, size: 18),
              label: const Text('Retry'),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildFriendsTab(ThemeData theme, SocialProvider provider) {
    final friends = provider.friends;

    return RefreshIndicator(
      onRefresh: () => context.read<SocialProvider>().loadFriendsOverview(),
      child: friends.isEmpty
          ? ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.xxl),
              children: [
                const SizedBox(height: 64),
                Icon(
                  Icons.people_outline,
                  size: 40,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(height: AppSpacing.md),
                Text(
                  'No friends yet',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.titleMedium,
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(
                  'Check the Suggestions tab to connect with developers who share your stack.',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.bodySmall,
                ),
              ],
            )
          : ListView.separated(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.lg),
              itemCount: friends.length,
              separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
              itemBuilder: (context, index) {
                final item = friends[index];
                final busy = provider.isBusy('friend_${item.friendshipId}');
                final since = DateFormatter.formatRelative(item.since);

                return Card(
                  child: Padding(
                    padding: const EdgeInsets.all(AppSpacing.md),
                    child: Row(
                      children: [
                        UserAvatar(
                          name: item.user.name,
                          imageUrl: item.user.profilePictureUrl,
                          radius: 22,
                        ),
                        const SizedBox(width: AppSpacing.md),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                item.user.name,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: theme.textTheme.titleSmall?.copyWith(
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                              if (item.user.userName != null &&
                                  item.user.userName!.trim().isNotEmpty)
                                Text(
                                  '@${item.user.userName}',
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: theme.textTheme.bodySmall,
                                ),
                              if (since.isNotEmpty)
                                Padding(
                                  padding: const EdgeInsets.only(top: 2),
                                  child: Text(
                                    'Connected $since',
                                    style: theme.textTheme.labelSmall,
                                  ),
                                ),
                            ],
                          ),
                        ),
                        const SizedBox(width: AppSpacing.sm),
                        if (widget.onStartChat != null)
                          OutlinedButton(
                            onPressed: busy
                                ? null
                                : () => _startChatWith(item.user.id),
                            style: OutlinedButton.styleFrom(
                              minimumSize: const Size(0, 36),
                              padding: const EdgeInsets.symmetric(
                                horizontal: AppSpacing.md,
                                vertical: AppSpacing.xs,
                              ),
                            ),
                            child: const Text('Message'),
                          ),
                        const SizedBox(width: AppSpacing.xs),
                        IconButton(
                          tooltip: 'Remove friend',
                          onPressed:
                              busy ? null : () => _confirmRemoveFriend(item),
                          icon: busy
                              ? const SizedBox(
                                  width: 16,
                                  height: 16,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2,
                                  ),
                                )
                              : Icon(
                                  Icons.person_remove_outlined,
                                  size: 20,
                                  color: theme.colorScheme.onSurfaceVariant,
                                ),
                        ),
                      ],
                    ),
                  ),
                );
              },
            ),
    );
  }

  Widget _buildRequestsTab(ThemeData theme, SocialProvider provider) {
    final received = provider.requests.received;
    final sent = provider.requests.sent;

    return RefreshIndicator(
      onRefresh: () => context.read<SocialProvider>().loadFriendsOverview(),
      child: received.isEmpty && sent.isEmpty
          ? ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.xxl),
              children: [
                const SizedBox(height: 64),
                Icon(
                  Icons.person_add_outlined,
                  size: 40,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(height: AppSpacing.md),
                Text(
                  'No pending requests',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.titleMedium,
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(
                  'Incoming and outgoing friend requests will appear here.',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.bodySmall,
                ),
              ],
            )
          : ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.lg),
              children: [
                Text(
                  'Received (${received.length})',
                  style: theme.textTheme.labelMedium?.merge(
                    AppTheme.tabularStyle,
                  ),
                ),
                const SizedBox(height: AppSpacing.sm),
                if (received.isEmpty)
                  Padding(
                    padding: const EdgeInsets.only(bottom: AppSpacing.lg),
                    child: Text(
                      'No incoming friend requests.',
                      style: theme.textTheme.bodySmall,
                    ),
                  )
                else ...[
                  for (final req in received)
                    Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                      child: _buildReceivedCard(theme, provider, req),
                    ),
                  const SizedBox(height: AppSpacing.md),
                ],
                Text(
                  'Sent (${sent.length})',
                  style: theme.textTheme.labelMedium?.merge(
                    AppTheme.tabularStyle,
                  ),
                ),
                const SizedBox(height: AppSpacing.sm),
                if (sent.isEmpty)
                  Text(
                    'No outgoing friend requests.',
                    style: theme.textTheme.bodySmall,
                  )
                else
                  for (final req in sent)
                    Padding(
                      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
                      child: _buildSentCard(theme, provider, req),
                    ),
              ],
            ),
    );
  }

  Widget _buildReceivedCard(
    ThemeData theme,
    SocialProvider provider,
    FriendRequestItem req,
  ) {
    final busy = provider.isBusy('req_${req.id}');
    final created = DateFormatter.formatRelative(req.dateCreated);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.md),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                UserAvatar(
                  name: req.sender.name,
                  imageUrl: req.sender.profilePictureUrl,
                  radius: 20,
                ),
                const SizedBox(width: AppSpacing.md),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        req.sender.name,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.titleSmall?.copyWith(
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                      Text(
                        [
                          if (req.sender.userName != null &&
                              req.sender.userName!.trim().isNotEmpty)
                            '@${req.sender.userName}',
                          if (created.isNotEmpty) created,
                        ].join(' · '),
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: AppSpacing.md),
            Row(
              children: [
                Expanded(
                  child: FilledButton(
                    onPressed: busy
                        ? null
                        : () => _runAction(
                              () => context
                                  .read<SocialProvider>()
                                  .acceptRequest(req.id),
                            ),
                    style: FilledButton.styleFrom(
                      minimumSize: const Size(0, 38),
                    ),
                    child: const Text('Accept'),
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: OutlinedButton(
                    onPressed: busy
                        ? null
                        : () => _runAction(
                              () => context
                                  .read<SocialProvider>()
                                  .rejectRequest(req.id),
                            ),
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size(0, 38),
                    ),
                    child: const Text('Reject'),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildSentCard(
    ThemeData theme,
    SocialProvider provider,
    FriendRequestItem req,
  ) {
    final busy = provider.isBusy('req_${req.id}');
    final created = DateFormatter.formatRelative(req.dateCreated);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.md),
        child: Row(
          children: [
            UserAvatar(
              name: req.receiver.name,
              imageUrl: req.receiver.profilePictureUrl,
              radius: 20,
            ),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    req.receiver.name,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.titleSmall?.copyWith(
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  Text(
                    [
                      if (req.receiver.userName != null &&
                          req.receiver.userName!.trim().isNotEmpty)
                        '@${req.receiver.userName}',
                      if (created.isNotEmpty) 'Sent $created',
                    ].join(' · '),
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.bodySmall,
                  ),
                ],
              ),
            ),
            const SizedBox(width: AppSpacing.sm),
            OutlinedButton(
              onPressed: busy
                  ? null
                  : () => _runAction(
                        () => context
                            .read<SocialProvider>()
                            .cancelRequest(req.id),
                      ),
              style: OutlinedButton.styleFrom(
                minimumSize: const Size(0, 36),
                padding: const EdgeInsets.symmetric(
                  horizontal: AppSpacing.md,
                  vertical: AppSpacing.xs,
                ),
              ),
              child: busy
                  ? const SizedBox(
                      width: 14,
                      height: 14,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : const Text('Cancel'),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildSuggestionsTab(ThemeData theme, SocialProvider provider) {
    final suggestions = provider.suggestions;

    return RefreshIndicator(
      onRefresh: () => context.read<SocialProvider>().loadFriendsOverview(),
      child: suggestions.isEmpty
          ? ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.xxl),
              children: [
                const SizedBox(height: 64),
                Icon(
                  Icons.people_outline,
                  size: 40,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(height: AppSpacing.md),
                Text(
                  'No suggestions right now',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.titleMedium,
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(
                  'Link your GitHub profile to discover developers who work with the same languages.',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.bodySmall,
                ),
              ],
            )
          : ListView.separated(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(AppSpacing.lg),
              itemCount: suggestions.length,
              separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.sm),
              itemBuilder: (context, index) {
                final item = suggestions[index];
                final busy = provider.isBusy('add_${item.user.id}');
                final metaParts = <String>[];
                if (item.sharedLanguages > 0) {
                  metaParts.add(
                    '${item.sharedLanguages} ${item.sharedLanguages == 1 ? 'language' : 'languages'} in common',
                  );
                }
                if (item.friendsCount > 0) {
                  metaParts.add(
                    '${item.friendsCount} ${item.friendsCount == 1 ? 'friend' : 'friends'}',
                  );
                }

                return Card(
                  child: Padding(
                    padding: const EdgeInsets.all(AppSpacing.md),
                    child: Row(
                      children: [
                        UserAvatar(
                          name: item.user.name,
                          imageUrl: item.user.profilePictureUrl,
                          radius: 22,
                        ),
                        const SizedBox(width: AppSpacing.md),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                item.user.name,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: theme.textTheme.titleSmall?.copyWith(
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                              if (item.user.userName != null &&
                                  item.user.userName!.trim().isNotEmpty)
                                Text(
                                  '@${item.user.userName}',
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: theme.textTheme.bodySmall,
                                ),
                              if (metaParts.isNotEmpty)
                                Padding(
                                  padding: const EdgeInsets.only(top: 2),
                                  child: Text(
                                    metaParts.join(' · '),
                                    style: theme.textTheme.labelSmall?.copyWith(
                                      color: item.sharedLanguages > 0
                                          ? theme.colorScheme.primary
                                          : theme.colorScheme.onSurfaceVariant,
                                    ),
                                  ),
                                ),
                            ],
                          ),
                        ),
                        const SizedBox(width: AppSpacing.sm),
                        FilledButton.tonal(
                          onPressed: busy
                              ? null
                              : () => _runAction(
                                    () => context
                                        .read<SocialProvider>()
                                        .sendFriendRequest(item.user.id),
                                  ),
                          style: FilledButton.styleFrom(
                            minimumSize: const Size(0, 36),
                            padding: const EdgeInsets.symmetric(
                              horizontal: AppSpacing.md,
                              vertical: AppSpacing.xs,
                            ),
                          ),
                          child: busy
                              ? const SizedBox(
                                  width: 14,
                                  height: 14,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2,
                                  ),
                                )
                              : const Text('Add friend'),
                        ),
                      ],
                    ),
                  ),
                );
              },
            ),
    );
  }
}
