import 'dart:async';

import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/chat_models.dart';
import '../providers/chat_provider.dart';
import 'chat_room_screen.dart';

class ConversationsScreen extends StatefulWidget {
  final int currentUserId;
  final List<ConversationMember>? suggestedMembers;
  final ValueChanged<int>? onUserTap;
  const ConversationsScreen({
    super.key,
    required this.currentUserId,
    this.suggestedMembers,
    this.onUserTap,
  });
  @override
  State<ConversationsScreen> createState() => _ConversationsScreenState();
}

class _ConversationsScreenState extends State<ConversationsScreen> {
  Timer? _searchTimer;
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      final provider = context.read<ChatProvider>();
      provider.setCurrentUser(widget.currentUserId);
      if (!provider.hasLoadedConversations) {
        unawaited(provider.loadConversations());
      }
    });
  }

  @override
  void dispose() {
    _searchTimer?.cancel();
    super.dispose();
  }

  Future<void> _newConversation() async {
    final created = await showModalBottomSheet<ConversationSummary>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      builder: (_) => const ChatFriendsPicker(),
    );
    if (created != null && mounted) await _openRoom(created);
  }

  Future<void> _openRoom(ConversationSummary conversation) =>
      Navigator.of(context).push<void>(
        MaterialPageRoute(
          builder: (_) => ChatRoomScreen(
            conversation: conversation,
            currentUserId: widget.currentUserId,
            onUserTap: widget.onUserTap,
          ),
        ),
      );

  @override
  Widget build(BuildContext context) {
    final provider = context.watch<ChatProvider>();
    final theme = Theme.of(context);
    return Scaffold(
      appBar: AppBar(
        title: const Text('Messages'),
        actions: [
          IconButton(
            tooltip: 'New message or group',
            icon: const Icon(Icons.edit_square),
            onPressed: _newConversation,
          ),
        ],
      ),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.all(AppSpacing.md),
            child: TextField(
              decoration: const InputDecoration(
                labelText: 'Search conversations',
                prefixIcon: Icon(Icons.search),
              ),
              onChanged: (query) {
                _searchTimer?.cancel();
                _searchTimer = Timer(const Duration(milliseconds: 300), () {
                  if (mounted) {
                    unawaited(
                      context.read<ChatProvider>().loadConversations(
                        query: query,
                      ),
                    );
                  }
                });
              },
            ),
          ),
          if (provider.error != null)
            MaterialBanner(
              content: Text(provider.error!),
              actions: [
                TextButton(
                  onPressed: () => provider.loadConversations(),
                  child: const Text('Retry'),
                ),
              ],
            ),
          Expanded(
            child: RefreshIndicator(
              onRefresh: () => provider.loadConversations(),
              child:
                  provider.isLoadingConversations &&
                      provider.conversations.isEmpty
                  ? const Center(child: CircularProgressIndicator())
                  : ListView.separated(
                      physics: const AlwaysScrollableScrollPhysics(),
                      itemCount: provider.conversations.isEmpty
                          ? 1
                          : provider.conversations.length +
                                (provider.hasMoreConversations ? 1 : 0),
                      separatorBuilder: (_, _) => const Divider(height: 1),
                      itemBuilder: (context, index) {
                        if (provider.conversations.isEmpty) {
                          return const Padding(
                            padding: EdgeInsets.all(48),
                            child: Column(
                              children: [
                                Icon(Icons.chat_bubble_outline, size: 40),
                                SizedBox(height: 16),
                                Text('No conversations found'),
                                SizedBox(height: 8),
                                Text(
                                  'Use New message to choose a friend or create a group.',
                                  textAlign: TextAlign.center,
                                ),
                              ],
                            ),
                          );
                        }
                        if (index == provider.conversations.length) {
                          return TextButton(
                            onPressed: provider.isLoadingConversations
                                ? null
                                : () => provider.loadConversations(
                                    loadMore: true,
                                  ),
                            child: Text(
                              provider.isLoadingConversations
                                  ? 'Loading…'
                                  : 'Load more conversations',
                            ),
                          );
                        }
                        final conversation = provider.conversations[index];
                        final other = conversation.otherMember(
                          widget.currentUserId,
                        );
                        final title = conversation.displayTitle(
                          widget.currentUserId,
                        );
                        final last = conversation.lastMessage;
                        final prefix = last?.senderId == widget.currentUserId
                            ? 'You: '
                            : conversation.isGroup &&
                                  last != null &&
                                  !last.isSystem
                            ? '${last.senderName}: '
                            : '';
                        return ListTile(
                          contentPadding: const EdgeInsets.symmetric(
                            horizontal: 16,
                            vertical: 8,
                          ),
                          onTap: () => _openRoom(conversation),
                          leading: conversation.isGroup
                              ? const CircleAvatar(
                                  child: Icon(Icons.groups_outlined),
                                )
                              : UserAvatar(
                                  name: other?.name ?? title,
                                  imageUrl: other?.profilePictureUrl,
                                  isDeleted: other?.isDeleted ?? false,
                                  radius: 22,
                                ),
                          title: Text(
                            title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: TextStyle(
                              fontWeight: conversation.unreadCount > 0
                                  ? FontWeight.w700
                                  : FontWeight.w500,
                            ),
                          ),
                          subtitle: Text(
                            '$prefix${last?.previewText ?? 'No messages yet'}',
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                          trailing: Column(
                            mainAxisAlignment: MainAxisAlignment.center,
                            crossAxisAlignment: CrossAxisAlignment.end,
                            children: [
                              Text(
                                DateFormatter.formatRelative(
                                  conversation.sortTimestamp,
                                ),
                                style: theme.textTheme.labelSmall,
                              ),
                              const SizedBox(height: 4),
                              Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  if (conversation.isMuted)
                                    const Icon(
                                      Icons.notifications_off_outlined,
                                      size: 16,
                                    ),
                                  if (conversation.unreadCount > 0)
                                    Padding(
                                      padding: const EdgeInsets.only(left: 6),
                                      child: Badge(
                                        label: Text(
                                          '${conversation.unreadCount}',
                                        ),
                                        child: const SizedBox(
                                          width: 12,
                                          height: 12,
                                        ),
                                      ),
                                    ),
                                ],
                              ),
                            ],
                          ),
                        );
                      },
                    ),
            ),
          ),
        ],
      ),
    );
  }
}

/// Uses the actual friends endpoint, including when no conversation exists yet.
class ChatFriendsPicker extends StatefulWidget {
  final bool addMembers;
  final Set<int> excludedIds;
  const ChatFriendsPicker({
    super.key,
    this.addMembers = false,
    this.excludedIds = const {},
  });
  @override
  State<ChatFriendsPicker> createState() => _ChatFriendsPickerState();
}

class _ChatFriendsPickerState extends State<ChatFriendsPicker> {
  final _title = TextEditingController();
  final Set<int> _selected = {};
  List<ConversationMember> _friends = [];
  String _search = '';
  String? _error;
  bool _loading = true;
  bool _busy = false;
  bool _group = false;

  @override
  void initState() {
    super.initState();
    _group = widget.addMembers;
    unawaited(_load());
  }

  @override
  void dispose() {
    _title.dispose();
    super.dispose();
  }

  Future<void> _load() async {
    try {
      final friends = await context.read<ChatProvider>().getFriends();
      if (mounted) {
        setState(() {
          _friends = friends
              .where((f) => !widget.excludedIds.contains(f.userId))
              .toList();
          _error = null;
        });
      }
    } catch (error) {
      if (mounted) setState(() => _error = ChatProvider.friendlyError(error));
    } finally {
      if (mounted) setState(() => _loading = false);
    }
  }

  Future<void> _submit() async {
    if (_selected.isEmpty) return;
    if (widget.addMembers) {
      Navigator.of(context).pop(_selected.toList());
      return;
    }
    if (_group && _title.text.trim().isEmpty) {
      setState(() => _error = 'Enter a group title.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final provider = context.read<ChatProvider>();
      final value = _group
          ? await provider.createGroup(_title.text.trim(), _selected.toList())
          : await provider.startPrivateChat(_selected.single);
      if (mounted) Navigator.of(context).pop(value);
    } catch (error) {
      if (mounted) setState(() => _error = ChatProvider.friendlyError(error));
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final visible = _friends
        .where(
          (f) => '${f.name} ${f.userName ?? ''}'.toLowerCase().contains(
            _search.toLowerCase(),
          ),
        )
        .toList();
    return Padding(
      padding: EdgeInsets.fromLTRB(
        16,
        16,
        16,
        16 + MediaQuery.viewInsetsOf(context).bottom,
      ),
      child: SizedBox(
        height: MediaQuery.sizeOf(context).height * .68,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    widget.addMembers ? 'Add friends to group' : 'New message',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                ),
                IconButton(
                  tooltip: 'Close',
                  onPressed: _busy ? null : () => Navigator.pop(context),
                  icon: const Icon(Icons.close),
                ),
              ],
            ),
            if (!widget.addMembers)
              SegmentedButton<bool>(
                segments: const [
                  ButtonSegment(value: false, label: Text('Direct message')),
                  ButtonSegment(value: true, label: Text('Group')),
                ],
                selected: {_group},
                onSelectionChanged: _busy
                    ? null
                    : (value) => setState(() {
                        _group = value.single;
                        _selected.clear();
                      }),
              ),
            if (_group && !widget.addMembers)
              Padding(
                padding: const EdgeInsets.only(top: 12),
                child: TextField(
                  controller: _title,
                  maxLength: 100,
                  decoration: const InputDecoration(labelText: 'Group title'),
                  enabled: !_busy,
                ),
              ),
            Padding(
              padding: const EdgeInsets.symmetric(vertical: 12),
              child: TextField(
                onChanged: (value) => setState(() => _search = value),
                decoration: const InputDecoration(
                  labelText: 'Search friends',
                  prefixIcon: Icon(Icons.search),
                ),
              ),
            ),
            if (_error != null)
              Text(
                _error!,
                style: TextStyle(color: Theme.of(context).colorScheme.error),
              ),
            Expanded(
              child: _loading
                  ? const Center(child: CircularProgressIndicator())
                  : _error != null && _friends.isEmpty
                  ? Center(
                      child: TextButton(
                        onPressed: _load,
                        child: const Text('Retry'),
                      ),
                    )
                  : visible.isEmpty
                  ? const Center(
                      child: Text(
                        'No friends found. Add friends to start a conversation.',
                      ),
                    )
                  : ListView.builder(
                      itemCount: visible.length,
                      itemBuilder: (_, index) {
                        final friend = visible[index];
                        return CheckboxListTile(
                          value: _selected.contains(friend.userId),
                          title: Text(friend.name),
                          subtitle: friend.userName == null
                              ? null
                              : Text('@${friend.userName}'),
                          secondary: UserAvatar(
                            name: friend.name,
                            imageUrl: friend.profilePictureUrl,
                            radius: 20,
                          ),
                          onChanged: _busy
                              ? null
                              : (selected) => setState(() {
                                  if (!_group) _selected.clear();
                                  if (selected == true) {
                                    _selected.add(friend.userId);
                                  } else {
                                    _selected.remove(friend.userId);
                                  }
                                }),
                        );
                      },
                    ),
            ),
            FilledButton(
              onPressed: _busy || _selected.isEmpty ? null : _submit,
              child: Text(
                _busy
                    ? 'Creating…'
                    : widget.addMembers
                    ? 'Add selected friends'
                    : _group
                    ? 'Create group (${_selected.length + 1})'
                    : 'Start conversation',
              ),
            ),
          ],
        ),
      ),
    );
  }
}
