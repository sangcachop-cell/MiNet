import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../auth/providers/auth_provider.dart';
import '../../social/screens/user_profile_screen.dart';
import '../models/post_models.dart';
import '../providers/feed_provider.dart';
import '../widgets/connected_post_card.dart';

class PostDetailScreen extends StatefulWidget {
  final int postId;
  const PostDetailScreen({super.key, required this.postId});
  @override
  State<PostDetailScreen> createState() => _PostDetailScreenState();
}

class _PostDetailScreenState extends State<PostDetailScreen> {
  final _commentController = TextEditingController();
  final Set<int> _deletingIds = <int>{};
  bool _loading = true;
  bool _submitting = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
  }

  @override
  void dispose() {
    _commentController.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    if (!mounted) return;
    if (isAdminSession(context)) {
      setState(() => _loading = false);
      return;
    }
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      await context.read<FeedProvider>().loadPost(widget.postId);
    } catch (e) {
      if (mounted) {
        _error =
            e is ApiException && (e.statusCode == 403 || e.statusCode == 404)
            ? 'This post is no longer available or you do not have access.'
            : e is ApiException
            ? e.message
            : 'Unable to load this post. Try again.';
      }
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _submitComment() async {
    final text = _commentController.text.trim();
    if (text.isEmpty || _submitting) return;
    setState(() => _submitting = true);
    try {
      await context.read<FeedProvider>().addComment(widget.postId, text);
      if (mounted) _commentController.clear();
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException ? e.message : 'Unable to post comment.',
            ),
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  Future<void> _deleteComment(int commentId) async {
    if (_deletingIds.contains(commentId)) return;
    setState(() => _deletingIds.add(commentId));
    try {
      await context.read<FeedProvider>().deleteComment(widget.postId, commentId);
    } catch (e) {
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException ? e.message : 'Unable to delete comment.',
            ),
          ),
        );
      }
    } finally {
      if (mounted) setState(() => _deletingIds.remove(commentId));
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final store = context.watch<FeedProvider>();
    final currentUserId = context.watch<AuthProvider>().currentUser?.id;
    final post = store.postById(widget.postId);
    final isAdmin = isAdminSession(context);

    return Scaffold(
      appBar: AppBar(title: const Text('Post')),
      body: isAdmin
          ? const AdminPortalNotice.fullTab(sectionName: 'Posts')
          : Column(
              children: [
                Expanded(
                  child: RefreshIndicator(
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
                        ] else if (post != null) ...[
                          ConnectedPostCard(
                            postId: widget.postId,
                            showDetails: false,
                          ),
                          const SizedBox(height: 16),
                          Row(
                            children: [
                              Text(
                                'Comments',
                                style: theme.textTheme.titleMedium,
                              ),
                              const SizedBox(width: 8),
                              Text(
                                '${post.comments.length}',
                                style: theme.textTheme.bodySmall,
                              ),
                            ],
                          ),
                          const SizedBox(height: 12),
                          if (post.comments.isEmpty && !_loading)
                            Padding(
                              padding: const EdgeInsets.symmetric(vertical: 16),
                              child: Text(
                                'No comments yet. Start the discussion below.',
                                style: theme.textTheme.bodySmall,
                              ),
                            )
                          else
                            for (final comment in post.comments)
                              _InlineCommentTile(
                                comment: comment,
                                canDelete:
                                    post.isOwner ||
                                    (currentUserId != null &&
                                        comment.author.id == currentUserId),
                                isDeleting: _deletingIds.contains(comment.id),
                                onDelete: () => _deleteComment(comment.id),
                                onAuthorTap: () => Navigator.of(context).push(
                                  MaterialPageRoute<void>(
                                    builder: (_) => UserProfileScreen(
                                      userId: comment.author.id,
                                    ),
                                  ),
                                ),
                              ),
                        ] else if (!_loading)
                          const Text('This post is no longer available.'),
                      ],
                    ),
                  ),
                ),
                if (post != null && _error == null) ...[
                  const Divider(height: 1),
                  SafeArea(
                    top: false,
                    child: Padding(
                      padding: const EdgeInsets.all(AppSpacing.md),
                      child: Row(
                        crossAxisAlignment: CrossAxisAlignment.end,
                        children: [
                          Expanded(
                            child: TextField(
                              controller: _commentController,
                              enabled: !_submitting,
                              minLines: 1,
                              maxLines: 3,
                              maxLength: 2000,
                              textInputAction: TextInputAction.send,
                              onSubmitted: (_) => _submitComment(),
                              decoration: const InputDecoration(
                                hintText: 'Write a comment',
                                counterText: '',
                              ),
                            ),
                          ),
                          const SizedBox(width: AppSpacing.sm),
                          ValueListenableBuilder<TextEditingValue>(
                            valueListenable: _commentController,
                            builder: (context, value, _) {
                              final canSend =
                                  !_submitting && value.text.trim().isNotEmpty;
                              return FilledButton(
                                onPressed: canSend ? _submitComment : null,
                                style: FilledButton.styleFrom(
                                  minimumSize: const Size(44, 44),
                                  padding: EdgeInsets.zero,
                                ),
                                child: _submitting
                                    ? SizedBox(
                                        width: 16,
                                        height: 16,
                                        child: CircularProgressIndicator(
                                          strokeWidth: 2,
                                          color: theme.colorScheme.onPrimary,
                                        ),
                                      )
                                    : Semantics(
                                        label: 'Send comment',
                                        child: const Icon(
                                          Icons.send_outlined,
                                          size: 18,
                                        ),
                                      ),
                              );
                            },
                          ),
                        ],
                      ),
                    ),
                  ),
                ],
              ],
            ),
    );
  }
}

class _InlineCommentTile extends StatelessWidget {
  final PostComment comment;
  final bool canDelete;
  final bool isDeleting;
  final VoidCallback onDelete;
  final VoidCallback onAuthorTap;

  const _InlineCommentTile({
    required this.comment,
    required this.canDelete,
    required this.isDeleting,
    required this.onDelete,
    required this.onAuthorTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final authorName = comment.author.name.trim().isNotEmpty
        ? comment.author.name.trim()
        : 'User';
    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.md),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          InkWell(
            onTap: onAuthorTap,
            child: UserAvatar(
              name: authorName,
              imageUrl: comment.author.profilePictureUrl,
              radius: 15,
            ),
          ),
          const SizedBox(width: AppSpacing.md),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    Flexible(
                      child: InkWell(
                        onTap: onAuthorTap,
                        child: Text(
                          authorName,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.titleSmall?.copyWith(
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(width: AppSpacing.sm),
                    Text(
                      DateFormatter.formatRelative(comment.dateCreated),
                      style: theme.textTheme.bodySmall,
                    ),
                  ],
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(comment.content, style: theme.textTheme.bodyMedium),
              ],
            ),
          ),
          if (canDelete)
            isDeleting
                ? const Padding(
                    padding: EdgeInsets.all(8),
                    child: SizedBox(
                      width: 14,
                      height: 14,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    ),
                  )
                : IconButton(
                    onPressed: onDelete,
                    icon: Icon(
                      Icons.delete_outline,
                      size: 18,
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                    tooltip: 'Delete comment',
                    visualDensity: VisualDensity.compact,
                  ),
        ],
      ),
    );
  }
}
