import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../auth/providers/auth_provider.dart';
import '../../social/screens/search_screen.dart';
import '../../social/screens/user_profile_screen.dart';
import '../models/post_models.dart';
import '../providers/feed_provider.dart';
import '../screens/post_detail_screen.dart';
import 'create_post_sheet.dart';
import 'post_card.dart';

/// All post surfaces use the same actions and canonical data by ID.
class ConnectedPostCard extends StatelessWidget {
  final int postId;
  final bool showDetails;
  final ValueChanged<PostAuthor>? onAuthorTap;
  final ValueChanged<String>? onHashtagTap;
  const ConnectedPostCard({
    super.key,
    required this.postId,
    this.showDetails = true,
    this.onAuthorTap,
    this.onHashtagTap,
  });

  Future<void> _run(
    BuildContext context,
    Future<void> Function() action,
  ) async {
    try {
      await action();
    } catch (e) {
      if (context.mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              e is ApiException
                  ? e.message
                  : 'Unable to complete this action. Try again.',
            ),
          ),
        );
      }
    }
  }

  Future<bool> _confirm(
    BuildContext context,
    String title,
    String message,
    String action,
  ) async =>
      await showDialog<bool>(
        context: context,
        builder: (dialog) => AlertDialog(
          title: Text(title),
          content: Text(message),
          actions: [
            TextButton(
              onPressed: () => Navigator.pop(dialog, false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              onPressed: () => Navigator.pop(dialog, true),
              child: Text(action),
            ),
          ],
        ),
      ) ==
      true;

  @override
  Widget build(BuildContext context) {
    final post = context.select<FeedProvider, PostItem?>(
      (s) => s.postById(postId),
    );
    if (post == null) return const SizedBox.shrink();
    final store = context.read<FeedProvider>();
    void openAuthor(PostAuthor author) {
      if (onAuthorTap != null) {
        onAuthorTap!(author);
        return;
      }
      Navigator.of(context).push(
        MaterialPageRoute<void>(
          builder: (_) => UserProfileScreen(userId: author.id),
        ),
      );
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        PostCard(
          post: post,
          currentUserId: context.read<AuthProvider>().currentUser?.id,
          onAuthorTap: () => openAuthor(post.author),
          onCommentAuthorTap: openAuthor,
          onHashtagTap: (tag) {
            if (onHashtagTap != null) {
              onHashtagTap!(tag);
              return;
            }
            Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) => SearchScreen(hashtag: tag),
              ),
            );
          },
          onLoadComments: () => store.loadPost(post.id),
          onLike: () => _run(context, () async {
            await store.toggleLike(post.id);
          }),
          onFavorite: () => _run(context, () async {
            await store.toggleFavorite(post.id);
          }),
          onAddComment: (text) => store.addComment(post.id, text),
          onDeleteComment: (id) => store.deleteComment(post.id, id),
          onEdit: post.isOwner
              ? () => CreatePostSheet.show(
                  context,
                  initialContent: post.content,
                  isEditing: true,
                  onSubmit:
                      ({
                        required content,
                        filePath,
                        fileBytes,
                        fileName,
                      }) async {
                        await store.updatePost(post.id, content);
                      },
                )
              : null,
          onToggleVisibility: post.isOwner
              ? () => _run(context, () async {
                  await store.toggleVisibility(post.id);
                })
              : null,
          onDelete: post.isOwner
              ? () async {
                  if (await _confirm(
                        context,
                        'Delete post',
                        'This post will be removed from MiNet.',
                        'Delete',
                      ) &&
                      context.mounted) {
                    await _run(context, () => store.deletePost(post.id));
                  }
                }
              : null,
          onReport: !post.isOwner
              ? () async {
                  if (await _confirm(
                        context,
                        'Report post',
                        'Report this post for moderator review?',
                        'Report',
                      ) &&
                      context.mounted) {
                    await _run(context, () => store.reportPost(post.id));
                  }
                }
              : null,
        ),
        if (showDetails)
          Align(
            alignment: Alignment.centerRight,
            child: TextButton(
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => PostDetailScreen(postId: postId),
                ),
              ),
              child: const Text('View post'),
            ),
          ),
      ],
    );
  }
}
