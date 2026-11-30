import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/chat_models.dart';
import '../providers/chat_provider.dart';
import 'chat_room_screen.dart';

class ConversationsScreen extends StatefulWidget {
  final int currentUserId;
  final List<ConversationMember>? suggestedMembers;

  const ConversationsScreen({
    super.key,
    required this.currentUserId,
    this.suggestedMembers,
  });

  @override
  State<ConversationsScreen> createState() => _ConversationsScreenState();
}

class _ConversationsScreenState extends State<ConversationsScreen> {
  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      final provider = context.read<ChatProvider>();
      if (!provider.hasLoadedConversations && !provider.isLoadingConversations) {
        provider.loadConversations();
      }
    });
  }

  List<ConversationMember> _collectKnownContacts(ChatProvider provider) {
    final byId = <int, ConversationMember>{};

    final external = widget.suggestedMembers;
    if (external != null) {
      for (final member in external) {
        if (member.userId > 0 &&
            member.userId != widget.currentUserId &&
            !member.isDeleted) {
          byId[member.userId] = member;
        }
      }
    }

    for (final conv in provider.conversations) {
      for (final member in conv.members) {
        if (member.userId > 0 &&
            member.userId != widget.currentUserId &&
            !member.isDeleted) {
          byId.putIfAbsent(member.userId, () => member);
        }
      }
    }

    final list = byId.values.toList()
      ..sort((a, b) => a.name.toLowerCase().compareTo(b.name.toLowerCase()));
    return list;
  }

  Future<void> _openRoom(ConversationSummary conversation) async {
    await Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => ChatRoomScreen(
          conversation: conversation,
          currentUserId: widget.currentUserId,
        ),
      ),
    );
  }

  Future<void> _showCreateGroupSheet() async {
    final provider = context.read<ChatProvider>();
    final contacts = _collectKnownContacts(provider);

    final created = await showModalBottomSheet<ConversationSummary>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      backgroundColor: Theme.of(context).colorScheme.surface,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(16)),
      ),
      builder: (_) => _CreateGroupSheet(
        contacts: contacts,
        currentUserId: widget.currentUserId,
      ),
    );

    if (created != null && mounted) {
      await _openRoom(created);
    }
  }

  String _subtitleFor(ConversationSummary conversation) {
    final last = conversation.lastMessage;
    if (last == null) {
      if (conversation.isGroup) {
        final count = conversation.members.length;
        return '$count ${count == 1 ? 'member' : 'members'} · No messages yet';
      }
      return 'No messages yet';
    }

    final preview = last.previewText;
    if (last.senderId == widget.currentUserId) {
      return 'You: $preview';
    }
    if (conversation.isGroup && last.senderName.trim().isNotEmpty) {
      return '${last.senderName}: $preview';
    }
    return preview;
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final provider = context.watch<ChatProvider>();
    final conversations = provider.conversations;

    return Scaffold(
      appBar: AppBar(
        title: const Text('Messages'),
        actions: [
          IconButton(
            tooltip: 'New group',
            icon: const Icon(Icons.group_add_outlined),
            onPressed: _showCreateGroupSheet,
          ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () => context.read<ChatProvider>().loadConversations(),
        child: _buildBody(theme, provider, conversations),
      ),
    );
  }

  Widget _buildBody(
    ThemeData theme,
    ChatProvider provider,
    List<ConversationSummary> conversations,
  ) {
    if (provider.isLoadingConversations && conversations.isEmpty) {
      return const Center(child: CircularProgressIndicator(strokeWidth: 2));
    }

    if (provider.error != null && conversations.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.xxl),
        children: [
          const SizedBox(height: 64),
          Icon(
            Icons.error_outline,
            size: 36,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(height: AppSpacing.md),
          Text(
            provider.error!,
            textAlign: TextAlign.center,
            style: theme.textTheme.bodyMedium?.copyWith(
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
          const SizedBox(height: AppSpacing.lg),
          Center(
            child: OutlinedButton.icon(
              onPressed: () => context.read<ChatProvider>().loadConversations(),
              icon: const Icon(Icons.refresh, size: 18),
              label: const Text('Retry'),
            ),
          ),
        ],
      );
    }

    if (conversations.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.xxl),
        children: [
          const SizedBox(height: 72),
          Icon(
            Icons.chat_bubble_outline,
            size: 40,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(height: AppSpacing.md),
          Text(
            'No conversations yet',
            textAlign: TextAlign.center,
            style: theme.textTheme.titleMedium,
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            'Start a direct chat from your friends list or create a group conversation.',
            textAlign: TextAlign.center,
            style: theme.textTheme.bodySmall,
          ),
          const SizedBox(height: AppSpacing.lg),
          Center(
            child: OutlinedButton.icon(
              onPressed: _showCreateGroupSheet,
              icon: const Icon(Icons.group_add_outlined, size: 18),
              label: const Text('New group'),
            ),
          ),
        ],
      );
    }

    return ListView.separated(
      physics: const AlwaysScrollableScrollPhysics(),
      itemCount: conversations.length,
      separatorBuilder: (_, _) => const Divider(height: 1),
      itemBuilder: (context, index) {
        final conv = conversations[index];
        final title = conv.displayTitle(widget.currentUserId);
        final subtitle = _subtitleFor(conv);
        final timestamp = DateFormatter.formatRelative(conv.sortTimestamp);
        final other = conv.isGroup ? null : conv.otherMember(widget.currentUserId);

        return Material(
          color: theme.colorScheme.surface,
          child: InkWell(
            onTap: () => _openRoom(conv),
            child: Padding(
              padding: const EdgeInsets.symmetric(
                horizontal: AppSpacing.lg,
                vertical: AppSpacing.md,
              ),
              child: Row(
                children: [
                  if (conv.isGroup)
                    Container(
                      width: 44,
                      height: 44,
                      decoration: BoxDecoration(
                        color: theme.colorScheme.surfaceContainerHighest,
                        shape: BoxShape.circle,
                        border: Border.all(color: theme.colorScheme.outline),
                      ),
                      child: Icon(
                        Icons.groups_outlined,
                        size: 20,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                    )
                  else
                    UserAvatar(
                      name: other?.name ?? title,
                      imageUrl: other?.profilePictureUrl,
                      isDeleted: other?.isDeleted ?? false,
                      radius: 22,
                    ),
                  const SizedBox(width: AppSpacing.md),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Row(
                          children: [
                            Expanded(
                              child: Text(
                                title,
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: theme.textTheme.titleSmall?.copyWith(
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                            ),
                            if (timestamp.isNotEmpty) ...[
                              const SizedBox(width: AppSpacing.sm),
                              Text(
                                timestamp,
                                style: theme.textTheme.labelSmall?.merge(
                                  AppTheme.tabularStyle,
                                ),
                              ),
                            ],
                          ],
                        ),
                        const SizedBox(height: AppSpacing.xs),
                        Text(
                          subtitle,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.bodySmall,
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
}

class _CreateGroupSheet extends StatefulWidget {
  final List<ConversationMember> contacts;
  final int currentUserId;

  const _CreateGroupSheet({
    required this.contacts,
    required this.currentUserId,
  });

  @override
  State<_CreateGroupSheet> createState() => _CreateGroupSheetState();
}

class _CreateGroupSheetState extends State<_CreateGroupSheet> {
  final TextEditingController _titleController = TextEditingController();
  final TextEditingController _memberIdController = TextEditingController();
  final Set<int> _selectedIds = <int>{};
  final Set<int> _manualIds = <int>{};
  bool _submitting = false;
  String? _error;

  @override
  void dispose() {
    _titleController.dispose();
    _memberIdController.dispose();
    super.dispose();
  }

  void _addManualId() {
    final raw = _memberIdController.text.trim();
    if (raw.isEmpty) return;

    final parsed = int.tryParse(raw);
    if (parsed == null || parsed <= 0) {
      setState(() => _error = 'Enter a valid positive user ID.');
      return;
    }
    if (parsed == widget.currentUserId) {
      setState(() => _error = 'You are added to the group automatically.');
      return;
    }

    setState(() {
      _error = null;
      _selectedIds.add(parsed);
      if (!widget.contacts.any((c) => c.userId == parsed)) {
        _manualIds.add(parsed);
      }
      _memberIdController.clear();
    });
  }

  Future<void> _submit() async {
    final title = _titleController.text.trim();
    if (title.isEmpty) {
      setState(() => _error = 'Group title is required.');
      return;
    }
    if (title.length > 100) {
      setState(() => _error = 'Group title cannot exceed 100 characters.');
      return;
    }
    if (_selectedIds.isEmpty) {
      setState(() => _error = 'Select at least one member.');
      return;
    }

    setState(() {
      _submitting = true;
      _error = null;
    });

    try {
      final created = await context.read<ChatProvider>().createGroup(
            title,
            _selectedIds.toList(),
          );
      if (!mounted) return;
      Navigator.of(context).pop(created);
    } on ApiException catch (e) {
      if (!mounted) return;
      setState(() => _error = e.message);
    } catch (e) {
      if (!mounted) return;
      setState(() => _error = e.toString());
    } finally {
      if (mounted) {
        setState(() => _submitting = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;

    return Padding(
      padding: EdgeInsets.fromLTRB(
        AppSpacing.lg,
        AppSpacing.lg,
        AppSpacing.lg,
        AppSpacing.lg + bottomInset,
      ),
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'New group',
                    style: theme.textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                IconButton(
                  tooltip: 'Close',
                  onPressed: _submitting ? null : () => Navigator.of(context).pop(),
                  icon: const Icon(Icons.close, size: 20),
                ),
              ],
            ),
            const SizedBox(height: AppSpacing.md),
            TextField(
              controller: _titleController,
              maxLength: 100,
              textInputAction: TextInputAction.next,
              decoration: const InputDecoration(
                labelText: 'Group title',
                hintText: 'Backend architecture',
                counterText: '',
              ),
            ),
            const SizedBox(height: AppSpacing.md),
            Row(
              children: [
                Expanded(
                  child: TextField(
                    controller: _memberIdController,
                    keyboardType: TextInputType.number,
                    textInputAction: TextInputAction.done,
                    onSubmitted: (_) => _addManualId(),
                    decoration: const InputDecoration(
                      labelText: 'Add member by user ID',
                      hintText: 'User ID',
                    ),
                  ),
                ),
                const SizedBox(width: AppSpacing.sm),
                OutlinedButton(
                  onPressed: _submitting ? null : _addManualId,
                  child: const Text('Add'),
                ),
              ],
            ),
            if (_manualIds.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.sm),
              Wrap(
                spacing: AppSpacing.sm,
                runSpacing: AppSpacing.xs,
                children: _manualIds.map((id) {
                  return InputChip(
                    label: Text(
                      'User #$id',
                      style: AppTheme.monoStyle.copyWith(fontSize: 12),
                    ),
                    onDeleted: _submitting
                        ? null
                        : () {
                            setState(() {
                              _manualIds.remove(id);
                              _selectedIds.remove(id);
                            });
                          },
                  );
                }).toList(),
              ),
            ],
            if (widget.contacts.isNotEmpty) ...[
              const SizedBox(height: AppSpacing.md),
              Text(
                'People',
                style: theme.textTheme.labelMedium,
              ),
              const SizedBox(height: AppSpacing.xs),
              ConstrainedBox(
                constraints: const BoxConstraints(maxHeight: 220),
                child: Container(
                  decoration: BoxDecoration(
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(color: theme.colorScheme.outline),
                  ),
                  child: ListView.separated(
                    shrinkWrap: true,
                    itemCount: widget.contacts.length,
                    separatorBuilder: (_, _) => const Divider(height: 1),
                    itemBuilder: (context, index) {
                      final contact = widget.contacts[index];
                      final selected = _selectedIds.contains(contact.userId);
                      return CheckboxListTile(
                        value: selected,
                        dense: true,
                        controlAffinity: ListTileControlAffinity.trailing,
                        secondary: UserAvatar(
                          name: contact.name,
                          imageUrl: contact.profilePictureUrl,
                          radius: 16,
                        ),
                        title: Text(
                          contact.name,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: theme.textTheme.bodyMedium,
                        ),
                        subtitle: contact.userName != null &&
                                contact.userName!.trim().isNotEmpty
                            ? Text(
                                '@${contact.userName}',
                                maxLines: 1,
                                overflow: TextOverflow.ellipsis,
                                style: theme.textTheme.bodySmall,
                              )
                            : null,
                        onChanged: _submitting
                            ? null
                            : (checked) {
                                setState(() {
                                  if (checked == true) {
                                    _selectedIds.add(contact.userId);
                                  } else {
                                    _selectedIds.remove(contact.userId);
                                  }
                                });
                              },
                      );
                    },
                  ),
                ),
              ),
            ],
            if (_error != null) ...[
              const SizedBox(height: AppSpacing.md),
              Text(
                _error!,
                style: theme.textTheme.bodySmall?.copyWith(
                  color: theme.colorScheme.error,
                ),
              ),
            ],
            const SizedBox(height: AppSpacing.lg),
            FilledButton(
              onPressed: _submitting ? null : _submit,
              child: _submitting
                  ? SizedBox(
                      width: 18,
                      height: 18,
                      child: CircularProgressIndicator(
                        strokeWidth: 2,
                        color: theme.colorScheme.onPrimary,
                      ),
                    )
                  : Text(
                      _selectedIds.isEmpty
                          ? 'Create group'
                          : 'Create group (${_selectedIds.length + 1})',
                    ),
            ),
          ],
        ),
      ),
    );
  }
}
