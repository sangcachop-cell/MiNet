import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../providers/feed_provider.dart';
import '../widgets/connected_post_card.dart';

class PostDetailScreen extends StatefulWidget {
  final int postId;
  const PostDetailScreen({super.key, required this.postId});
  @override
  State<PostDetailScreen> createState() => _PostDetailScreenState();
}

class _PostDetailScreenState extends State<PostDetailScreen> {
  bool _loading = true;
  String? _error;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) => _load());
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

  @override
  Widget build(BuildContext context) {
    final store = context.watch<FeedProvider>();
    return Scaffold(
      appBar: AppBar(title: const Text('Post')),
      body: isAdminSession(context)
          ? const AdminPortalNotice.fullTab(sectionName: 'Posts')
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
                  ] else if (store.postById(widget.postId) != null)
                    ConnectedPostCard(postId: widget.postId, showDetails: false)
                  else if (!_loading)
                    const Text('This post is no longer available.'),
                ],
              ),
            ),
    );
  }
}
