import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../models/story_models.dart';
import '../providers/stories_provider.dart';

class StoryViewerScreen extends StatefulWidget {
  final int storyId;
  final StoriesProvider provider;

  const StoryViewerScreen({
    super.key,
    required this.storyId,
    required this.provider,
  });

  @override
  State<StoryViewerScreen> createState() => _StoryViewerScreenState();
}

class _StoryViewerScreenState extends State<StoryViewerScreen> {
  late final int _generation = widget.provider.sessionGeneration;
  Timer? _expiryTimer;
  String? _error;
  int _imageAttempt = 0;

  @override
  void initState() {
    super.initState();
    _expiryTimer = Timer.periodic(const Duration(seconds: 30), (_) {
      if (mounted) setState(() {});
    });
  }

  @override
  void dispose() {
    _expiryTimer?.cancel();
    super.dispose();
  }

  Future<void> _delete(StoryItem story) async {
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
      if (mounted &&
          removed &&
          widget.provider.sessionGeneration == _generation) {
        Navigator.pop(context);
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

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: widget.provider,
    builder: (context, _) {
      final story = widget.provider.sessionGeneration == _generation
          ? widget.provider.find(widget.storyId)
          : null;
      if (story == null) {
        return Scaffold(
          appBar: AppBar(title: const Text('Story')),
          body: const Center(child: Text('This story is no longer available.')),
        );
      }
      final deleting = widget.provider.isDeleting(story.id);
      return Scaffold(
        appBar: AppBar(
          title: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(story.author.name),
              Text(
                DateFormatter.formatRelative(story.dateCreated),
                style: Theme.of(context).textTheme.bodySmall,
              ),
            ],
          ),
          actions: [
            if (widget.provider.canDelete(story))
              IconButton(
                tooltip: 'Delete story',
                onPressed: deleting ? null : () => _delete(story),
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
            if (_error != null)
              Padding(
                padding: const EdgeInsets.all(AppSpacing.md),
                child: Text(
                  _error!,
                  style: TextStyle(color: Theme.of(context).colorScheme.error),
                ),
              ),
            Expanded(
              child: Center(
                child: InteractiveViewer(
                  child: Image.network(
                    AppConfig.resolveMediaUrl(story.imageUrl)!,
                    key: ValueKey('${story.id}:$_imageAttempt'),
                    fit: BoxFit.contain,
                    loadingBuilder: (_, child, progress) => progress == null
                        ? child
                        : const Center(
                            child: CircularProgressIndicator(strokeWidth: 2),
                          ),
                    errorBuilder: (_, _, _) => Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        const Icon(Icons.broken_image_outlined, size: 40),
                        const SizedBox(height: AppSpacing.sm),
                        const Text('Unable to load story image.'),
                        TextButton(
                          onPressed: () async {
                            await NetworkImage(
                              AppConfig.resolveMediaUrl(story.imageUrl)!,
                            ).evict();
                            if (mounted) {
                              setState(() {
                                _imageAttempt++;
                              });
                            }
                          },
                          child: const Text('Retry image'),
                        ),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ],
        ),
      );
    },
  );
}
