import 'dart:async';

import 'package:flutter/material.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/utils/date_formatter.dart';
import '../models/call_models.dart';

typedef CallHistoryLoader = Future<CallHistoryPage> Function({
  required int skip,
  required int take,
});

class CallHistorySheet extends StatefulWidget {
  final int currentUserId;
  final String title;
  final CallHistoryLoader loadPage;

  const CallHistorySheet({
    super.key,
    required this.currentUserId,
    required this.title,
    required this.loadPage,
  });

  @override
  State<CallHistorySheet> createState() => _CallHistorySheetState();
}

class _CallHistorySheetState extends State<CallHistorySheet> {
  static const _pageSize = 20;
  final List<CallSession> _items = [];
  bool _loading = true;
  bool _loadingMore = false;
  bool _hasMore = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    unawaited(_loadInitial());
  }

  Future<void> _loadInitial() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    try {
      final page = await widget.loadPage(skip: 0, take: _pageSize);
      if (!mounted) return;
      setState(() {
        _items
          ..clear()
          ..addAll(page.items);
        _hasMore = page.hasMore;
        _loading = false;
      });
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() {
        _error = e.message;
        _loading = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _error = 'Unable to load call history.';
        _loading = false;
      });
    }
  }

  Future<void> _loadMore() async {
    if (_loadingMore || !_hasMore) return;
    setState(() => _loadingMore = true);
    try {
      final page = await widget.loadPage(skip: _items.length, take: _pageSize);
      if (!mounted) return;
      setState(() {
        _items.addAll(page.items);
        _hasMore = page.hasMore;
        _loadingMore = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() => _loadingMore = false);
    }
  }

  static String _statusLabel(CallSession session) {
    switch (session.status) {
      case CallStatus.ended:
        return session.connectedAt != null ? 'Completed' : 'Ended';
      case CallStatus.missed:
        return 'Missed';
      case CallStatus.declined:
        return 'Declined';
      case CallStatus.cancelled:
        return 'Cancelled';
      case CallStatus.failed:
        return 'Failed';
      case CallStatus.connected:
        return 'In progress';
      case CallStatus.accepted:
        return 'Connecting';
      case CallStatus.ringing:
        return 'Ringing';
    }
  }

  static String _formatDuration(Duration duration) {
    final totalSeconds = duration.inSeconds;
    final mins = totalSeconds ~/ 60;
    final secs = totalSeconds % 60;
    if (mins == 0) return '${secs}s';
    return '${mins}m ${secs.toString().padLeft(2, '0')}s';
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    return SafeArea(
      child: ConstrainedBox(
        constraints: BoxConstraints(
          maxHeight: MediaQuery.of(context).size.height * 0.72,
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 12, 8, 8),
              child: Row(
                children: [
                  const Icon(Icons.history),
                  const SizedBox(width: 8),
                  Expanded(
                    child: Text(
                      'Call history · ${widget.title}',
                      style: theme.textTheme.titleMedium,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                  IconButton(
                    tooltip: 'Close',
                    onPressed: () => Navigator.of(context).pop(),
                    icon: const Icon(Icons.close),
                  ),
                ],
              ),
            ),
            const Divider(height: 1),
            Flexible(child: _buildBody(theme)),
          ],
        ),
      ),
    );
  }

  Widget _buildBody(ThemeData theme) {
    if (_loading) {
      return const Padding(
        padding: EdgeInsets.all(32),
        child: Center(child: CircularProgressIndicator(strokeWidth: 2.2)),
      );
    }

    if (_error != null && _items.isEmpty) {
      return Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(Icons.error_outline, color: theme.colorScheme.error, size: 32),
            const SizedBox(height: 8),
            Text(_error!, textAlign: TextAlign.center),
            const SizedBox(height: 12),
            FilledButton.tonal(
              onPressed: _loadInitial,
              child: const Text('Retry'),
            ),
          ],
        ),
      );
    }

    if (_items.isEmpty) {
      return Padding(
        padding: const EdgeInsets.all(32),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              Icons.call_outlined,
              size: 36,
              color: theme.colorScheme.onSurfaceVariant,
            ),
            const SizedBox(height: 8),
            Text('No calls yet', style: theme.textTheme.titleSmall),
            const SizedBox(height: 4),
            Text(
              'Audio and video calls in this conversation will appear here.',
              style: theme.textTheme.bodySmall,
              textAlign: TextAlign.center,
            ),
          ],
        ),
      );
    }

    return ListView.separated(
      shrinkWrap: true,
      itemCount: _items.length + (_hasMore ? 1 : 0),
      separatorBuilder: (_, _) => const Divider(height: 1),
      itemBuilder: (context, index) {
        if (index >= _items.length) {
          return Padding(
            padding: const EdgeInsets.all(12),
            child: Center(
              child: _loadingMore
                  ? const SizedBox(
                      width: 20,
                      height: 20,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : TextButton(
                      onPressed: _loadMore,
                      child: const Text('Load older calls'),
                    ),
            ),
          );
        }

        final session = _items[index];
        final isOutgoing = session.initiatedByUserId == widget.currentUserId;
        final isMissedOrFailed =
            session.status == CallStatus.missed ||
            session.status == CallStatus.declined ||
            session.status == CallStatus.failed;
        final kindLabel = session.kind == CallKind.video ? 'Video call' : 'Audio call';
        final direction = isOutgoing ? 'Outgoing' : 'Incoming';
        final duration = session.duration;
        final statusText = _statusLabel(session);
        final subtitleParts = [
          '$direction · $statusText',
          if (duration != null) _formatDuration(duration),
        ];
        final timestamp = session.dateCreated ?? session.expiresAt;

        return ListTile(
          leading: CircleAvatar(
            backgroundColor: isMissedOrFailed
                ? theme.colorScheme.errorContainer
                : theme.colorScheme.primaryContainer,
            child: Icon(
              session.kind == CallKind.video
                  ? Icons.videocam_outlined
                  : Icons.call_outlined,
              color: isMissedOrFailed
                  ? theme.colorScheme.onErrorContainer
                  : theme.colorScheme.onPrimaryContainer,
            ),
          ),
          title: Text(kindLabel),
          subtitle: Text(subtitleParts.join(' · ')),
          trailing: Text(
            DateFormatter.formatRelative(timestamp),
            style: theme.textTheme.labelSmall,
          ),
        );
      },
    );
  }
}
