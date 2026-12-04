import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../models/post_models.dart';
import '../providers/feed_provider.dart';
import '../widgets/create_post_sheet.dart';
import '../widgets/post_card.dart';

class FeedScreen extends StatefulWidget {
  final int? currentUserId;
  final void Function(PostAuthor author)? onAuthorTap;

  const FeedScreen({
    super.key,
    this.currentUserId,
    this.onAuthorTap,
  });

  @override
  State<FeedScreen> createState() => _FeedScreenState();
}

class _FeedScreenState extends State<FeedScreen> {
  final ScrollController _scrollController = ScrollController();

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      final provider = context.read<FeedProvider>();
      if (!provider.hasLoaded && !provider.isLoading) {
        provider.loadInitial();
      }
    });
  }

  @override
  void dispose() {
    _scrollController.removeListener(_onScroll);
    _scrollController.dispose();
    super.dispose();
  }

  void _onScroll() {
    if (isAdminSession(context) || !_scrollController.hasClients) return;
    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 320) {
      context.read<FeedProvider>().loadMore();
    }
  }

  void _showSnack(String message) {
    if (!mounted) return;
    final messenger = ScaffoldMessenger.maybeOf(context);
    messenger?.hideCurrentSnackBar();
    messenger?.showSnackBar(
      SnackBar(
        content: Text(message),
        duration: const Duration(seconds: 2),
      ),
    );
  }

  String _errorText(Object error, String fallback) {
    return error is ApiException ? error.message : fallback;
  }

  Future<void> _openCreatePostSheet() async {
    final provider = context.read<FeedProvider>();
    final created = await CreatePostSheet.show(
      context,
      onSubmit: ({
        required String content,
        String? filePath,
        List<int>? fileBytes,
        String? fileName,
      }) async {
        await provider.createPost(
          content: content,
          filePath: filePath,
          fileBytes: fileBytes,
          fileName: fileName,
        );
      },
    );
    if (created == true && mounted) {
      _showSnack('Post published');
    }
  }

  Future<void> _openEditPostSheet(PostItem post) async {
    final provider = context.read<FeedProvider>();
    final updated = await CreatePostSheet.show(
      context,
      initialContent: post.content,
      isEditing: true,
      onSubmit: ({
        required String content,
        String? filePath,
        List<int>? fileBytes,
        String? fileName,
      }) async {
        await provider.updatePost(post.id, content);
      },
    );
    if (updated == true && mounted) {
      _showSnack('Post updated');
    }
  }

  Future<void> _handleLike(PostItem post) async {
    try {
      await context.read<FeedProvider>().toggleLike(post.id);
    } catch (e) {
      _showSnack(_errorText(e, 'Unable to update like.'));
    }
  }

  Future<void> _handleFavorite(PostItem post) async {
    try {
      await context.read<FeedProvider>().toggleFavorite(post.id);
    } catch (e) {
      _showSnack(_errorText(e, 'Unable to update saved state.'));
    }
  }

  Future<void> _handleToggleVisibility(PostItem post) async {
    try {
      final updated =
          await context.read<FeedProvider>().toggleVisibility(post.id);
      _showSnack(
        updated.isPrivate ? 'Post set to private' : 'Post set to public',
      );
    } catch (e) {
      _showSnack(_errorText(e, 'Unable to update post visibility.'));
    }
  }

  Future<void> _handleDelete(PostItem post) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Delete post'),
        content: const Text('This post will be removed from the feed.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(dialogContext).pop(true),
            style: FilledButton.styleFrom(
              backgroundColor: Theme.of(dialogContext).colorScheme.error,
              foregroundColor: Theme.of(dialogContext).colorScheme.onError,
            ),
            child: const Text('Delete'),
          ),
        ],
      ),
    );

    if (confirmed != true || !mounted) return;

    try {
      await context.read<FeedProvider>().deletePost(post.id);
      _showSnack('Post deleted');
    } catch (e) {
      _showSnack(_errorText(e, 'Unable to delete post.'));
    }
  }

  Future<void> _handleReport(PostItem post) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Report post'),
        content: const Text('Report this post for moderator review.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Report'),
          ),
        ],
      ),
    );

    if (confirmed != true || !mounted) return;

    try {
      await context.read<FeedProvider>().reportPost(post.id);
      _showSnack('Post reported');
    } catch (e) {
      _showSnack(_errorText(e, 'Unable to report post.'));
    }
  }

  @override
  Widget build(BuildContext context) {
    final isAdmin = isAdminSession(context, listen: true);
    if (isAdmin) {
      return Scaffold(
        appBar: AppBar(
          title: const Text('Feed'),
        ),
        body: const AdminPortalNotice.fullTab(sectionName: 'Feed'),
      );
    }

    final provider = context.watch<FeedProvider>();

    return Scaffold(
      appBar: AppBar(
        title: const Text('Feed'),
        actions: [
          IconButton(
            onPressed: _openCreatePostSheet,
            icon: const Icon(Icons.add_box_outlined),
            tooltip: 'New post',
          ),
          const SizedBox(width: AppSpacing.xs),
        ],
      ),
      body: Column(
        children: [
          _LanguageFilterBar(
            languages: provider.languages,
            selectedLanguage: provider.selectedLanguage,
            onSelect: (lang) => provider.selectLanguage(lang),
          ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () => provider.loadInitial(),
              child: _buildBody(context, provider),
            ),
          ),
        ],
      ),
    );
  }

  Widget _buildBody(BuildContext context, FeedProvider provider) {
    if (provider.isLoading && provider.posts.isEmpty) {
      return const Center(
        child: CircularProgressIndicator(strokeWidth: 2.2),
      );
    }

    if (provider.errorMessage != null && provider.posts.isEmpty) {
      return _FeedMessageState(
        icon: Icons.error_outline,
        title: 'Unable to load feed',
        subtitle: provider.errorMessage!,
        actionLabel: 'Try again',
        onAction: () => provider.loadInitial(),
      );
    }

    if (provider.posts.isEmpty) {
      final filtered = provider.selectedLanguage != null;
      return _FeedMessageState(
        icon: Icons.article_outlined,
        title: filtered ? 'No posts for this language' : 'No posts yet',
        subtitle: filtered
            ? 'Switch to another language filter or share a new post.'
            : 'Share an update, code snippet, or repository.',
        actionLabel: filtered ? 'Show all posts' : 'New post',
        usePrimaryAction: !filtered,
        onAction: filtered
            ? () => provider.selectLanguage(null)
            : _openCreatePostSheet,
      );
    }

    final showLoadMoreError =
        !provider.isLoadingMore && provider.errorMessage != null;
    final hasFooter = provider.isLoadingMore || showLoadMoreError;

    return ListView.separated(
      controller: _scrollController,
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(AppSpacing.lg),
      itemCount: provider.posts.length + (hasFooter ? 1 : 0),
      separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.md),
      itemBuilder: (context, index) {
        if (index >= provider.posts.length) {
          if (provider.isLoadingMore) {
            return const Padding(
              padding: EdgeInsets.symmetric(vertical: AppSpacing.lg),
              child: Center(
                child: SizedBox(
                  width: 20,
                  height: 20,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
              ),
            );
          }

          return _PaginationErrorFooter(
            message: provider.errorMessage!,
            onRetry: () => provider.loadMore(),
          );
        }

        final post = provider.posts[index];
        return PostCard(
          key: ValueKey<int>(post.id),
          post: post,
          currentUserId: widget.currentUserId,
          onLike: () => _handleLike(post),
          onFavorite: () => _handleFavorite(post),
          onEdit: post.isOwner ? () => _openEditPostSheet(post) : null,
          onDelete: post.isOwner ? () => _handleDelete(post) : null,
          onToggleVisibility:
              post.isOwner ? () => _handleToggleVisibility(post) : null,
          onReport: !post.isOwner ? () => _handleReport(post) : null,
          onAddComment: (content) =>
              context.read<FeedProvider>().addComment(post.id, content),
          onDeleteComment: (commentId) =>
              context.read<FeedProvider>().deleteComment(post.id, commentId),
          onAuthorTap: widget.onAuthorTap != null
              ? () => widget.onAuthorTap!(post.author)
              : null,
        );
      },
    );
  }
}

class _LanguageFilterBar extends StatelessWidget {
  final List<FeedLanguageFacet> languages;
  final String? selectedLanguage;
  final ValueChanged<String?> onSelect;

  const _LanguageFilterBar({
    required this.languages,
    required this.selectedLanguage,
    required this.onSelect,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Container(
      width: double.infinity,
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        border: Border(
          bottom: BorderSide(color: theme.colorScheme.outline),
        ),
      ),
      child: SingleChildScrollView(
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsets.symmetric(
          horizontal: AppSpacing.lg,
          vertical: AppSpacing.sm,
        ),
        child: Row(
          children: [
            _FilterChipPill(
              label: 'All posts',
              selected: selectedLanguage == null,
              onTap: () => onSelect(null),
            ),
            for (final facet in languages) ...[
              const SizedBox(width: AppSpacing.sm),
              _FilterChipPill(
                label: facet.label,
                count: facet.count,
                dotColor: AppTheme.languageDotColor(facet.language),
                selected: selectedLanguage == facet.language,
                onTap: () => onSelect(facet.language),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _FilterChipPill extends StatelessWidget {
  final String label;
  final int? count;
  final Color? dotColor;
  final bool selected;
  final VoidCallback onTap;

  const _FilterChipPill({
    required this.label,
    this.count,
    this.dotColor,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final bgColor = selected
        ? theme.colorScheme.primary.withValues(alpha: 0.12)
        : theme.colorScheme.surfaceContainerHighest;
    final borderColor =
        selected ? theme.colorScheme.primary : theme.colorScheme.outline;
    final textColor =
        selected ? theme.colorScheme.primary : theme.colorScheme.onSurfaceVariant;

    return Material(
      color: bgColor,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(8),
        side: BorderSide(color: borderColor),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (dotColor != null) ...[
                Container(
                  width: 7,
                  height: 7,
                  decoration: BoxDecoration(
                    color: dotColor,
                    shape: BoxShape.circle,
                  ),
                ),
                const SizedBox(width: 6),
              ],
              Text(
                label,
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
                  color: textColor,
                ),
              ),
              if (count != null) ...[
                const SizedBox(width: 6),
                Text(
                  count.toString(),
                  style: AppTheme.tabularStyle.copyWith(
                    fontSize: 11,
                    fontWeight: FontWeight.w500,
                    color: textColor.withValues(alpha: 0.8),
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
    );
  }
}

class _FeedMessageState extends StatelessWidget {
  final IconData icon;
  final String title;
  final String subtitle;
  final String actionLabel;
  final bool usePrimaryAction;
  final VoidCallback onAction;

  const _FeedMessageState({
    required this.icon,
    required this.title,
    required this.subtitle,
    required this.actionLabel,
    this.usePrimaryAction = false,
    required this.onAction,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return LayoutBuilder(
      builder: (context, constraints) => SingleChildScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        child: ConstrainedBox(
          constraints: BoxConstraints(minHeight: constraints.maxHeight),
          child: Center(
            child: Padding(
              padding: const EdgeInsets.all(AppSpacing.xxl),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Icon(
                    icon,
                    size: 32,
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                  const SizedBox(height: AppSpacing.md),
                  Text(
                    title,
                    textAlign: TextAlign.center,
                    style: theme.textTheme.titleMedium,
                  ),
                  const SizedBox(height: AppSpacing.xs),
                  Text(
                    subtitle,
                    textAlign: TextAlign.center,
                    style: theme.textTheme.bodySmall?.copyWith(fontSize: 13),
                  ),
                  const SizedBox(height: AppSpacing.lg),
                  if (usePrimaryAction)
                    FilledButton(
                      onPressed: onAction,
                      child: Text(actionLabel),
                    )
                  else
                    OutlinedButton(
                      onPressed: onAction,
                      child: Text(actionLabel),
                    ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _PaginationErrorFooter extends StatelessWidget {
  final String message;
  final VoidCallback onRetry;

  const _PaginationErrorFooter({
    required this.message,
    required this.onRetry,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Container(
      padding: const EdgeInsets.symmetric(
        horizontal: AppSpacing.md,
        vertical: AppSpacing.sm,
      ),
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Row(
        children: [
          Icon(
            Icons.error_outline,
            size: 18,
            color: theme.colorScheme.error,
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Text(
              message,
              style: theme.textTheme.bodySmall,
            ),
          ),
          TextButton(
            onPressed: onRetry,
            child: const Text('Retry'),
          ),
        ],
      ),
    );
  }
}
