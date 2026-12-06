import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/language_dot.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../auth/models/auth_models.dart';
import '../../auth/providers/auth_provider.dart';
import '../../chat/providers/chat_provider.dart';
import '../../chat/screens/chat_room_screen.dart';
import '../../feed/providers/feed_provider.dart';
import '../../feed/widgets/connected_post_card.dart';
import '../models/parity_models.dart';
import '../providers/post_collection_controller.dart';
import '../providers/social_provider.dart';
import '../services/social_repository.dart';

class UserProfileScreen extends StatefulWidget {
  final int userId;
  final Future<void> Function(int userId)? onStartChat;
  const UserProfileScreen({super.key, required this.userId, this.onStartChat});
  @override
  State<UserProfileScreen> createState() => _UserProfileScreenState();
}

class _UserProfileScreenState extends State<UserProfileScreen> {
  PublicUserProfile? _profile;
  PostCollectionController? _posts;
  bool _loading = false, _busy = false;
  String? _error;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      final repo = context.read<SocialRepository>();
      _posts = PostCollectionController(
        store: context.read<FeedProvider>(),
        userId: widget.userId,
        fetch: (skip) => repo.getUserPosts(widget.userId, skip: skip),
      )..addListener(_changed);
      _load();
    });
  }

  void _changed() {
    if (mounted) setState(() {});
  }

  @override
  void dispose() {
    _posts?.removeListener(_changed);
    _posts?.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    if (!mounted) return;
    setState(() {
      _loading = true;
      _error = null;
    });
    final auth = context.read<AuthProvider>();
    final sessionUser = auth.currentUser?.id;
    try {
      final profile = await context.read<SocialRepository>().getUserProfile(
        widget.userId,
      );
      if (!mounted || auth.currentUser?.id != sessionUser) return;
      _profile = profile;
      await _posts?.load();
    } catch (e) {
      if (mounted) {
        _error = e is ApiException ? e.message : 'Unable to load this profile.';
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _relationship(String action) async {
    final profile = _profile;
    if (profile == null || _busy) return;
    if (action == 'remove') {
      final confirm = await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: const Text('Remove friend'),
          content: const Text('Remove this person from your friends?'),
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
      if (confirm != true || !mounted) return;
    }
    setState(() => _busy = true);
    try {
      final social = context.read<SocialProvider>();
      switch (action) {
        case 'send':
          await social.sendFriendRequest(widget.userId);
        case 'accept':
          await social.acceptRequest(profile.pendingRequestId!);
        case 'reject':
          await social.rejectRequest(profile.pendingRequestId!);
        case 'cancel':
          await social.cancelRequest(profile.pendingRequestId!);
        case 'remove':
          await social.removeFriend(profile.friendshipId!);
      }
      if (mounted) await _load();
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException
                  ? e.message
                  : 'Unable to update friendship. Refresh and try again.',
            ),
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _message() async {
    if (widget.onStartChat != null) {
      await widget.onStartChat!(widget.userId);
      return;
    }
    final currentUserId = context.read<AuthProvider>().currentUser?.id;
    if (currentUserId == null) return;
    try {
      final conversation = await context.read<ChatProvider>().startPrivateChat(
        widget.userId,
      );
      if (!mounted) return;
      await Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (_) => ChatRoomScreen(
            conversation: conversation,
            currentUserId: currentUserId,
          ),
        ),
      );
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException
                  ? e.message
                  : 'Unable to open this conversation.',
            ),
          ),
        );
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final profile = _profile;
    final posts = _posts;
    return Scaffold(
      appBar: AppBar(title: const Text('Developer profile')),
      body: isAdminSession(context, listen: true)
          ? const AdminPortalNotice.fullTab(sectionName: 'User profiles')
          : RefreshIndicator(
              onRefresh: _load,
              child: ListView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.all(16),
                children: [
                  if (_loading) const LinearProgressIndicator(),
                  if (_error != null) ...[
                    Text(_error!),
                    TextButton(
                      onPressed: _load,
                      child: const Text('Try again'),
                    ),
                  ],
                  if (profile != null) ...[
                    DeveloperProfileHeader(profile: profile.profile),
                    Padding(
                      padding: const EdgeInsets.symmetric(vertical: 12),
                      child: Text(
                        '${profile.postsCount} posts · ${profile.friendsCount} friends',
                      ),
                    ),
                    if (profile.relationshipStatus != 'self')
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          if (profile.relationshipStatus == 'none')
                            FilledButton(
                              onPressed: _busy
                                  ? null
                                  : () => _relationship('send'),
                              child: const Text('Add friend'),
                            ),
                          if (profile.relationshipStatus == 'requestSent')
                            OutlinedButton(
                              onPressed:
                                  _busy || profile.pendingRequestId == null
                                  ? null
                                  : () => _relationship('cancel'),
                              child: const Text('Cancel request'),
                            ),
                          if (profile.relationshipStatus ==
                              'requestReceived') ...[
                            FilledButton(
                              onPressed:
                                  _busy || profile.pendingRequestId == null
                                  ? null
                                  : () => _relationship('accept'),
                              child: const Text('Accept request'),
                            ),
                            OutlinedButton(
                              onPressed:
                                  _busy || profile.pendingRequestId == null
                                  ? null
                                  : () => _relationship('reject'),
                              child: const Text('Decline'),
                            ),
                          ],
                          if (profile.relationshipStatus == 'friends')
                            OutlinedButton(
                              onPressed: _busy || profile.friendshipId == null
                                  ? null
                                  : () => _relationship('remove'),
                              child: const Text('Remove friend'),
                            ),
                          OutlinedButton.icon(
                            onPressed: _busy ? null : _message,
                            icon: const Icon(Icons.chat_bubble_outline),
                            label: const Text('Message'),
                          ),
                        ],
                      ),
                    const SizedBox(height: 16),
                    if (posts != null) PostCollectionBody(controller: posts),
                  ],
                ],
              ),
            ),
    );
  }
}

class DeveloperProfileHeader extends StatelessWidget {
  final UserProfile profile;
  const DeveloperProfileHeader({super.key, required this.profile});
  @override
  Widget build(BuildContext context) => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              UserAvatar(
                name: profile.name,
                imageUrl: profile.profilePictureUrl,
                radius: 28,
              ),
              const SizedBox(width: 16),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      profile.name,
                      style: Theme.of(context).textTheme.titleLarge,
                    ),
                    if (profile.userName?.isNotEmpty ?? false)
                      Text(
                        profile.userName!.contains('@')
                            ? profile.userName!
                            : '@${profile.userName}',
                      ),
                  ],
                ),
              ),
            ],
          ),
          if (profile.bio?.isNotEmpty ?? false)
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Text(profile.bio!),
            ),
          if (profile.gitHubLogin?.isNotEmpty ?? false) ...[
            TextButton.icon(
              onPressed: () async {
                final uri = Uri(
                  scheme: 'https',
                  host: 'github.com',
                  pathSegments: [profile.gitHubLogin!],
                );
                try {
                  await launchUrl(uri, mode: LaunchMode.externalApplication);
                } catch (_) {
                  /* Browser may block external navigation. */
                }
              },
              icon: const Icon(Icons.code),
              label: Text('github.com/${profile.gitHubLogin}'),
            ),
            Text(
              'Public GitHub metadata · synced ${DateFormatter.formatRelative(profile.gitHubSyncedAt)}',
              style: Theme.of(context).textTheme.bodySmall,
            ),
          ] else
            const Padding(
              padding: EdgeInsets.only(top: 12),
              child: Text('No public GitHub metadata synced.'),
            ),
          if (profile.languages.isNotEmpty)
            Padding(
              padding: const EdgeInsets.only(top: 12),
              child: Wrap(
                spacing: 8,
                runSpacing: 8,
                children: profile.languages
                    .map(
                      (l) => LanguageBadge(
                        language: l.language,
                        count: l.repoCount,
                      ),
                    )
                    .toList(),
              ),
            ),
        ],
      ),
    ),
  );
}

class PostCollectionBody extends StatelessWidget {
  final PostCollectionController controller;
  const PostCollectionBody({super.key, required this.controller});
  @override
  Widget build(BuildContext context) {
    final posts = controller.posts;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        for (final post in posts)
          Padding(
            padding: const EdgeInsets.only(bottom: 12),
            child: ConnectedPostCard(key: ValueKey(post.id), postId: post.id),
          ),
        if (controller.loading)
          const Center(child: CircularProgressIndicator(strokeWidth: 2)),
        if (controller.error != null) ...[
          Text(controller.error!),
          TextButton(
            onPressed: () => controller.load(more: controller.loaded),
            child: const Text('Try again'),
          ),
        ],
        if (!controller.loading && controller.error == null && posts.isEmpty)
          const Padding(
            padding: EdgeInsets.symmetric(vertical: 24),
            child: Text('No posts to show yet.', textAlign: TextAlign.center),
          ),
        if (controller.hasMore)
          OutlinedButton(
            onPressed: controller.loading
                ? null
                : () => controller.load(more: true),
            child: const Text('Load more posts'),
          ),
      ],
    );
  }
}
