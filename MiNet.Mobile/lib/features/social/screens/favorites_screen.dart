import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/widgets/admin_portal_notice.dart';
import '../../feed/providers/feed_provider.dart';
import '../providers/post_collection_controller.dart';
import '../services/social_repository.dart';
import 'user_profile_screen.dart';

class FavoritesScreen extends StatefulWidget {
  const FavoritesScreen({super.key});
  @override
  State<FavoritesScreen> createState() => _FavoritesScreenState();
}

class _FavoritesScreenState extends State<FavoritesScreen> {
  PostCollectionController? _controller;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      final repo = context.read<SocialRepository>();
      _controller = PostCollectionController(
        store: context.read<FeedProvider>(),
        favorites: true,
        fetch: (skip) => repo.getFavorites(skip: skip),
      )..addListener(_changed);
      _controller!.load();
    });
  }

  void _changed() {
    if (mounted) setState(() {});
  }

  @override
  void dispose() {
    _controller?.removeListener(_changed);
    _controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Favorite posts')),
    body: isAdminSession(context, listen: true)
        ? const AdminPortalNotice.fullTab(sectionName: 'Favorites')
        : RefreshIndicator(
            onRefresh: () async {
              await _controller?.load();
            },
            child: ListView(
              physics: const AlwaysScrollableScrollPhysics(),
              padding: const EdgeInsets.all(16),
              children: [
                const Text(
                  'MiNet posts you have favorited. Saved GitHub repositories are in Explore → Saved.',
                ),
                const SizedBox(height: 16),
                if (_controller != null)
                  PostCollectionBody(controller: _controller!),
              ],
            ),
          ),
  );
}
