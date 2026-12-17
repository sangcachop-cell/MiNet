import 'package:flutter/gestures.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/storage/token_storage.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/code_block_parser.dart';
import '../../../core/utils/code_syntax_highlighter.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/language_dot.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/post_models.dart';

enum _PostMenuAction { edit, toggleVisibility, delete, report }

class PostCard extends StatelessWidget {
  final PostItem post;
  final int? currentUserId;
  final VoidCallback? onLike;
  final VoidCallback? onFavorite;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;
  final VoidCallback? onToggleVisibility;
  final VoidCallback? onReport;
  final Future<PostComment?> Function(String content)? onAddComment;
  final Future<void> Function(int commentId)? onDeleteComment;
  final Future<PostItem> Function()? onLoadComments;
  final ValueChanged<PostAuthor>? onCommentAuthorTap;
  final VoidCallback? onAuthorTap;
  final ValueChanged<String>? onHashtagTap;

  const PostCard({
    super.key,
    required this.post,
    this.currentUserId,
    this.onLike,
    this.onFavorite,
    this.onEdit,
    this.onDelete,
    this.onToggleVisibility,
    this.onReport,
    this.onAddComment,
    this.onDeleteComment,
    this.onLoadComments,
    this.onCommentAuthorTap,
    this.onAuthorTap,
    this.onHashtagTap,
  });

  List<PopupMenuEntry<_PostMenuAction>> _buildMenuItems(BuildContext context) {
    final theme = Theme.of(context);
    final items = <PopupMenuEntry<_PostMenuAction>>[];

    if (post.isOwner) {
      if (onEdit != null) {
        items.add(
          const PopupMenuItem<_PostMenuAction>(
            value: _PostMenuAction.edit,
            child: _MenuItemRow(icon: Icons.edit_outlined, label: 'Edit post'),
          ),
        );
      }
      if (onToggleVisibility != null) {
        items.add(
          PopupMenuItem<_PostMenuAction>(
            value: _PostMenuAction.toggleVisibility,
            child: _MenuItemRow(
              icon: post.isPrivate ? Icons.public_outlined : Icons.lock_outline,
              label: post.isPrivate ? 'Make public' : 'Make private',
            ),
          ),
        );
      }
      if (onDelete != null) {
        items.add(
          PopupMenuItem<_PostMenuAction>(
            value: _PostMenuAction.delete,
            child: _MenuItemRow(
              icon: Icons.delete_outline,
              label: 'Delete post',
              color: theme.colorScheme.error,
            ),
          ),
        );
      }
    } else if (onReport != null) {
      items.add(
        const PopupMenuItem<_PostMenuAction>(
          value: _PostMenuAction.report,
          child: _MenuItemRow(icon: Icons.flag_outlined, label: 'Report post'),
        ),
      );
    }

    return items;
  }

  void _handleMenuAction(_PostMenuAction action) {
    switch (action) {
      case _PostMenuAction.edit:
        onEdit?.call();
      case _PostMenuAction.toggleVisibility:
        onToggleVisibility?.call();
      case _PostMenuAction.delete:
        onDelete?.call();
      case _PostMenuAction.report:
        onReport?.call();
    }
  }

  void _openCommentsSheet(BuildContext context) {
    final theme = Theme.of(context);
    showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: theme.colorScheme.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(16)),
      ),
      builder: (_) => _CommentsSheet(
        post: post,
        currentUserId: currentUserId,
        onAddComment: onAddComment,
        onDeleteComment: onDeleteComment,
        onLoadComments: onLoadComments,
        onCommentAuthorTap: onCommentAuthorTap,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final segments = CodeBlockParser.parse(post.content);
    final resolvedImage = AppConfig.resolveMediaUrl(post.imageUrl);
    final menuItems = _buildMenuItems(context);

    final relativeTime = DateFormatter.formatRelative(post.dateCreated);
    final timestampLabel = post.isEdited && relativeTime.isNotEmpty
        ? '$relativeTime · Edited'
        : (post.isEdited ? 'Edited' : relativeTime);

    final authorName = post.author.name.trim().isNotEmpty
        ? post.author.name.trim()
        : 'User';

    return Material(
      color: theme.colorScheme.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(12),
        side: BorderSide(color: theme.colorScheme.outline),
      ),
      clipBehavior: Clip.antiAlias,
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.lg),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.center,
              children: [
                Expanded(
                  child: InkWell(
                    onTap: onAuthorTap,
                    borderRadius: BorderRadius.circular(8),
                    child: Padding(
                      padding: const EdgeInsets.symmetric(vertical: 2),
                      child: Row(
                        children: [
                          UserAvatar(
                            name: authorName,
                            imageUrl: post.author.profilePictureUrl,
                            radius: 18,
                          ),
                          const SizedBox(width: AppSpacing.md),
                          Expanded(
                            child: Column(
                              crossAxisAlignment: CrossAxisAlignment.start,
                              children: [
                                Text(
                                  authorName,
                                  maxLines: 1,
                                  overflow: TextOverflow.ellipsis,
                                  style: theme.textTheme.titleSmall?.copyWith(
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                                if (timestampLabel.isNotEmpty || post.isPrivate)
                                  Padding(
                                    padding: const EdgeInsets.only(top: 2),
                                    child: Row(
                                      children: [
                                        if (timestampLabel.isNotEmpty)
                                          Flexible(
                                            child: Text(
                                              timestampLabel,
                                              maxLines: 1,
                                              overflow: TextOverflow.ellipsis,
                                              style: theme.textTheme.bodySmall,
                                            ),
                                          ),
                                        if (post.isPrivate) ...[
                                          if (timestampLabel.isNotEmpty)
                                            const SizedBox(width: 6),
                                          Tooltip(
                                            message: 'Private post',
                                            child: Icon(
                                              Icons.lock_outline,
                                              size: 13,
                                              color: theme
                                                  .colorScheme
                                                  .onSurfaceVariant,
                                            ),
                                          ),
                                        ],
                                      ],
                                    ),
                                  ),
                              ],
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                ),
                if (post.language != null &&
                    post.language!.trim().isNotEmpty) ...[
                  const SizedBox(width: AppSpacing.sm),
                  LanguageBadge(
                    language: post.language!,
                    label: post.languageLabel,
                  ),
                ],
                if (menuItems.isNotEmpty) ...[
                  const SizedBox(width: AppSpacing.xs),
                  PopupMenuButton<_PostMenuAction>(
                    tooltip: 'Post options',
                    onSelected: _handleMenuAction,
                    itemBuilder: _buildMenuItems,
                    padding: EdgeInsets.zero,
                    constraints: const BoxConstraints(
                      minWidth: 32,
                      minHeight: 32,
                    ),
                    icon: Icon(
                      Icons.more_horiz,
                      size: 20,
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ],
            ),
            if (segments.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              for (var i = 0; i < segments.length; i++) ...[
                if (i > 0) const SizedBox(height: AppSpacing.sm),
                if (segments[i].isCode)
                  _CodeBlockCard(segment: segments[i])
                else
                  _HashtagText(
                    text: segments[i].text,
                    style: theme.textTheme.bodyLarge,
                    onHashtagTap: onHashtagTap,
                  ),
              ],
            ],
            if (resolvedImage != null) ...[
              const SizedBox(height: AppSpacing.md),
              _PostImageFrame(
                imageUrl: resolvedImage,
                requireAuth: post.isPrivate,
              ),
            ],
            if (post.repoShare != null) ...[
              const SizedBox(height: AppSpacing.md),
              _RepoShareCard(repo: post.repoShare!),
            ],
            const SizedBox(height: AppSpacing.md),
            const Divider(height: 1),
            const SizedBox(height: AppSpacing.sm),
            Row(
              children: [
                _PostActionButton(
                  icon: post.isLikedByMe
                      ? Icons.favorite
                      : Icons.favorite_border,
                  count: post.likesCount,
                  activeColor: post.isLikedByMe
                      ? theme.colorScheme.error
                      : null,
                  tooltip: 'Like',
                  onTap: onLike,
                ),
                const SizedBox(width: AppSpacing.sm),
                _PostActionButton(
                  icon: Icons.chat_bubble_outline,
                  count: post.commentsCount,
                  tooltip: 'Comments',
                  onTap: () => _openCommentsSheet(context),
                ),
                const SizedBox(width: AppSpacing.sm),
                _PostActionButton(
                  icon: post.isFavoritedByMe
                      ? Icons.bookmark
                      : Icons.bookmark_border,
                  count: post.favoritesCount,
                  activeColor: post.isFavoritedByMe
                      ? theme.colorScheme.primary
                      : null,
                  tooltip: 'Save',
                  onTap: onFavorite,
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}

class _MenuItemRow extends StatelessWidget {
  final IconData icon;
  final String label;
  final Color? color;

  const _MenuItemRow({required this.icon, required this.label, this.color});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final effectiveColor = color ?? theme.colorScheme.onSurface;
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 18, color: effectiveColor),
        const SizedBox(width: AppSpacing.sm),
        Text(
          label,
          style: theme.textTheme.bodyMedium?.copyWith(color: effectiveColor),
        ),
      ],
    );
  }
}

class _CodeBlockCard extends StatelessWidget {
  final ContentSegment segment;

  const _CodeBlockCard({required this.segment});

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
            child: Text.rich(
              CodeSyntaxHighlighter.format(
                segment.text,
                AppTheme.monoStyle.copyWith(
                  fontSize: 12.5,
                  height: 1.5,
                  color: AppPalette.codeInk,
                ),
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _HashtagText extends StatefulWidget {
  final String text;
  final TextStyle? style;
  final ValueChanged<String>? onHashtagTap;

  const _HashtagText({
    required this.text,
    this.style,
    this.onHashtagTap,
  });

  @override
  State<_HashtagText> createState() => _HashtagTextState();
}

class _HashtagTextState extends State<_HashtagText> {
  static final RegExp _hashtagPattern = RegExp(r'(^|\s)(#[A-Za-z0-9_]+)');
  final List<TapGestureRecognizer> _recognizers = [];

  @override
  void dispose() {
    _clearRecognizers();
    super.dispose();
  }

  void _clearRecognizers() {
    for (final recognizer in _recognizers) {
      recognizer.dispose();
    }
    _recognizers.clear();
  }

  @override
  Widget build(BuildContext context) {
    _clearRecognizers();
    final onTap = widget.onHashtagTap;
    if (onTap == null || !widget.text.contains('#')) {
      return Text(widget.text, style: widget.style);
    }

    final matches = _hashtagPattern.allMatches(widget.text).toList();
    if (matches.isEmpty) {
      return Text(widget.text, style: widget.style);
    }

    final theme = Theme.of(context);
    final hashtagStyle = (widget.style ?? theme.textTheme.bodyLarge)?.copyWith(
      color: theme.colorScheme.primary,
      fontWeight: FontWeight.w500,
    );
    final spans = <InlineSpan>[];
    var cursor = 0;

    for (final match in matches) {
      final leadingSpace = match.group(1) ?? '';
      final hashtag = match.group(2)!;
      final tagStart = match.start + leadingSpace.length;
      if (tagStart > cursor) {
        spans.add(TextSpan(text: widget.text.substring(cursor, tagStart)));
      }
      final recognizer = TapGestureRecognizer()..onTap = () => onTap(hashtag);
      _recognizers.add(recognizer);
      spans.add(
        TextSpan(
          text: hashtag,
          style: hashtagStyle,
          recognizer: recognizer,
        ),
      );
      cursor = match.end;
    }

    if (cursor < widget.text.length) {
      spans.add(TextSpan(text: widget.text.substring(cursor)));
    }

    return Text.rich(TextSpan(style: widget.style, children: spans));
  }
}

class _PostImageFrame extends StatelessWidget {
  final String imageUrl;
  final bool requireAuth;

  const _PostImageFrame({required this.imageUrl, this.requireAuth = false});

  bool _isSameOriginPostImage() {
    final uri = Uri.tryParse(imageUrl);
    final base = Uri.tryParse(AppConfig.baseUrl);
    if (uri == null || base == null) return false;
    return uri.scheme == base.scheme &&
        uri.host == base.host &&
        uri.port == base.port &&
        uri.path.toLowerCase().startsWith('/images/posts/');
  }

  Map<String, String>? _buildHeaders(String? token) {
    if (!requireAuth || token == null || token.isEmpty || !_isSameOriginPostImage()) {
      return null;
    }
    return {'Authorization': 'Bearer $token'};
  }

  void _openFullscreen(BuildContext context, Map<String, String>? headers) {
    showDialog<void>(
      context: context,
      builder: (dialogContext) => Dialog.fullscreen(
        backgroundColor: Colors.black,
        child: Stack(
          children: [
            Center(
              child: InteractiveViewer(
                minScale: 0.8,
                maxScale: 4.0,
                child: Image.network(
                  imageUrl,
                  headers: headers,
                  fit: BoxFit.contain,
                ),
              ),
            ),
            Positioned(
              top: 16,
              right: 16,
              child: SafeArea(
                child: IconButton.filled(
                  tooltip: 'Close image',
                  onPressed: () => Navigator.of(dialogContext).pop(),
                  icon: const Icon(Icons.close),
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildFrame(BuildContext context, Map<String, String>? headers) {
    final theme = Theme.of(context);
    return GestureDetector(
      onTap: () => _openFullscreen(context, headers),
      child: Container(
        width: double.infinity,
        decoration: BoxDecoration(
          color: theme.colorScheme.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(10),
          border: Border.all(color: theme.colorScheme.outline),
        ),
        clipBehavior: Clip.antiAlias,
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxHeight: 320),
          child: Image.network(
            imageUrl,
            headers: headers,
            width: double.infinity,
            fit: BoxFit.cover,
            loadingBuilder: (context, child, loadingProgress) {
              if (loadingProgress == null) return child;
              return const SizedBox(
                height: 180,
                child: Center(
                  child: SizedBox(
                    width: 20,
                    height: 20,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  ),
                ),
              );
            },
            errorBuilder: (context, _, _) {
              return SizedBox(
                height: 132,
                child: Center(
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(
                        Icons.broken_image_outlined,
                        size: 24,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                      const SizedBox(height: AppSpacing.xs),
                      Text(
                        'Image unavailable',
                        style: theme.textTheme.bodySmall,
                      ),
                    ],
                  ),
                ),
              );
            },
          ),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    if (!requireAuth || !_isSameOriginPostImage()) {
      return _buildFrame(context, null);
    }
    final storage = context.read<TokenStorage?>();
    if (storage == null) {
      return _buildFrame(context, null);
    }
    return FutureBuilder<String?>(
      future: storage.readAccessToken(),
      builder: (context, snapshot) {
        if (snapshot.connectionState == ConnectionState.waiting) {
          return const SizedBox(
            height: 180,
            child: Center(
              child: SizedBox(
                width: 20,
                height: 20,
                child: CircularProgressIndicator(strokeWidth: 2),
              ),
            ),
          );
        }
        return _buildFrame(context, _buildHeaders(snapshot.data));
      },
    );
  }
}

class _RepoShareCard extends StatelessWidget {
  final PostRepoShare repo;

  const _RepoShareCard({required this.repo});

  Future<void> _openRepo(BuildContext context) async {
    final uri = Uri.tryParse(repo.repoHtmlUrl.trim());
    if (uri == null || (uri.scheme != 'https' && uri.scheme != 'http')) {
      return;
    }

    try {
      final launched = await launchUrl(
        uri,
        mode: LaunchMode.externalApplication,
      );
      if (!launched && context.mounted) {
        ScaffoldMessenger.maybeOf(context)?.showSnackBar(
          const SnackBar(content: Text('Unable to open repository')),
        );
      }
    } catch (_) {
      if (!context.mounted) return;
      ScaffoldMessenger.maybeOf(context)?.showSnackBar(
        const SnackBar(content: Text('Unable to open repository')),
      );
    }
  }

  static String _formatCount(int value) {
    if (value >= 1000000) {
      final compact = (value / 1000000).toStringAsFixed(1);
      return compact.endsWith('.0')
          ? '${compact.substring(0, compact.length - 2)}M'
          : '${compact}M';
    }
    if (value >= 1000) {
      final compact = (value / 1000).toStringAsFixed(1);
      return compact.endsWith('.0')
          ? '${compact.substring(0, compact.length - 2)}k'
          : '${compact}k';
    }
    return value.toString();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final ownerLabel = repo.repoFullName.contains('/')
        ? repo.repoFullName.split('/').first
        : repo.repoFullName;

    return Material(
      color: theme.colorScheme.surfaceContainerHighest.withValues(alpha: 0.5),
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(10),
        side: BorderSide(color: theme.colorScheme.outline),
      ),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: () => _openRepo(context),
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.md),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  UserAvatar(
                    name: ownerLabel,
                    imageUrl: repo.ownerAvatarUrl,
                    radius: 10,
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Expanded(
                    child: Text(
                      repo.repoFullName,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTheme.monoStyle.copyWith(
                        fontSize: 13,
                        fontWeight: FontWeight.w600,
                        color: theme.colorScheme.primary,
                      ),
                    ),
                  ),
                  const SizedBox(width: AppSpacing.sm),
                  Icon(
                    Icons.open_in_new,
                    size: 15,
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                ],
              ),
              if (repo.description != null &&
                  repo.description!.trim().isNotEmpty) ...[
                const SizedBox(height: AppSpacing.sm),
                Text(
                  repo.description!.trim(),
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                  style: theme.textTheme.bodySmall?.copyWith(
                    fontSize: 13,
                    height: 1.4,
                  ),
                ),
              ],
              const SizedBox(height: AppSpacing.sm),
              Wrap(
                spacing: AppSpacing.md,
                runSpacing: AppSpacing.xs,
                crossAxisAlignment: WrapCrossAlignment.center,
                children: [
                  if (repo.language != null && repo.language!.trim().isNotEmpty)
                    LanguageBadge(language: repo.language!),
                  _MetricChip(
                    icon: Icons.star_border,
                    label: _formatCount(repo.stars),
                  ),
                  _MetricChip(
                    icon: Icons.call_split,
                    label: _formatCount(repo.forks),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _MetricChip extends StatelessWidget {
  final IconData icon;
  final String label;

  const _MetricChip({required this.icon, required this.label});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 15, color: theme.colorScheme.onSurfaceVariant),
        const SizedBox(width: AppSpacing.xs),
        Text(
          label,
          style: AppTheme.tabularStyle.copyWith(
            fontSize: 12,
            fontWeight: FontWeight.w500,
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
      ],
    );
  }
}

class _PostActionButton extends StatelessWidget {
  final IconData icon;
  final int count;
  final Color? activeColor;
  final String tooltip;
  final VoidCallback? onTap;

  const _PostActionButton({
    required this.icon,
    required this.count,
    this.activeColor,
    required this.tooltip,
    this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final color = activeColor ?? theme.colorScheme.onSurfaceVariant;

    return Tooltip(
      message: tooltip,
      child: Material(
        color: Colors.transparent,
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(8),
          child: Padding(
            padding: const EdgeInsets.symmetric(
              horizontal: AppSpacing.sm,
              vertical: 6,
            ),
            child: Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                Icon(icon, size: 19, color: color),
                const SizedBox(width: 6),
                Text(
                  count.toString(),
                  style: AppTheme.tabularStyle.copyWith(
                    fontSize: 13,
                    fontWeight: FontWeight.w500,
                    color: color,
                  ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}

class _CommentsSheet extends StatefulWidget {
  final PostItem post;
  final int? currentUserId;
  final Future<PostComment?> Function(String content)? onAddComment;
  final Future<void> Function(int commentId)? onDeleteComment;
  final Future<PostItem> Function()? onLoadComments;
  final ValueChanged<PostAuthor>? onCommentAuthorTap;

  const _CommentsSheet({
    required this.post,
    this.currentUserId,
    this.onAddComment,
    this.onDeleteComment,
    this.onLoadComments,
    this.onCommentAuthorTap,
  });

  @override
  State<_CommentsSheet> createState() => _CommentsSheetState();
}

class _CommentsSheetState extends State<_CommentsSheet> {
  late List<PostComment> _comments;
  final TextEditingController _controller = TextEditingController();
  final Set<int> _deletingIds = {};
  bool _isSubmitting = false;
  bool _isLoading = false;
  String? _loadError;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _comments = List<PostComment>.from(widget.post.comments);
    _controller.addListener(_inputChanged);
    _loadComments();
  }

  void _inputChanged() {
    if (mounted) setState(() {});
  }

  Future<void> _loadComments() async {
    final loader = widget.onLoadComments;
    if (loader == null || _isLoading) return;
    setState(() {
      _isLoading = true;
      _loadError = null;
    });
    try {
      final fresh = await loader();
      if (!mounted) return;
      setState(() {
        _comments = List<PostComment>.from(fresh.comments);
      });
    } catch (error) {
      if (!mounted) return;
      setState(() {
        _loadError = error is ApiException
            ? error.message
            : 'Unable to load comments.';
      });
    } finally {
      if (mounted) {
        setState(() {
          _isLoading = false;
        });
      }
    }
  }

  @override
  void dispose() {
    _controller.removeListener(_inputChanged);
    _controller.dispose();
    super.dispose();
  }

  bool _canDeleteComment(PostComment comment) {
    if (widget.onDeleteComment == null) return false;
    if (widget.post.isOwner) return true;
    if (widget.currentUserId != null &&
        comment.author.id == widget.currentUserId) {
      return true;
    }
    return false;
  }

  Future<void> _submitComment() async {
    final handler = widget.onAddComment;
    if (handler == null || _isSubmitting || _isLoading || _loadError != null) {
      return;
    }

    final text = _controller.text.trim();
    if (text.isEmpty) return;

    setState(() {
      _isSubmitting = true;
      _errorText = null;
    });

    try {
      final created = await handler(text);
      if (!mounted) return;
      setState(() {
        if (created != null) {
          _comments = [..._comments, created];
        }
        _controller.clear();
        _isSubmitting = false;
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _isSubmitting = false;
        _errorText = e is ApiException ? e.message : 'Unable to post comment.';
      });
    }
  }

  Future<void> _deleteComment(int commentId) async {
    final handler = widget.onDeleteComment;
    if (handler == null ||
        _deletingIds.contains(commentId) ||
        _isLoading ||
        _loadError != null) {
      return;
    }
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Delete comment?'),
        content: const Text('This comment will be permanently deleted.'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Cancel'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Delete'),
          ),
        ],
      ),
    );
    if (!mounted || confirmed != true) return;

    setState(() {
      _deletingIds.add(commentId);
      _errorText = null;
    });

    try {
      await handler(commentId);
      if (!mounted) return;
      setState(() {
        _deletingIds.remove(commentId);
        _comments = _comments.where((c) => c.id != commentId).toList();
      });
    } catch (e) {
      if (!mounted) return;
      setState(() {
        _deletingIds.remove(commentId);
        _errorText = e is ApiException
            ? e.message
            : 'Unable to delete comment.';
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final bottomInset = MediaQuery.viewInsetsOf(context).bottom;
    final maxHeight = MediaQuery.sizeOf(context).height * 0.78;

    return Padding(
      padding: EdgeInsets.only(bottom: bottomInset),
      child: ConstrainedBox(
        constraints: BoxConstraints(maxHeight: maxHeight),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const SizedBox(height: AppSpacing.sm),
            Container(
              width: 36,
              height: 4,
              decoration: BoxDecoration(
                color: theme.colorScheme.outline,
                borderRadius: BorderRadius.circular(2),
              ),
            ),
            Padding(
              padding: const EdgeInsets.fromLTRB(
                AppSpacing.lg,
                AppSpacing.sm,
                AppSpacing.sm,
                AppSpacing.sm,
              ),
              child: Row(
                children: [
                  Text('Comments', style: theme.textTheme.titleMedium),
                  const SizedBox(width: AppSpacing.sm),
                  Text(
                    _comments.length.toString(),
                    style: AppTheme.tabularStyle.copyWith(
                      fontSize: 13,
                      fontWeight: FontWeight.w500,
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                  const Spacer(),
                  IconButton(
                    onPressed: () => Navigator.of(context).pop(),
                    icon: const Icon(Icons.close, size: 20),
                    tooltip: 'Close',
                  ),
                ],
              ),
            ),
            const Divider(height: 1),
            if (_errorText != null)
              Container(
                width: double.infinity,
                padding: const EdgeInsets.symmetric(
                  horizontal: AppSpacing.lg,
                  vertical: AppSpacing.sm,
                ),
                color: theme.colorScheme.error.withValues(alpha: 0.08),
                child: Text(
                  _errorText!,
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.error,
                  ),
                ),
              ),
            Flexible(
              child: _isLoading
                  ? const Padding(
                      padding: EdgeInsets.all(32),
                      child: CircularProgressIndicator(),
                    )
                  : _loadError != null
                  ? Padding(
                      padding: const EdgeInsets.all(AppSpacing.lg),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Text(_loadError!),
                          TextButton(
                            onPressed: _loadComments,
                            child: const Text('Retry'),
                          ),
                        ],
                      ),
                    )
                  : _comments.isEmpty
                  ? Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.xxl,
                        vertical: 36,
                      ),
                      child: Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Icon(
                            Icons.chat_bubble_outline,
                            size: 28,
                            color: theme.colorScheme.onSurfaceVariant,
                          ),
                          const SizedBox(height: AppSpacing.sm),
                          Text(
                            'No comments yet',
                            style: theme.textTheme.titleSmall,
                          ),
                          const SizedBox(height: AppSpacing.xs),
                          Text(
                            'Start the discussion below.',
                            style: theme.textTheme.bodySmall,
                          ),
                        ],
                      ),
                    )
                  : ListView.separated(
                      shrinkWrap: true,
                      padding: const EdgeInsets.all(AppSpacing.lg),
                      itemCount: _comments.length,
                      separatorBuilder: (_, _) =>
                          const SizedBox(height: AppSpacing.md),
                      itemBuilder: (context, index) {
                        final comment = _comments[index];
                        final authorName = comment.author.name.trim().isNotEmpty
                            ? comment.author.name.trim()
                            : 'User';
                        final isDeleting = _deletingIds.contains(comment.id);

                        return Row(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            InkWell(
                              onTap: widget.onCommentAuthorTap == null
                                  ? null
                                  : () => widget.onCommentAuthorTap!(
                                      comment.author,
                                    ),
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
                                          onTap:
                                              widget.onCommentAuthorTap == null
                                              ? null
                                              : () =>
                                                    widget.onCommentAuthorTap!(
                                                      comment.author,
                                                    ),
                                          child: Text(
                                            authorName,
                                            maxLines: 1,
                                            overflow: TextOverflow.ellipsis,
                                            style: theme.textTheme.titleSmall
                                                ?.copyWith(
                                                  fontWeight: FontWeight.w600,
                                                ),
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: AppSpacing.sm),
                                      Text(
                                        DateFormatter.formatRelative(
                                          comment.dateCreated,
                                        ),
                                        style: theme.textTheme.bodySmall,
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: AppSpacing.xs),
                                  Text(
                                    comment.content,
                                    style: theme.textTheme.bodyMedium,
                                  ),
                                ],
                              ),
                            ),
                            if (_canDeleteComment(comment))
                              isDeleting
                                  ? const Padding(
                                      padding: EdgeInsets.all(8),
                                      child: SizedBox(
                                        width: 14,
                                        height: 14,
                                        child: CircularProgressIndicator(
                                          strokeWidth: 2,
                                        ),
                                      ),
                                    )
                                  : IconButton(
                                      onPressed: () =>
                                          _deleteComment(comment.id),
                                      icon: Icon(
                                        Icons.delete_outline,
                                        size: 18,
                                        color:
                                            theme.colorScheme.onSurfaceVariant,
                                      ),
                                      tooltip: 'Delete comment',
                                      visualDensity: VisualDensity.compact,
                                    ),
                          ],
                        );
                      },
                    ),
            ),
            if (widget.onAddComment != null) ...[
              const Divider(height: 1),
              Padding(
                padding: const EdgeInsets.all(AppSpacing.md),
                child: Row(
                  crossAxisAlignment: CrossAxisAlignment.end,
                  children: [
                    Expanded(
                      child: TextField(
                        controller: _controller,
                        enabled:
                            !_isLoading && _loadError == null && !_isSubmitting,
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
                      valueListenable: _controller,
                      builder: (context, value, _) {
                        final canSend =
                            !_isSubmitting &&
                            !_isLoading &&
                            _loadError == null &&
                            value.text.trim().isNotEmpty;
                        return FilledButton(
                          onPressed: canSend ? _submitComment : null,
                          style: FilledButton.styleFrom(
                            minimumSize: const Size(44, 44),
                            padding: EdgeInsets.zero,
                          ),
                          child: _isSubmitting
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
            ],
          ],
        ),
      ),
    );
  }
}
