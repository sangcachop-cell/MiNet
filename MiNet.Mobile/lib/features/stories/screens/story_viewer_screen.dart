import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/story_models.dart';
import '../providers/stories_provider.dart';

class StoryViewerScreen extends StatefulWidget {
  final int storyId;
  final StoriesProvider provider;
  final ValueChanged<StoryAuthor>? onAuthorTap;

  const StoryViewerScreen({
    super.key,
    required this.storyId,
    required this.provider,
    this.onAuthorTap,
  });

  @override
  State<StoryViewerScreen> createState() => _StoryViewerScreenState();
}

class _StoryViewerScreenState extends State<StoryViewerScreen> {
  late final int _generation = widget.provider.sessionGeneration;
  late int _currentStoryId = widget.storyId;
  late final PageController _pageController;
  Timer? _expiryTimer;
  String? _error;
  final Map<int, int> _imageAttempts = {};

  @override
  void initState() {
    super.initState();
    final initialStories = widget.provider.items;
    final initialIndex = initialStories.indexWhere(
      (s) => s.id == _currentStoryId,
    );
    _pageController = PageController(
      initialPage: initialIndex >= 0 ? initialIndex : 0,
    );
    _expiryTimer = Timer.periodic(const Duration(seconds: 30), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    _expiryTimer?.cancel();
    _pageController.dispose();
    super.dispose();
  }

  void _goToPage(int targetIndex, List<StoryItem> stories) {
    if (targetIndex < 0 || targetIndex >= stories.length) return;
    setState(() {
      _currentStoryId = stories[targetIndex].id;
      _error = null;
    });
    if (_pageController.hasClients) {
      unawaited(
        _pageController.animateToPage(
          targetIndex,
          duration: const Duration(milliseconds: 220),
          curve: Curves.easeOutCubic,
        ),
      );
    }
  }

  Future<void> _delete(StoryItem story, int currentIndex) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Delete story?'),
        content: const Text('This story will no longer be visible.'),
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
    if (!mounted ||
        confirmed != true ||
        widget.provider.sessionGeneration != _generation ||
        !widget.provider.canDelete(story)) {
      return;
    }
    setState(() {
      _error = null;
    });
    try {
      final removed = await widget.provider.delete(story);
      if (!mounted ||
          !removed ||
          widget.provider.sessionGeneration != _generation) {
        return;
      }
      final remaining = widget.provider.items;
      if (remaining.isEmpty) {
        Navigator.pop(context);
        return;
      }
      final nextIndex = currentIndex.clamp(0, remaining.length - 1);
      setState(() {
        _currentStoryId = remaining[nextIndex].id;
      });
      if (_pageController.hasClients) {
        _pageController.jumpToPage(nextIndex);
      }
    } catch (error) {
      if (mounted && widget.provider.sessionGeneration == _generation) {
        setState(() {
          _error = error is ApiException
              ? error.message
              : 'Unable to delete story. Please try again.';
        });
      }
    }
  }

  Widget _buildStoryImage(StoryItem story) {
    final attempt = _imageAttempts[story.id] ?? 0;
    final resolvedUrl = AppConfig.resolveMediaUrl(story.imageUrl)!;
    return Center(
      child: InteractiveViewer(
        // Disable single-finger pan so horizontal swipe cleanly advances PageView.
        panEnabled: false,
        minScale: 1,
        maxScale: 3,
        child: Image.network(
          resolvedUrl,
          key: ValueKey('${story.id}:$attempt'),
          fit: BoxFit.contain,
          loadingBuilder: (_, child, progress) => progress == null
              ? child
              : const Center(child: CircularProgressIndicator(strokeWidth: 2)),
          errorBuilder: (_, _, _) => Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              const Icon(Icons.broken_image_outlined, size: 40),
              const SizedBox(height: AppSpacing.sm),
              const Text('Unable to load story image.'),
              TextButton(
                onPressed: () async {
                  await NetworkImage(resolvedUrl).evict();
                  if (mounted) {
                    setState(() {
                      _imageAttempts[story.id] = attempt + 1;
                    });
                  }
                },
                child: const Text('Retry image'),
              ),
            ],
          ),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: widget.provider,
    builder: (context, _) {
      final validSession = widget.provider.sessionGeneration == _generation;
      final stories = validSession ? widget.provider.items : const <StoryItem>[];
      final currentIndex = stories.indexWhere((s) => s.id == _currentStoryId);
      final story = currentIndex >= 0 ? stories[currentIndex] : null;

      if (story == null) {
        return Scaffold(
          appBar: AppBar(title: const Text('Story')),
          body: const Center(child: Text('This story is no longer available.')),
        );
      }

      final theme = Theme.of(context);
      final deleting = widget.provider.isDeleting(story.id);
      final hasPrev = currentIndex > 0;
      final hasNext = currentIndex < stories.length - 1;
      final authorStories = stories
          .where((s) => s.author.id == story.author.id)
          .toList();
      final authorIndex = authorStories
          .indexWhere((s) => s.id == story.id)
          .clamp(0, authorStories.isEmpty ? 0 : authorStories.length - 1);
      final showAuthorProgress = authorStories.length > 1;
      final authorHeader = Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          UserAvatar(
            name: story.author.name,
            imageUrl: story.author.profilePictureUrl,
            radius: 17,
          ),
          const SizedBox(width: AppSpacing.sm),
          Flexible(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              mainAxisSize: MainAxisSize.min,
              children: [
                Text(
                  story.author.name,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                ),
                Text(
                  DateFormatter.formatRelative(story.dateCreated),
                  style: theme.textTheme.bodySmall,
                ),
              ],
            ),
          ),
        ],
      );

      return CallbackShortcuts(
        bindings: {
          const SingleActivator(LogicalKeyboardKey.arrowLeft): () {
            if (hasPrev) _goToPage(currentIndex - 1, stories);
          },
          const SingleActivator(LogicalKeyboardKey.arrowRight): () {
            if (hasNext) _goToPage(currentIndex + 1, stories);
          },
        },
        child: Focus(
          autofocus: true,
          child: Scaffold(
            appBar: AppBar(
              titleSpacing: 0,
              title: Tooltip(
                message: widget.onAuthorTap != null
                    ? 'View ${story.author.name}\'s profile'
                    : story.author.name,
                child: InkWell(
                  key: const ValueKey('story-author-profile-link'),
                  borderRadius: BorderRadius.circular(24),
                  onTap: widget.onAuthorTap == null
                      ? null
                      : () => widget.onAuthorTap!(story.author),
                  child: Padding(
                    padding: const EdgeInsets.symmetric(
                      horizontal: AppSpacing.xs,
                      vertical: AppSpacing.xs,
                    ),
                    child: authorHeader,
                  ),
                ),
              ),
              actions: [
                if (showAuthorProgress)
                  Center(
                    child: Padding(
                      padding: const EdgeInsets.symmetric(
                        horizontal: AppSpacing.sm,
                      ),
                      child: Text(
                        '${authorIndex + 1} / ${authorStories.length}',
                        style: theme.textTheme.labelMedium,
                      ),
                    ),
                  ),
                if (widget.provider.canDelete(story))
                  IconButton(
                    tooltip: 'Delete story',
                    onPressed: deleting
                        ? null
                        : () => _delete(story, currentIndex),
                    icon: deleting
                        ? const SizedBox(
                            width: 20,
                            height: 20,
                            child: CircularProgressIndicator(strokeWidth: 2),
                          )
                        : const Icon(Icons.delete_outline),
                  ),
              ],
            ),
            body: Column(
              children: [
                if (showAuthorProgress)
                  Padding(
                    padding: const EdgeInsets.fromLTRB(
                      AppSpacing.md,
                      AppSpacing.sm,
                      AppSpacing.md,
                      AppSpacing.xs,
                    ),
                    child: Row(
                      key: const ValueKey('story-author-progress'),
                      children: [
                        for (var i = 0; i < authorStories.length; i++)
                          Expanded(
                            child: Container(
                              height: 3,
                              margin: EdgeInsets.only(
                                right: i == authorStories.length - 1 ? 0 : 4,
                              ),
                              decoration: BoxDecoration(
                                borderRadius: BorderRadius.circular(999),
                                color: i <= authorIndex
                                    ? theme.colorScheme.primary
                                    : theme.colorScheme.outline,
                              ),
                            ),
                          ),
                      ],
                    ),
                  ),
                if (_error != null)
                  Padding(
                    padding: const EdgeInsets.all(AppSpacing.md),
                    child: Text(
                      _error!,
                      style: TextStyle(color: theme.colorScheme.error),
                    ),
                  ),
                Expanded(
                  child: Stack(
                    children: [
                      PageView.builder(
                        controller: _pageController,
                        itemCount: stories.length,
                        onPageChanged: (index) {
                          if (index >= 0 && index < stories.length) {
                            setState(() {
                              _currentStoryId = stories[index].id;
                              _error = null;
                            });
                          }
                        },
                        itemBuilder: (_, index) =>
                            _buildStoryImage(stories[index]),
                      ),
                      if (stories.length > 1)
                        Positioned(
                          left: AppSpacing.sm,
                          top: 0,
                          bottom: 0,
                          child: Center(
                            child: IconButton.filledTonal(
                              tooltip: 'Previous story',
                              onPressed: hasPrev
                                  ? () => _goToPage(currentIndex - 1, stories)
                                  : null,
                              icon: const Icon(Icons.chevron_left),
                            ),
                          ),
                        ),
                      if (stories.length > 1)
                        Positioned(
                          right: AppSpacing.sm,
                          top: 0,
                          bottom: 0,
                          child: Center(
                            child: IconButton.filledTonal(
                              tooltip: 'Next story',
                              onPressed: hasNext
                                  ? () => _goToPage(currentIndex + 1, stories)
                                  : null,
                              icon: const Icon(Icons.chevron_right),
                            ),
                          ),
                        ),
                    ],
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
