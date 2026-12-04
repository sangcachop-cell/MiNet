import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/code_block_parser.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/language_dot.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/social_models.dart';
import '../providers/social_provider.dart';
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
  });

  @override
  State<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends State<ProfileScreen> {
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

  Future<void> _loadProfileDetails({bool force = false}) async {
    final isAdmin = isAdminSession(context);
    final social = context.read<SocialProvider>();
    final tasks = <Future<void>>[];
    if (!isAdmin &&
        (force || (!social.hasLoadedPosts && !social.isLoadingPosts))) {
      tasks.add(social.loadMyPosts(widget.userId));
    }
    if (force || (!social.hasLoadedDevices && !social.isLoadingDevices)) {
      tasks.add(social.loadDevices());
    }
    if (tasks.isNotEmpty) {
      await Future.wait(tasks);
    }
  }

  Future<void> _handleRefresh() async {
    final tasks = <Future<void>>[
      _loadProfileDetails(force: true),
    ];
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
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => const FriendsScreen(),
      ),
    );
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
      final launched =
          await launchUrl(uri, mode: LaunchMode.externalApplication);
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
          content: const Text(
            'Sign out of this MiNet account on this device.',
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

  Future<void> _showRegisterDeviceDialog() async {
    final socialProvider = context.read<SocialProvider>();
    await showDialog<void>(
      context: context,
      builder: (_) => _RegisterDeviceDialog(socialProvider: socialProvider),
    );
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
    final isAdmin = isAdminSession(context, listen: true);
    final social = context.watch<SocialProvider>();
    final devices = social.devices;
    final posts = social.myPosts;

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
            const SizedBox(height: AppSpacing.lg),
            _buildDevicesCard(theme, social, devices),
            const SizedBox(height: AppSpacing.lg),
            _buildPostsSectionHeader(theme, posts.length, isAdmin: isAdmin),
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
                            '@$handle',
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
              Text(
                bioText,
                style: theme.textTheme.bodyMedium,
              ),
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
                    style: theme.textTheme.titleSmall?.merge(
                      AppTheme.tabularStyle,
                    ).copyWith(fontWeight: FontWeight.w600),
                  ),
                ),
                TextButton.icon(
                  onPressed: _showRegisterDeviceDialog,
                  icon: const Icon(Icons.add, size: 16),
                  label: const Text('Register'),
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
    final label = (device.deviceName != null &&
            device.deviceName!.trim().isNotEmpty)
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
              Text(
                'No posts yet',
                style: theme.textTheme.titleSmall,
              ),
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

class _RegisterDeviceDialog extends StatefulWidget {
  final SocialProvider socialProvider;

  const _RegisterDeviceDialog({required this.socialProvider});

  @override
  State<_RegisterDeviceDialog> createState() => _RegisterDeviceDialogState();
}

class _RegisterDeviceDialogState extends State<_RegisterDeviceDialog> {
  final TextEditingController _tokenController = TextEditingController();
  final TextEditingController _nameController = TextEditingController();
  String _selectedPlatform = 'android';
  String? _errorText;
  bool _submitting = false;

  @override
  void dispose() {
    _tokenController.dispose();
    _nameController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final token = _tokenController.text.trim();
    if (token.length < 10) {
      setState(() {
        _errorText = 'Device token must be at least 10 characters.';
      });
      return;
    }

    setState(() {
      _submitting = true;
      _errorText = null;
    });

    try {
      await widget.socialProvider.registerDeviceToken(
        token,
        _selectedPlatform,
        deviceName: _nameController.text.trim(),
      );
      if (!mounted) return;
      Navigator.of(context).pop();
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _errorText = e.message;
        _submitting = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _errorText = e.toString();
        _submitting = false;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return AlertDialog(
      title: const Text('Register push device'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'Register an FCM device token to receive push notifications.',
              style: theme.textTheme.bodySmall,
            ),
            const SizedBox(height: AppSpacing.md),
            TextField(
              controller: _tokenController,
              maxLength: 512,
              decoration: const InputDecoration(
                labelText: 'Device token',
                hintText: 'FCM registration token',
                counterText: '',
              ),
            ),
            const SizedBox(height: AppSpacing.md),
            SegmentedButton<String>(
              showSelectedIcon: false,
              segments: const [
                ButtonSegment(value: 'android', label: Text('Android')),
                ButtonSegment(value: 'ios', label: Text('iOS')),
                ButtonSegment(value: 'web', label: Text('Web')),
              ],
              selected: <String>{_selectedPlatform},
              onSelectionChanged: _submitting
                  ? null
                  : (selection) {
                      if (selection.isNotEmpty) {
                        setState(() => _selectedPlatform = selection.first);
                      }
                    },
            ),
            const SizedBox(height: AppSpacing.md),
            TextField(
              controller: _nameController,
              maxLength: 120,
              decoration: const InputDecoration(
                labelText: 'Device name (optional)',
                hintText: 'Pixel 8',
                counterText: '',
              ),
            ),
            if (_errorText != null) ...[
              const SizedBox(height: AppSpacing.sm),
              Text(
                _errorText!,
                style: theme.textTheme.bodySmall?.copyWith(
                  color: theme.colorScheme.error,
                ),
              ),
            ],
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: _submitting ? null : _submit,
          child: _submitting
              ? SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(
                    strokeWidth: 2,
                    color: theme.colorScheme.onPrimary,
                  ),
                )
              : const Text('Register'),
        ),
      ],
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
              border: Border(
                bottom: BorderSide(color: AppPalette.darkBorder),
              ),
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
