import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/story_models.dart';
import '../providers/stories_provider.dart';
import '../screens/story_viewer_screen.dart';
import 'create_story_sheet.dart';

class StoriesRail extends StatefulWidget {
  final StoriesProvider provider;
  final ValueChanged<StoryAuthor>? onAuthorTap;

  const StoriesRail({super.key, required this.provider, this.onAuthorTap});

  @override
  State<StoriesRail> createState() => _StoriesRailState();
}

class _StoriesRailState extends State<StoriesRail> {
  late int _generation;

  @override
  void initState() {
    super.initState();
    _generation = widget.provider.sessionGeneration;
    widget.provider.addListener(_onChanged);
    _scheduleLoad();
  }

  @override
  void didUpdateWidget(covariant StoriesRail oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.provider != widget.provider) {
      oldWidget.provider.removeListener(_onChanged);
      widget.provider.addListener(_onChanged);
      _generation = widget.provider.sessionGeneration;
      _scheduleLoad();
    }
  }

  void _onChanged() {
    if (_generation != widget.provider.sessionGeneration) {
      _generation = widget.provider.sessionGeneration;
      _scheduleLoad();
    }
  }

  void _scheduleLoad() => WidgetsBinding.instance.addPostFrameCallback((_) {
    if (mounted &&
        !widget.provider.hasLoaded &&
        widget.provider.errorMessage == null) {
      unawaited(widget.provider.load());
    }
  });

  @override
  void dispose() {
    widget.provider.removeListener(_onChanged);
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: widget.provider,
    builder: (context, _) {
      if (!widget.provider.hasSession) return const SizedBox.shrink();
      final stories = widget.provider.items;
      final theme = Theme.of(context);
      return Container(
        decoration: BoxDecoration(
          color: theme.colorScheme.surface,
          border: Border(bottom: BorderSide(color: theme.colorScheme.outline)),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(
                AppSpacing.lg,
                AppSpacing.sm,
                AppSpacing.sm,
                0,
              ),
              child: Row(
                children: [
                  Expanded(
                    child: Text('Stories', style: theme.textTheme.titleSmall),
                  ),
                  IconButton(
                    tooltip: 'Refresh stories',
                    visualDensity: VisualDensity.compact,
                    onPressed: widget.provider.isLoading
                        ? null
                        : widget.provider.load,
                    icon: const Icon(Icons.refresh, size: 18),
                  ),
                ],
              ),
            ),
            if (widget.provider.isLoading)
              const LinearProgressIndicator(minHeight: 2),
            SizedBox(
              height: 94,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: AppSpacing.md),
                children: [
                  _StoryTile(
                    label: 'Your story',
                    tooltip: 'Create story',
                    onTap: widget.provider.isCreating
                        ? null
                        : () => CreateStorySheet.show(context, widget.provider),
                    child: Icon(
                      Icons.add_a_photo_outlined,
                      color: theme.colorScheme.primary,
                    ),
                  ),
                  for (final story in stories)
                    _StoryTile(
                      label: story.isOwner ? 'You' : story.author.name,
                      tooltip: 'View story by ${story.author.name}',
                      onTap: () => Navigator.of(context).push(
                        MaterialPageRoute<void>(
                          builder: (_) => StoryViewerScreen(
                            storyId: story.id,
                            provider: widget.provider,
                            onAuthorTap: widget.onAuthorTap,
                          ),
                        ),
                      ),
                      child: UserAvatar(
                        name: story.author.name,
                        imageUrl:
                            UserAvatar.isDefaultAvatar(
                              story.author.profilePictureUrl,
                            )
                            ? story.imageUrl
                            : story.author.profilePictureUrl,
                        radius: 26,
                      ),
                    ),
                  if (stories.isEmpty &&
                      !widget.provider.isLoading &&
                      widget.provider.errorMessage == null)
                    const Center(
                      child: Padding(
                        padding: EdgeInsets.symmetric(
                          horizontal: AppSpacing.md,
                        ),
                        child: Text('Share a moment for 24 hours.'),
                      ),
                    ),
                ],
              ),
            ),
            if (widget.provider.errorMessage != null)
              Padding(
                padding: const EdgeInsets.symmetric(horizontal: AppSpacing.lg),
                child: Row(
                  children: [
                    Expanded(
                      child: Text(
                        widget.provider.errorMessage!,
                        maxLines: 2,
                        overflow: TextOverflow.ellipsis,
                        style: TextStyle(
                          color: theme.colorScheme.error,
                          fontSize: 12,
                        ),
                      ),
                    ),
                    TextButton(
                      onPressed: widget.provider.isLoading
                          ? null
                          : widget.provider.load,
                      child: const Text('Retry stories'),
                    ),
                  ],
                ),
              ),
          ],
        ),
      );
    },
  );
}

class _StoryTile extends StatelessWidget {
  final String label;
  final String tooltip;
  final VoidCallback? onTap;
  final Widget child;

  const _StoryTile({
    required this.label,
    required this.tooltip,
    required this.onTap,
    required this.child,
  });

  @override
  Widget build(BuildContext context) => SizedBox(
    width: 78,
    child: Tooltip(
      message: tooltip,
      child: Semantics(
        label: tooltip,
        button: true,
        child: InkWell(
          onTap: onTap,
          borderRadius: BorderRadius.circular(8),
          child: Column(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Container(
                width: 58,
                height: 58,
                decoration: BoxDecoration(
                  shape: BoxShape.circle,
                  color: Theme.of(context).colorScheme.surfaceContainerHighest,
                  border: Border.all(
                    color: Theme.of(context).colorScheme.primary,
                    width: 2,
                  ),
                ),
                alignment: Alignment.center,
                child: child,
              ),
              const SizedBox(height: 5),
              Text(
                label,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: Theme.of(context).textTheme.bodySmall,
              ),
            ],
          ),
        ),
      ),
    ),
  );
}
