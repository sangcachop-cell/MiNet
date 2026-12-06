import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/realtime/push_notification_service.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/theme/theme_controller.dart';
import '../../../core/utils/code_block_parser.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/language_dot.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../feed/providers/feed_provider.dart';
import '../../feed/widgets/connected_post_card.dart';
import '../models/social_models.dart';
import '../providers/post_collection_controller.dart';
import '../providers/social_provider.dart';
import '../services/social_repository.dart';
import 'friends_screen.dart';

class ProfileScreen extends StatefulWidget {
  final int userId;
  final String name;
  final String? email;
  final String? userName;
  final String? bio;
  final String? profilePictureUrl;
  final String? gitHubLogin;
  final DateTime? gitHubSyncedAt;
  final List<MapEntry<String, int>> languages;
  final Future<void> Function()? onRefreshProfile;
  final Future<void> Function()? onSignOut;
  final VoidCallback? onOpenFriends;
  final VoidCallback? onOpenFavorites;
  final VoidCallback? onEditProfile;

  const ProfileScreen({
    super.key,
    required this.userId,
    required this.name,
    this.email,
    this.userName,
    this.bio,
    this.profilePictureUrl,
    this.gitHubLogin,
    this.gitHubSyncedAt,
    this.languages = const [],
    this.onRefreshProfile,
    this.onSignOut,
    this.onOpenFriends,
    this.onOpenFavorites,
    this.onEditProfile,
  });

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
  PostCollectionController? _postsController;
  int? _postsControllerUserId;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      _loadProfileDetails();
    });
  }

  @override
  void didUpdateWidget(covariant ProfileScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.userId != widget.userId) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!mounted) return;
        _loadProfileDetails(force: true);
      });
    }
  }

  @override
  void dispose() {
    _postsController?.removeListener(_onPostsChanged);
    _postsController?.dispose();
    super.dispose();
  }

  void _ensurePostsController() {
    if (_postsController != null && _postsControllerUserId == widget.userId) {
      return;
    }
    _postsController?.removeListener(_onPostsChanged);
    _postsController?.dispose();
    final userId = widget.userId;
    final repository = context.read<SocialRepository>();
    _postsController = PostCollectionController(
      store: context.read<FeedProvider>(),
      userId: userId,
      fetch: (skip) => repository.getUserPosts(userId, skip: skip),
    )..addListener(_onPostsChanged);
    _postsControllerUserId = userId;
  }

  void _onPostsChanged() {
    if (mounted) setState(() {});
  }

  Future<void> _loadProfileDetails({bool force = false}) async {
    final isAdmin = isAdminSession(context);
    final social = context.read<SocialProvider>();
    final tasks = <Future<void>>[];
    if (!isAdmin) {
      _ensurePostsController();
      final posts = _postsController;
      if (posts != null && (force || !posts.loaded)) {
        tasks.add(posts.load());
      }
    }
    if (force || (!social.hasLoadedDevices && !social.isLoadingDevices)) {
      tasks.add(social.loadDevices());
    }
    if (tasks.isNotEmpty) {
      await Future.wait(tasks);
    }
  }

  Future<void> _handleRefresh() async {
    final tasks = <Future<void>>[_loadProfileDetails(force: true)];
    if (widget.onRefreshProfile != null) {
      tasks.add(widget.onRefreshProfile!());
    }
    await Future.wait(tasks);
  }

  void _openFriends() {
    if (isAdminSession(context)) return;
    if (widget.onOpenFriends != null) {
      widget.onOpenFriends!();
      return;
    }
    Navigator.of(context)
        .push(MaterialPageRoute<void>(builder: (_) => const FriendsScreen()));
  }

  Future<void> _openGitHubProfile(String login) async {
    final trimmed = login.trim();
    if (trimmed.isEmpty) return;

    final uri = Uri(
      scheme: 'https',
      host: 'github.com',
      pathSegments: <String>[trimmed],
    );
    try {
      final launched = await launchUrl(
        uri,
        mode: LaunchMode.externalApplication,
      );
      if (!launched && mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Unable to open GitHub profile.')),
        );
      }
    } catch (_) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Unable to open GitHub profile.')),
      );
    }
  }

  Future<void> _confirmSignOut() async {
    final onSignOut = widget.onSignOut;
    if (onSignOut == null) return;

    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        final dialogTheme = Theme.of(dialogContext);
        return AlertDialog(
          title: const Text('Sign out'),
          content: const Text('Sign out of this MiNet account on this device.'),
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
              child: const Text('Sign out'),
            ),
          ],
        );
      },
    );

    if (confirmed == true && mounted) {
      await onSignOut();
    }
  }

  Future<void> _registerCurrentDevice() async {
    final push = context.read<PushNotificationService>();
    final social = context.read<SocialProvider>();
    try {
      final token = await push.syncDeviceTokenForCurrentUser();
      if (!mounted) return;
      if (token == null) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('Push notifications are unavailable on this device.'),
          ),
        );
      } else {
        await social.loadDevices();
      }
    } catch (_) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('Unable to enable push notifications. Try again.'),
          ),
        );
      }
    }
  }

  Future<void> _removeDevice(DeviceTokenItem device) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialog) => AlertDialog(
        title: const Text('Remove device'),
        content: const Text('Stop sending push notifications to this device?'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(dialog, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(dialog, true),
            child: const Text('Remove'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;
    try {
      await context.read<SocialProvider>().deleteDevice(device.id);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException
                  ? e.message
                  : 'Unable to remove device. Try again.',
            ),
          ),
        );
      }
    }
  }

  IconData _platformIcon(String platform) {
    return switch (platform.toLowerCase()) {
      'android' => Icons.phone_android_outlined,
      'ios' => Icons.phone_iphone_outlined,
      'web' => Icons.language_outlined,
      _ => Icons.devices_outlined,
    };
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final themeController = ThemeModeController.maybeOf(context, listen: true);
    final isAdmin = isAdminSession(context, listen: true);
    final social = context.watch<SocialProvider>();
    final devices = social.devices;
    final posts = social.myPosts;
    final postCount = _postsController?.effectiveCount ?? posts.length;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Profile'),
        actions: [
          if (!isAdmin)
            IconButton(
              tooltip: 'Friends',
              onPressed: _openFriends,
              icon: const Icon(Icons.people_outline),
            ),
          if (!isAdmin && widget.onOpenFavorites != null)
            IconButton(
              tooltip: 'Favorite posts',
              onPressed: widget.onOpenFavorites,
              icon: const Icon(Icons.bookmark_border),
            ),
          if (!isAdmin && widget.onEditProfile != null)
            IconButton(
              tooltip: 'Edit profile',
              onPressed: widget.onEditProfile,
              icon: const Icon(Icons.edit_outlined),
            ),
          if (widget.onSignOut != null)
            IconButton(
              tooltip: 'Sign out',
              onPressed: _confirmSignOut,
              icon: const Icon(Icons.logout),
            ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: _handleRefresh,
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          padding: const EdgeInsets.all(AppSpacing.lg),
          children: [
            _buildDeveloperHeaderCard(theme, isAdmin: isAdmin),
            if (themeController != null) ...[
              const SizedBox(height: AppSpacing.lg),
              _buildAppearanceCard(theme, themeController),
            ],
            const SizedBox(height: AppSpacing.lg),
            _buildDevicesCard(theme, social, devices),
            const SizedBox(height: AppSpacing.lg),
            _buildPostsSectionHeader(theme, postCount, isAdmin: isAdmin),
            const SizedBox(height: AppSpacing.sm),
            if (isAdmin)
              const AdminPortalNotice.card()
            else
              _buildPostsList(theme, social, posts),
            if (widget.onSignOut != null) ...[
              const SizedBox(height: AppSpacing.xl),
              OutlinedButton.icon(
                onPressed: _confirmSignOut,
                style: OutlinedButton.styleFrom(
                  foregroundColor: theme.colorScheme.error,
                  side: BorderSide(
                    color: theme.colorScheme.error.withValues(alpha: 0.4),
                  ),
                ),
                icon: const Icon(Icons.logout, size: 18),
                label: const Text('Sign out'),
              ),
            ],
            const SizedBox(height: AppSpacing.lg),
          ],
        ),
      ),
    );
  }

  Widget _buildAppearanceCard(
    ThemeData theme,
    ThemeModeController controller,
  ) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Appearance', style: theme.textTheme.titleSmall),
            const SizedBox(height: AppSpacing.sm),
            SizedBox(
              width: double.infinity,
              child: SegmentedButton<ThemeMode>(
                showSelectedIcon: false,
                segments: const [
                  ButtonSegment(
                    value: ThemeMode.system,
                    icon: Icon(Icons.brightness_auto_outlined, size: 16),
                    label: Text('System'),
                  ),
                  ButtonSegment(
                    value: ThemeMode.light,
                    icon: Icon(Icons.light_mode_outlined, size: 16),
                    label: Text('Light'),
                  ),
                  ButtonSegment(
                    value: ThemeMode.dark,
                    icon: Icon(Icons.dark_mode_outlined, size: 16),
                    label: Text('Dark'),
                  ),
                ],
                selected: {controller.themeMode},
                onSelectionChanged: (selection) {
                  if (selection.isNotEmpty) {
                    controller.setThemeMode(selection.first);
                  }
                },
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildDeveloperHeaderCard(ThemeData theme, {bool isAdmin = false}) {
    final gitHubLogin = widget.gitHubLogin?.trim() ?? '';
    final syncedLabel = DateFormatter.formatRelative(widget.gitHubSyncedAt);
    final bioText = widget.bio?.trim() ?? '';
    final handle = widget.userName?.trim() ?? '';
    final email = widget.email?.trim() ?? '';

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                UserAvatar(
                  name: widget.name,
                  imageUrl: widget.profilePictureUrl,
                  radius: 30,
                ),
                const SizedBox(width: AppSpacing.lg),
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        widget.name,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.titleLarge,
                      ),
                      if (handle.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(top: 2),
                          child: Text(
                            handle.contains('@') ? handle : '@$handle',
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: theme.textTheme.bodySmall?.merge(
                              AppTheme.monoStyle,
                            ),
                          ),
                        ),
                      if (email.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(top: 2),
                          child: Text(
                            email,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: theme.textTheme.bodySmall,
                          ),
                        ),
                    ],
                  ),
                ),
              ],
            ),
            if (bioText.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              Text(bioText, style: theme.textTheme.bodyMedium),
            ],
            const SizedBox(height: AppSpacing.md),
            const Divider(height: 1),
            const SizedBox(height: AppSpacing.md),
            if (gitHubLogin.isNotEmpty)
              InkWell(
                borderRadius: BorderRadius.circular(8),
                onTap: () => _openGitHubProfile(gitHubLogin),
                child: Padding(
                  padding: const EdgeInsets.symmetric(vertical: AppSpacing.xs),
                  child: Row(
                    children: [
                      Icon(
                        Icons.code,
                        size: 16,
                        color: theme.colorScheme.primary,
                      ),
                      const SizedBox(width: AppSpacing.sm),
                      Expanded(
                        child: Text(
                          'github.com/$gitHubLogin',
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: AppTheme.monoStyle.copyWith(
                            fontSize: 13,
                            color: theme.colorScheme.primary,
                            fontWeight: FontWeight.w500,
                          ),
                        ),
                      ),
                      if (syncedLabel.isNotEmpty) ...[
                        const SizedBox(width: AppSpacing.sm),
                        Text(
                          'Synced $syncedLabel',
                          style: theme.textTheme.labelSmall,
                        ),
                      ],
                      const SizedBox(width: AppSpacing.xs),
                      Icon(
                        Icons.open_in_new,
                        size: 14,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                    ],
                  ),
                ),
              )
            else
              Row(
                children: [
                  Icon(
                    Icons.code,
                    size: 16,
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Text(
                    'GitHub account not linked',
                    style: theme.textTheme.bodySmall,
                  ),
                ],
              ),
            if (widget.languages.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              Wrap(
                spacing: AppSpacing.sm,
                runSpacing: AppSpacing.sm,
                children: widget.languages
                    .map(
                      (entry) => LanguageBadge(
                        language: entry.key,
                        count: entry.value,
                      ),
                    )
                    .toList(),
              ),
            ],
            if (!isAdmin) ...[
              const SizedBox(height: AppSpacing.lg),
              SizedBox(
                width: double.infinity,
                child: OutlinedButton.icon(
                  onPressed: _openFriends,
                  icon: const Icon(Icons.people_outline, size: 18),
                  label: const Text('Friends'),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }

  Widget _buildDevicesCard(
    ThemeData theme,
    SocialProvider social,
    List<DeviceTokenItem> devices,
  ) {
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(
                  Icons.devices_outlined,
                  size: 18,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: Text(
                    'Devices (${devices.length})',
                    style: theme.textTheme.titleSmall
                        ?.merge(AppTheme.tabularStyle)
                        .copyWith(fontWeight: FontWeight.w600),
                  ),
                ),
                TextButton.icon(
                  onPressed: _registerCurrentDevice,
                  icon: const Icon(Icons.add, size: 16),
                  label: const Text('Enable push'),
                ),
              ],
            ),
            if (social.isLoadingDevices && devices.isEmpty)
              const Padding(
                padding: EdgeInsets.symmetric(vertical: AppSpacing.md),
                child: Center(
                  child: SizedBox(
                    width: 18,
                    height: 18,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  ),
                ),
              )
            else if (social.devicesError != null && devices.isEmpty)
              Padding(
                padding: const EdgeInsets.only(top: AppSpacing.xs),
                child: Text(
                  social.devicesError!,
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.error,
                  ),
                ),
              )
            else if (devices.isEmpty)
              Padding(
                padding: const EdgeInsets.only(top: AppSpacing.xs),
                child: Text(
                  'No push notification devices registered yet.',
                  style: theme.textTheme.bodySmall,
                ),
              )
            else ...[
              const SizedBox(height: AppSpacing.xs),
              for (int i = 0; i < devices.length; i++) ...[
                if (i > 0) const Divider(height: AppSpacing.lg),
                _buildDeviceRow(theme, devices[i]),
              ],
            ],
          ],
        ),
      ),
    );
  }

  Widget _buildDeviceRow(ThemeData theme, DeviceTokenItem device) {
    final label =
        (device.deviceName != null && device.deviceName!.trim().isNotEmpty)
        ? device.deviceName!.trim()
        : device.platform.toUpperCase();
    final lastUsed = DateFormatter.formatRelative(device.lastUsedAt);

    return Row(
      children: [
        Icon(
          _platformIcon(device.platform),
          size: 18,
          color: theme.colorScheme.onSurfaceVariant,
        ),
        const SizedBox(width: AppSpacing.md),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: theme.textTheme.bodyMedium?.copyWith(
                  fontWeight: FontWeight.w500,
                ),
              ),
              Text(
                [
                  device.platform,
                  if (device.tokenSuffix.isNotEmpty) '...${device.tokenSuffix}',
                  if (lastUsed.isNotEmpty) 'Active $lastUsed',
                ].join(' · '),
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: theme.textTheme.labelSmall?.merge(AppTheme.monoStyle),
              ),
            ],
          ),
        ),
        IconButton(
          tooltip: 'Remove device',
          onPressed:
              context.watch<SocialProvider>().isBusy('device_${device.id}')
              ? null
              : () => _removeDevice(device),
          icon: const Icon(Icons.delete_outline),
        ),
      ],
    );
  }

  Widget _buildPostsSectionHeader(
    ThemeData theme,
    int count, {
    bool isAdmin = false,
  }) {
    return Row(
      children: [
        Text(
          isAdmin ? 'Posts' : 'Posts ($count)',
          style: theme.textTheme.titleSmall
              ?.merge(AppTheme.tabularStyle)
              .copyWith(fontWeight: FontWeight.w600),
        ),
      ],
    );
  }

  Widget _buildPostsList(
    ThemeData theme,
    SocialProvider social,
    List<UserPostSummary> posts,
  ) {
    final page = _postsController;
    if (page != null) return _buildConnectedPosts(theme, page);

    if (social.isLoadingPosts && posts.isEmpty) {
      return const Padding(
        padding: EdgeInsets.symmetric(vertical: AppSpacing.xxl),
        child: Center(child: CircularProgressIndicator(strokeWidth: 2)),
      );
    }

    if (social.postsError != null && posts.isEmpty) {
      return Card(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.lg),
          child: Column(
            children: [
              Text(
                social.postsError!,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
              const SizedBox(height: AppSpacing.sm),
              OutlinedButton.icon(
                onPressed: () =>
                    context.read<SocialProvider>().loadMyPosts(widget.userId),
                icon: const Icon(Icons.refresh, size: 16),
                label: const Text('Retry'),
              ),
            ],
          ),
        ),
      );
    }

    if (posts.isEmpty) {
      return Card(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.xl),
          child: Column(
            children: [
              Icon(
                Icons.article_outlined,
                size: 32,
                color: theme.colorScheme.onSurfaceVariant,
              ),
              const SizedBox(height: AppSpacing.sm),
              Text('No posts yet', style: theme.textTheme.titleSmall),
              const SizedBox(height: AppSpacing.xs),
              Text(
                'Posts you share on MiNet will appear here.',
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
            ],
          ),
        ),
      );
    }

    return Column(
      children: [
        for (int i = 0; i < posts.length; i++) ...[
          if (i > 0) const SizedBox(height: AppSpacing.sm),
          _buildPostCard(theme, posts[i]),
        ],
      ],
    );
  }

  Widget _buildConnectedPosts(ThemeData theme, PostCollectionController page) {
    final posts = page.posts;
    if (page.loading && posts.isEmpty) {
      return const Padding(
        padding: EdgeInsets.symmetric(vertical: AppSpacing.xxl),
        child: Center(child: CircularProgressIndicator(strokeWidth: 2)),
      );
    }
    if (page.error != null && posts.isEmpty) {
      return Card(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.lg),
          child: Column(
            children: [
              Text(
                page.error!,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
              const SizedBox(height: AppSpacing.sm),
              OutlinedButton.icon(
                onPressed: page.loading ? null : () => page.load(),
                icon: const Icon(Icons.refresh, size: 16),
                label: const Text('Retry'),
              ),
            ],
          ),
        ),
      );
    }
    if (posts.isEmpty) {
      return Card(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.xl),
          child: Column(
            children: [
              Icon(
                Icons.article_outlined,
                size: 32,
                color: theme.colorScheme.onSurfaceVariant,
              ),
              const SizedBox(height: AppSpacing.sm),
              Text('No posts yet', style: theme.textTheme.titleSmall),
              const SizedBox(height: AppSpacing.xs),
              Text(
                'Posts you share on MiNet will appear here.',
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
            ],
          ),
        ),
      );
    }
    return Column(
      children: [
        for (final post in posts)
          Padding(
            key: ValueKey<int>(post.id),
            padding: const EdgeInsets.only(bottom: AppSpacing.sm),
            child: ConnectedPostCard(postId: post.id),
          ),
        if (page.loading)
          const Padding(
            padding: EdgeInsets.all(AppSpacing.md),
            child: Center(child: CircularProgressIndicator(strokeWidth: 2)),
          ),
        if (page.error != null) ...[
          Text(
            page.error!,
            textAlign: TextAlign.center,
            style: theme.textTheme.bodySmall,
          ),
          TextButton(
            onPressed: page.loading ? null : () => page.load(more: true),
            child: const Text('Retry'),
          ),
        ],
        if (page.hasMore)
          OutlinedButton(
            onPressed: page.loading ? null : () => page.load(more: true),
            child: const Text('Load more posts'),
          ),
      ],
    );
  }

  Widget _buildPostCard(ThemeData theme, UserPostSummary post) {
    final created = DateFormatter.formatRelative(post.dateCreated);
    final imageUrl = AppConfig.resolveMediaUrl(post.imageUrl);
    final segments = CodeBlockParser.parse(post.content);
    final metaLabel = <String>[
      if (created.isNotEmpty) created,
      if (post.isEdited) 'Edited',
    ].join(' · ');

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.xs,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                if (metaLabel.isNotEmpty)
                  Text(
                    metaLabel,
                    style: theme.textTheme.labelSmall?.merge(
                      AppTheme.tabularStyle,
                    ),
                  ),
                if (post.isPrivate)
                  Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(
                        Icons.lock_outline,
                        size: 13,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                      const SizedBox(width: 2),
                      Text('Private', style: theme.textTheme.labelSmall),
                    ],
                  ),
                if (post.language != null && post.language!.trim().isNotEmpty)
                  LanguageBadge(
                    language: post.language!,
                    label: post.languageLabel,
                  ),
              ],
            ),
            if (post.repoFullName != null &&
                post.repoFullName!.trim().isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              Container(
                padding: const EdgeInsets.symmetric(
                  horizontal: AppSpacing.sm,
                  vertical: AppSpacing.xs,
                ),
                decoration: BoxDecoration(
                  color: theme.colorScheme.surfaceContainerHighest,
                  borderRadius: BorderRadius.circular(8),
                  border: Border.all(color: theme.colorScheme.outline),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Icon(
                      Icons.book_outlined,
                      size: 14,
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                    const SizedBox(width: AppSpacing.xs),
                    Flexible(
                      child: Text(
                        post.repoFullName!,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppTheme.monoStyle.copyWith(
                          fontSize: 12,
                          color: theme.colorScheme.onSurface,
                        ),
                      ),
                    ),
                  ],
                ),
              ),
            ],
            if (segments.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              for (int i = 0; i < segments.length; i++) ...[
                if (i > 0) const SizedBox(height: AppSpacing.sm),
                if (segments[i].isCode)
                  _ProfileCodeBlock(segment: segments[i])
                else
                  Text(
                    segments[i].text,
                    maxLines: 6,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.bodyMedium,
                  ),
              ],
            ],
            if (imageUrl != null) ...[
              const SizedBox(height: AppSpacing.md),
              ClipRRect(
                borderRadius: BorderRadius.circular(8),
                child: ConstrainedBox(
                  constraints: const BoxConstraints(maxHeight: 200),
                  child: SizedBox(
                    width: double.infinity,
                    child: Image.network(
                      imageUrl,
                      fit: BoxFit.cover,
                      errorBuilder: (_, _, _) => Container(
                        height: 120,
                        color: theme.colorScheme.surfaceContainerHighest,
                        alignment: Alignment.center,
                        child: Icon(
                          Icons.broken_image_outlined,
                          color: theme.colorScheme.onSurfaceVariant,
                        ),
                      ),
                    ),
                  ),
                ),
              ),
            ],
            const SizedBox(height: AppSpacing.md),
            Row(
              children: [
                Icon(
                  Icons.favorite_outline,
                  size: 15,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(width: AppSpacing.xs),
                Text(
                  '${post.likesCount}',
                  style: theme.textTheme.labelSmall?.merge(
                    AppTheme.tabularStyle,
                  ),
                ),
                const SizedBox(width: AppSpacing.lg),
                Icon(
                  Icons.mode_comment_outlined,
                  size: 15,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(width: AppSpacing.xs),
                Text(
                  '${post.commentsCount}',
                  style: theme.textTheme.labelSmall?.merge(
                    AppTheme.tabularStyle,
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _ProfileCodeBlock extends StatelessWidget {
  final ContentSegment segment;

  const _ProfileCodeBlock({required this.segment});

  Future<void> _copyCode(BuildContext context) async {
    await Clipboard.setData(ClipboardData(text: segment.text));
    if (!context.mounted) return;
    final messenger = ScaffoldMessenger.maybeOf(context);
    messenger?.hideCurrentSnackBar();
    messenger?.showSnackBar(
      const SnackBar(
        content: Text('Code copied'),
        duration: Duration(seconds: 2),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final langLabel = (segment.language != null && segment.language!.isNotEmpty)
        ? segment.language!
        : 'code';
    final dotColor = AppTheme.languageDotColor(segment.language);

    return Container(
      width: double.infinity,
      decoration: BoxDecoration(
        color: AppPalette.codeBg,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: AppPalette.darkBorder),
      ),
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Container(
            padding: const EdgeInsets.symmetric(
              horizontal: AppSpacing.md,
              vertical: 6,
            ),
            decoration: const BoxDecoration(
              color: AppPalette.codeHeaderBg,
              border: Border(bottom: BorderSide(color: AppPalette.darkBorder)),
            ),
            child: Row(
              children: [
                Container(
                  width: 7,
                  height: 7,
                  decoration: BoxDecoration(
                    color: dotColor,
                    shape: BoxShape.circle,
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                Expanded(
                  child: Text(
                    langLabel,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: AppTheme.monoStyle.copyWith(
                      fontSize: 11,
                      fontWeight: FontWeight.w500,
                      color: AppPalette.codeMuted,
                    ),
                  ),
                ),
                Material(
                  color: Colors.transparent,
                  child: InkWell(
                    onTap: () => _copyCode(context),
                    borderRadius: BorderRadius.circular(6),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 6,
                        vertical: 2,
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          const Icon(
                            Icons.content_copy_outlined,
                            size: 13,
                            color: AppPalette.codeMuted,
                          ),
                          const SizedBox(width: AppSpacing.xs),
                          Text(
                            'Copy',
                            style: AppTheme.monoStyle.copyWith(
                              fontSize: 11,
                              fontWeight: FontWeight.w500,
                              color: AppPalette.codeMuted,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.all(AppSpacing.md),
            child: Text(
              segment.text,
              style: AppTheme.monoStyle.copyWith(
                fontSize: 12.5,
                height: 1.5,
                color: AppPalette.codeInk,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
