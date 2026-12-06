import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../feed/providers/feed_provider.dart';
import '../../feed/widgets/connected_post_card.dart';
import '../models/parity_models.dart';
import '../providers/search_controller.dart';
import '../services/social_repository.dart';
import 'user_profile_screen.dart';

class SearchScreen extends StatefulWidget {
  final String? hashtag;
  const SearchScreen({super.key, this.hashtag});

  static String normalizeHashtagQuery(String raw) {
    final cleaned = raw.trim().replaceFirst(RegExp(r'^#+'), '');
    return cleaned.isEmpty ? '' : '#$cleaned';
  }

  @override
  State<SearchScreen> createState() => _SearchScreenState();
}

class _SearchScreenState extends State<SearchScreen> {
  final _query = TextEditingController();
  MiNetSearchController? _search;
  String _type = 'all';
  List<TrendingHashtag> _trending = const [];
  bool _loadingTrending = false;

  @override
  void initState() {
    super.initState();
    _query.addListener(_changed);
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      final repository = context.read<SocialRepository>();
      _search = MiNetSearchController(
        repository: repository,
        store: context.read<FeedProvider>(),
      )..addListener(_changed);
      unawaited(_loadTrending(repository));
      if (widget.hashtag != null) {
        final normalized = SearchScreen.normalizeHashtagQuery(widget.hashtag!);
        if (normalized.isNotEmpty) {
          _query.text = normalized;
          _submit();
        }
      }
      _changed();
    });
  }

  Future<void> _loadTrending(SocialRepository repository) async {
    if (!mounted) return;
    setState(() => _loadingTrending = true);
    try {
      final tags = await repository.getTrendingHashtags(take: 10);
      if (mounted) setState(() => _trending = tags);
    } catch (_) {
      // Trending hashtags are optional; fail silently when unavailable.
    } finally {
      if (mounted) setState(() => _loadingTrending = false);
    }
  }

  void _selectHashtag(String tag) {
    final normalized = SearchScreen.normalizeHashtagQuery(tag);
    if (normalized.isEmpty) return;
    _query.text = normalized;
    _submit();
  }

  void _changed() {
    if (mounted) setState(() {});
  }

  void _submit() => _search?.search(_query.text, resultType: _type);
  @override
  void dispose() {
    _query.dispose();
    _search?.removeListener(_changed);
    _search?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final search = _search;
    return Scaffold(
      appBar: AppBar(title: const Text('Search')),
      body: isAdminSession(context, listen: true)
          ? const AdminPortalNotice.fullTab(sectionName: 'Search')
          : Column(
              children: [
                Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    children: [
                      TextField(
                        controller: _query,
                        maxLength: 100,
                        textInputAction: TextInputAction.search,
                        onSubmitted: (_) => _submit(),
                        decoration: InputDecoration(
                          labelText: 'Search posts, people or #hashtag',
                          counterText: '',
                          suffixIcon: IconButton(
                            tooltip: 'Search',
                            onPressed: _submit,
                            icon: const Icon(Icons.search),
                          ),
                        ),
                      ),
                      const SizedBox(height: 8),
                      SegmentedButton<String>(
                        segments: const [
                          ButtonSegment(value: 'all', label: Text('All')),
                          ButtonSegment(value: 'posts', label: Text('Posts')),
                          ButtonSegment(value: 'users', label: Text('People')),
                        ],
                        selected: {_type},
                        onSelectionChanged: (values) {
                          setState(() => _type = values.first);
                          _submit();
                        },
                      ),
                    ],
                  ),
                ),
                Expanded(
                  child: ListView(
                    padding: const EdgeInsets.symmetric(horizontal: 16),
                    children: [
                      if (_query.text.trim().isEmpty) ...[
                        const Text(
                          'Enter a name, keyword or an exact #hashtag to search.',
                        ),
                        if (_loadingTrending)
                          const Padding(
                            padding: EdgeInsets.only(top: 12),
                            child: LinearProgressIndicator(),
                          )
                        else if (_trending.isNotEmpty) ...[
                          const SizedBox(height: 16),
                          Text(
                            'Trending hashtags',
                            style: Theme.of(context).textTheme.titleSmall,
                          ),
                          const SizedBox(height: 8),
                          Wrap(
                            spacing: 8,
                            runSpacing: 8,
                            children: [
                              for (final tag in _trending)
                                ActionChip(
                                  label: Text(
                                    '${SearchScreen.normalizeHashtagQuery(tag.name)} (${tag.count})',
                                  ),
                                  onPressed: () => _selectHashtag(tag.name),
                                ),
                            ],
                          ),
                        ],
                      ] else if (search == null ||
                          (!search.loaded &&
                              !search.loading &&
                              search.error == null))
                        const Text(
                          'Enter a name, keyword or an exact #hashtag to search.',
                        ),
                      if (search != null) ...[
                        if (search.loading) const LinearProgressIndicator(),
                        if (search.error != null) ...[
                          Text(search.error!),
                          TextButton(
                            onPressed: _submit,
                            child: const Text('Try again'),
                          ),
                        ],
                        if (search.loaded)
                          Text(
                            '${search.postsTotal} posts · ${search.usersTotal} people',
                          ),
                        for (final user in search.users)
                          ListTile(
                            leading: UserAvatar(
                              name: user.name,
                              imageUrl: user.profilePictureUrl,
                            ),
                            title: Text(user.name),
                            subtitle: Text(
                              (user.userName ?? '').contains('@')
                                  ? user.userName!
                                  : '@${user.userName ?? ''}',
                            ),
                            onTap: () => Navigator.of(context).push(
                              MaterialPageRoute<void>(
                                builder: (_) =>
                                    UserProfileScreen(userId: user.id),
                              ),
                            ),
                          ),
                        for (final post in search.posts)
                          Padding(
                            padding: const EdgeInsets.only(bottom: 12),
                            child: ConnectedPostCard(postId: post.id),
                          ),
                        if (search.loaded &&
                            !search.loading &&
                            search.posts.isEmpty &&
                            search.users.isEmpty)
                          const Padding(
                            padding: EdgeInsets.all(24),
                            child: Text(
                              'No results found.',
                              textAlign: TextAlign.center,
                            ),
                          ),
                        if (search.hasMore)
                          OutlinedButton(
                            onPressed: search.loading ? null : search.loadMore,
                            child: const Text('Load more results'),
                          ),
                      ],
                    ],
                  ),
                ),
              ],
            ),
    );
  }
}
