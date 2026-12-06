import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../models/social_models.dart';
import '../providers/social_provider.dart';

class NotificationsScreen extends StatefulWidget {
  final void Function(NotificationItem item)? onNotificationTap;

  const NotificationsScreen({
    super.key,
    this.onNotificationTap,
  });

  @override
  State<NotificationsScreen> createState() => _NotificationsScreenState();
}

class _NotificationsScreenState extends State<NotificationsScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      final provider = context.read<SocialProvider>();
      if (!provider.hasLoadedNotifications &&
          !provider.isLoadingNotifications) {
        provider.loadNotifications();
      }
    });
  }

  Future<void> _markAllAsRead() async {
    try {
      await context.read<SocialProvider>().markAllNotificationsRead();
    } on ApiException catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Unable to mark notifications as read.')),
      );
    }
  }

  Future<void> _handleTap(NotificationItem item) async {
    if (!item.isRead) {
      try {
        await context.read<SocialProvider>().markNotificationRead(item.id);
      } on ApiException catch (e) {
        if (!mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text(e.message)),
        );
      } catch (e) {
        if (!mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('Unable to update notification: $e')),
        );
      }
    }

    if (mounted) {
      widget.onNotificationTap?.call(item);
    }
  }

  IconData _iconForType(String type) {
    return switch (type) {
      'Like' => Icons.favorite_outline,
      'Comment' => Icons.mode_comment_outlined,
      'Favorite' => Icons.bookmark_outline,
      'FriendRequest' => Icons.person_add_outlined,
      'FriendRequestApproved' => Icons.how_to_reg_outlined,
      'WeeklyDigest' => Icons.auto_stories_outlined,
      _ => Icons.notifications_outlined,
    };
  }

  String _labelForType(String type) {
    return switch (type) {
      'Like' => 'Like',
      'Comment' => 'Comment',
      'Favorite' => 'Bookmark',
      'FriendRequest' => 'Friend request',
      'FriendRequestApproved' => 'Friends',
      'WeeklyDigest' => 'Weekly digest',
      _ => 'Activity',
    };
  }

  @override
  Widget build(BuildContext context) {
    if (isAdminSession(context, listen: true)) {
      return Scaffold(
        appBar: AppBar(title: const Text('Notifications')),
        body: const AdminPortalNotice.fullTab(sectionName: 'Notifications'),
      );
    }

    final theme = Theme.of(context);
    final provider = context.watch<SocialProvider>();
    final items = provider.notifications;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Notifications'),
        actions: [
          if (provider.unreadCount > 0)
            IconButton(
              tooltip: 'Mark all as read',
              icon: const Icon(Icons.done_all),
              onPressed: provider.isBusy('read_all') ? null : _markAllAsRead,
            ),
          if (provider.unreadCount > 0)
            Center(
              child: Container(
                margin: const EdgeInsets.only(right: AppSpacing.md),
                padding: const EdgeInsets.symmetric(
                  horizontal: AppSpacing.sm,
                  vertical: 3,
                ),
                decoration: BoxDecoration(
                  color: theme.colorScheme.primary.withValues(alpha: 0.12),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Text(
                  '${provider.unreadCount} unread',
                  style: theme.textTheme.labelSmall
                      ?.merge(AppTheme.tabularStyle)
                      .copyWith(
                        color: theme.colorScheme.primary,
                        fontWeight: FontWeight.w600,
                      ),
                ),
              ),
            ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () => context.read<SocialProvider>().loadNotifications(),
        child: _buildBody(theme, provider, items),
      ),
    );
  }

  Widget _buildBody(
    ThemeData theme,
    SocialProvider provider,
    List<NotificationItem> items,
  ) {
    if (provider.isLoadingNotifications && items.isEmpty) {
      return const Center(child: CircularProgressIndicator(strokeWidth: 2));
    }

    if (provider.notificationsError != null && items.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.xxl),
        children: [
          const SizedBox(height: 64),
          Icon(
            Icons.error_outline,
            size: 36,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(height: AppSpacing.md),
          Text(
            provider.notificationsError!,
            textAlign: TextAlign.center,
            style: theme.textTheme.bodyMedium?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          Center(
            child: OutlinedButton.icon(
              onPressed: () =>
                  context.read<SocialProvider>().loadNotifications(),
              icon: const Icon(Icons.refresh, size: 18),
              label: const Text('Retry'),
            ),
          ),
        ],
      );
    }

    if (items.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.xxl),
        children: [
          const SizedBox(height: 72),
          Icon(
            Icons.notifications_none_outlined,
            size: 40,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(height: AppSpacing.md),
          Text(
            'No notifications yet',
            textAlign: TextAlign.center,
            style: theme.textTheme.titleMedium,
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            'Likes, comments, friend requests, and weekly digests will show up here.',
            textAlign: TextAlign.center,
            style: theme.textTheme.bodySmall,
          ),
        ],
      );
    }

    return ListView.separated(
      physics: const AlwaysScrollableScrollPhysics(),
      itemCount: items.length + (provider.hasMoreNotifications ? 1 : 0),
      separatorBuilder: (_, _) => const Divider(height: 1),
      itemBuilder: (context, index) {
        if (index == items.length) {
          return Padding(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Center(
              child: provider.isLoadingNotifications
                  ? const SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : TextButton.icon(
                      onPressed: () => provider.loadNotifications(more: true),
                      icon: const Icon(Icons.expand_more),
                      label: const Text('Load more'),
                    ),
            ),
          );
        }
        final item = items[index];
        final isUnread = !item.isRead;
        final isBusy = provider.isBusy('notif_${item.id}');
        final bgColor = isUnread
            ? theme.colorScheme.primary.withValues(alpha: 0.05)
            : theme.colorScheme.surface;
        final timeLabel = DateFormatter.formatRelative(item.dateCreated);

        return Material(
          color: bgColor,
          child: InkWell(
            onTap: isBusy ? null : () => _handleTap(item),
            child: Padding(
              padding: const EdgeInsets.symmetric(
                horizontal: AppSpacing.lg,
                vertical: AppSpacing.md,
              ),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Container(
                    width: 36,
                    height: 36,
                    decoration: BoxDecoration(
                      color: isUnread
                          ? theme.colorScheme.primary.withValues(alpha: 0.12)
                          : theme.colorScheme.surfaceContainerHighest,
                      borderRadius: BorderRadius.circular(10),
                      border: Border.all(
                        color: isUnread
                            ? theme.colorScheme.primary.withValues(alpha: 0.25)
                            : theme.colorScheme.outline,
                      ),
                    ),
                    child: Icon(
                      _iconForType(item.type),
                      size: 18,
                      color: isUnread
                          ? theme.colorScheme.primary
                          : theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          item.message,
                          style: theme.textTheme.bodyMedium?.copyWith(
                            fontWeight:
                                isUnread ? FontWeight.w500 : FontWeight.w400,
                          ),
                        ),
                        const SizedBox(height: AppSpacing.xs),
                        Row(
                          children: [
                            Text(
                              _labelForType(item.type),
                              style: theme.textTheme.labelSmall,
                            ),
                            if (timeLabel.isNotEmpty) ...[
                              Text(
                                ' · ',
                                style: theme.textTheme.labelSmall,
                              ),
                              Text(
                                timeLabel,
                                style: theme.textTheme.labelSmall?.merge(
                                  AppTheme.tabularStyle,
                                ),
                              ),
                            ],
                          ],
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  SizedBox(
                    width: 16,
                    height: 36,
                    child: Center(
                      child: isBusy
                          ? const SizedBox(
                              width: 12,
                              height: 12,
                              child: CircularProgressIndicator(strokeWidth: 1.5),
                            )
                          : isUnread
                              ? Container(
                                  width: 8,
                                  height: 8,
                                  decoration: BoxDecoration(
                                    color: theme.colorScheme.primary,
                                    shape: BoxShape.circle,
                                  ),
                                )
                              : const SizedBox.shrink(),
                    ),
                  ),
                ],
              ),
            ),
          ),
        );
      },
    );
  }
}
