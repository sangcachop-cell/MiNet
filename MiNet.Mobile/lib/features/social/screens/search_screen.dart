import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../feed/providers/feed_provider.dart';
import '../../feed/widgets/connected_post_card.dart';
import '../providers/search_controller.dart';
import '../services/social_repository.dart';
import 'user_profile_screen.dart';

class SearchScreen extends StatefulWidget {
  final String? hashtag;
  const SearchScreen({super.key, this.hashtag});
  @override
  State<SearchScreen> createState() => _SearchScreenState();
}

class _SearchScreenState extends State<SearchScreen> {
  final _query = TextEditingController();
  MiNetSearchController? _search;
  String _type = 'all';
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || isAdminSession(context)) return;
      _search = MiNetSearchController(
        repository: context.read<SocialRepository>(),
        store: context.read<FeedProvider>(),
      )..addListener(_changed);
      if (widget.hashtag != null) {
        _query.text = '#${widget.hashtag}';
        _submit();
      }
      _changed();
    });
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
                      if (search == null ||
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
                            subtitle: Text('@${user.userName ?? ''}'),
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
