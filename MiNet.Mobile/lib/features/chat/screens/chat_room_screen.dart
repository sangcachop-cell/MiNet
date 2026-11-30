import 'package:file_picker/file_picker.dart';
import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../models/chat_models.dart';
import '../providers/chat_provider.dart';

class ChatRoomScreen extends StatefulWidget {
  final ConversationSummary conversation;
  final int currentUserId;

  const ChatRoomScreen({
    super.key,
    required this.conversation,
    required this.currentUserId,
  });

  @override
  State<ChatRoomScreen> createState() => _ChatRoomScreenState();
}

class _ChatRoomScreenState extends State<ChatRoomScreen> {
  final TextEditingController _composerController = TextEditingController();
  final ScrollController _scrollController = ScrollController();
  final ImagePicker _imagePicker = ImagePicker();

  ChatProvider? _chatProvider;
  int? _lastKnownTailId;
  bool _initialScrollDone = false;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      if (!mounted) return;
      await context.read<ChatProvider>().openConversation(widget.conversation.id);
      if (mounted) {
        _scrollToBottom(animate: false);
        _initialScrollDone = true;
      }
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    _chatProvider = context.read<ChatProvider>();
  }

  @override
  void dispose() {
    _chatProvider?.closeConversation(widget.conversation.id);
    _composerController.dispose();
    _scrollController.dispose();
    super.dispose();
  }

  void _scrollToBottom({bool animate = true}) {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted || !_scrollController.hasClients) return;
      final target = _scrollController.position.maxScrollExtent;
      if (animate) {
        _scrollController.animateTo(
          target,
          duration: const Duration(milliseconds: 200),
          curve: Curves.easeOut,
        );
      } else {
        _scrollController.jumpTo(target);
      }
    });
  }

  void _showSnack(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text(message)),
    );
  }

  void _showFeedback(String message, {ScaffoldMessengerState? messenger}) {
    if (messenger != null) {
      if (!messenger.mounted) return;
      messenger.showSnackBar(SnackBar(content: Text(message)));
      return;
    }
    _showSnack(message);
  }

  Future<void> _sendText() async {
    final provider = context.read<ChatProvider>();
    if (provider.isSending) return;
    final text = _composerController.text.trim();
    if (text.isEmpty) return;
    if (text.length > 4000) {
      _showSnack('Message cannot exceed 4,000 characters.');
      return;
    }

    try {
      await provider.sendText(widget.conversation.id, text);
      if (!mounted) return;
      _composerController.clear();
      _scrollToBottom();
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (e) {
      _showSnack('Failed to send message: $e');
    }
  }

  Future<void> _pickAndSendImage() async {
    try {
      final picked = await _imagePicker.pickImage(source: ImageSource.gallery);
      if (picked == null || !mounted) return;

      final size = await picked.length();
      if (size > AppConfig.maxUploadBytes) {
        _showSnack('Image exceeds the 10 MB upload limit.');
        return;
      }
      if (!mounted) return;

      final caption = _composerController.text.trim();
      final fileName = picked.name.trim().isNotEmpty ? picked.name : 'image.jpg';
      final path = picked.path;

      if (!kIsWeb && path.isNotEmpty) {
        await context.read<ChatProvider>().sendImage(
              widget.conversation.id,
              path,
              fileName,
              caption: caption,
            );
      } else {
        final bytes = await picked.readAsBytes();
        if (!mounted) return;
        await context.read<ChatProvider>().sendImageBytes(
              widget.conversation.id,
              bytes,
              fileName,
              caption: caption,
            );
      }

      if (!mounted) return;
      if (caption.isNotEmpty) {
        _composerController.clear();
      }
      _scrollToBottom();
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (e) {
      _showSnack('Failed to send image: $e');
    }
  }

  Future<void> _pickAndSendFile() async {
    try {
      final picked = await FilePicker.pickFile();
      if (picked == null || !mounted) return;

      final size = picked.lengthSync() ?? await picked.length();
      if (size != null && size > AppConfig.maxUploadBytes) {
        _showSnack('File exceeds the 10 MB upload limit.');
        return;
      }
      if (!mounted) return;

      final caption = _composerController.text.trim();
      final fileName = picked.name.trim().isNotEmpty ? picked.name : 'attachment';
      final path = picked.path;

      if (!kIsWeb && path != null && path.isNotEmpty) {
        await context.read<ChatProvider>().sendFile(
              widget.conversation.id,
              path,
              fileName,
              caption: caption,
            );
      } else {
        final bytes = await picked.readAsBytes();
        if (bytes.length > AppConfig.maxUploadBytes) {
          _showSnack('File exceeds the 10 MB upload limit.');
          return;
        }
        if (!mounted) return;
        await context.read<ChatProvider>().sendFileBytes(
              widget.conversation.id,
              bytes,
              fileName,
              caption: caption,
            );
      }

      if (!mounted) return;
      if (caption.isNotEmpty) {
        _composerController.clear();
      }
      _scrollToBottom();
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (e) {
      _showSnack('Failed to send file: $e');
    }
  }

  Future<void> _openExternalUrl(
    String rawUrl, {
    ScaffoldMessengerState? messenger,
  }) async {
    final uri = Uri.tryParse(rawUrl.trim());
    if (uri == null || (uri.scheme != 'http' && uri.scheme != 'https')) {
      _showFeedback(
        'Attachment URL is invalid.',
        messenger: messenger,
      );
      return;
    }

    try {
      final launched =
          await launchUrl(uri, mode: LaunchMode.externalApplication);
      if (!launched) {
        _showFeedback(
          'Unable to open attachment link.',
          messenger: messenger,
        );
      }
    } catch (_) {
      _showFeedback(
        'Unable to open attachment link.',
        messenger: messenger,
      );
    }
  }

  void _openImageViewer(String resolvedUrl) {
    showDialog<void>(
      context: context,
      builder: (dialogContext) {
        return Dialog.fullscreen(
          backgroundColor: AppPalette.darkBg,
          child: ScaffoldMessenger(
            child: Builder(
              builder: (messengerContext) {
                return Scaffold(
                  backgroundColor: AppPalette.darkBg,
                  body: SafeArea(
                    child: Column(
                      children: [
                        Row(
                          mainAxisAlignment: MainAxisAlignment.end,
                          children: [
                            IconButton(
                              tooltip: 'Open in browser',
                              color: AppPalette.darkInkPrimary,
                              icon: const Icon(Icons.open_in_new),
                              onPressed: () => _openExternalUrl(
                                resolvedUrl,
                                messenger:
                                    ScaffoldMessenger.maybeOf(messengerContext),
                              ),
                            ),
                            IconButton(
                              tooltip: 'Close',
                              color: AppPalette.darkInkPrimary,
                              icon: const Icon(Icons.close),
                              onPressed: () =>
                                  Navigator.of(dialogContext).pop(),
                            ),
                          ],
                        ),
                        Expanded(
                          child: InteractiveViewer(
                            minScale: 0.8,
                            maxScale: 4.0,
                            child: Center(
                              child: Image.network(
                                resolvedUrl,
                                fit: BoxFit.contain,
                                errorBuilder: (_, _, _) => const Icon(
                                  Icons.broken_image_outlined,
                                  color: AppPalette.darkInkMuted,
                                  size: 40,
                                ),
                              ),
                            ),
                          ),
                        ),
                      ],
                    ),
                  ),
                );
              },
            ),
          ),
        );
      },
    );
  }

  Future<void> _confirmLeaveConversation() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) {
        final dialogTheme = Theme.of(dialogContext);
        return AlertDialog(
          title: const Text('Leave conversation'),
          content: const Text(
            'You will no longer receive messages in this conversation.',
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              style: FilledButton.styleFrom(
                backgroundColor: dialogTheme.colorScheme.error,
                foregroundColor: dialogTheme.colorScheme.onError,
              ),
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: const Text('Leave'),
            ),
          ],
        );
      },
    );

    if (confirmed != true || !mounted) return;

    try {
      await context.read<ChatProvider>().leaveConversation(widget.conversation.id);
      if (!mounted) return;
      Navigator.of(context).pop();
    } on ApiException catch (e) {
      _showSnack(e.message);
    } catch (e) {
      _showSnack('Failed to leave conversation: $e');
    }
  }

  static bool _isSameDay(DateTime? a, DateTime? b) {
    if (a == null || b == null) return false;
    return a.year == b.year && a.month == b.month && a.day == b.day;
  }

  static String _formatDayLabel(DateTime dt) {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final target = DateTime(dt.year, dt.month, dt.day);
    final diffDays = today.difference(target).inDays;

    if (diffDays == 0) return 'Today';
    if (diffDays == 1) return 'Yesterday';
    final d = dt.day.toString().padLeft(2, '0');
    final m = dt.month.toString().padLeft(2, '0');
    return '$d/$m/${dt.year}';
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final provider = context.watch<ChatProvider>();
    final activeConv =
        provider.conversationById(widget.conversation.id) ?? widget.conversation;
    final messages = provider.messagesFor(widget.conversation.id);
    final isLoading = provider.isLoadingMessages(widget.conversation.id);
    final isLoadingOlder = provider.isLoadingOlderMessages(widget.conversation.id);
    final hasMore = provider.hasMoreMessages(widget.conversation.id);
    final roomError = provider.roomError(widget.conversation.id);

    final tailId = messages.isNotEmpty ? messages.last.id : null;
    if (_initialScrollDone && tailId != null && tailId != _lastKnownTailId) {
      _lastKnownTailId = tailId;
      _scrollToBottom();
    } else if (tailId != null && _lastKnownTailId == null) {
      _lastKnownTailId = tailId;
    }

    final title = activeConv.displayTitle(widget.currentUserId);
    final other = activeConv.isGroup
        ? null
        : activeConv.otherMember(widget.currentUserId);
    final subtitle = activeConv.isGroup
        ? '${activeConv.members.length} ${activeConv.members.length == 1 ? 'member' : 'members'}'
        : (other?.userName != null && other!.userName!.trim().isNotEmpty
            ? '@${other.userName}'
            : 'Direct message');

    return Scaffold(
      appBar: AppBar(
        titleSpacing: 0,
        title: Row(
          children: [
            if (activeConv.isGroup)
              Container(
                width: 32,
                height: 32,
                decoration: BoxDecoration(
                  color: theme.colorScheme.surfaceContainerHighest,
                  shape: BoxShape.circle,
                  border: Border.all(color: theme.colorScheme.outline),
                ),
                child: Icon(
                  Icons.groups_outlined,
                  size: 16,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
              )
            else
              UserAvatar(
                name: other?.name ?? title,
                imageUrl: other?.profilePictureUrl,
                isDeleted: other?.isDeleted ?? false,
                radius: 16,
              ),
            const SizedBox(width: AppSpacing.md),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    title,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.titleMedium?.copyWith(
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                  Text(
                    subtitle,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: theme.textTheme.labelSmall,
                  ),
                ],
              ),
            ),
          ],
        ),
        actions: [
          PopupMenuButton<String>(
            icon: const Icon(Icons.more_vert),
            onSelected: (value) {
              if (value == 'leave') {
                _confirmLeaveConversation();
              }
            },
            itemBuilder: (_) => [
              PopupMenuItem<String>(
                value: 'leave',
                child: Row(
                  children: [
                    Icon(
                      Icons.logout,
                      size: 18,
                      color: theme.colorScheme.error,
                    ),
                    const SizedBox(width: AppSpacing.sm),
                    const Text('Leave conversation'),
                  ],
                ),
              ),
            ],
          ),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: _buildMessageList(
              theme: theme,
              conversation: activeConv,
              messages: messages,
              isLoading: isLoading,
              isLoadingOlder: isLoadingOlder,
              hasMore: hasMore,
              roomError: roomError,
            ),
          ),
          _buildComposer(theme, provider.isSending),
        ],
      ),
    );
  }

  Widget _buildMessageList({
    required ThemeData theme,
    required ConversationSummary conversation,
    required List<ChatMessage> messages,
    required bool isLoading,
    required bool isLoadingOlder,
    required bool hasMore,
    required String? roomError,
  }) {
    if (isLoading && messages.isEmpty) {
      return const Center(child: CircularProgressIndicator(strokeWidth: 2));
    }

    if (roomError != null && messages.isEmpty) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.xxl),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                Icons.error_outline,
                size: 32,
                color: theme.colorScheme.onSurfaceVariant,
              ),
              const SizedBox(height: AppSpacing.md),
              Text(
                roomError,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodyMedium?.copyWith(
                  color: theme.colorScheme.onSurfaceVariant,
                ),
              ),
              const SizedBox(height: AppSpacing.md),
              OutlinedButton.icon(
                onPressed: () => context
                    .read<ChatProvider>()
                    .openConversation(widget.conversation.id),
                icon: const Icon(Icons.refresh, size: 18),
                label: const Text('Retry'),
              ),
            ],
          ),
        ),
      );
    }

    if (messages.isEmpty) {
      return Center(
        child: Padding(
          padding: const EdgeInsets.all(AppSpacing.xxl),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Icon(
                Icons.chat_bubble_outline,
                size: 36,
                color: theme.colorScheme.onSurfaceVariant,
              ),
              const SizedBox(height: AppSpacing.sm),
              Text(
                'No messages yet',
                style: theme.textTheme.titleSmall,
              ),
              const SizedBox(height: AppSpacing.xs),
              Text(
                'Send a message, image, or file to start the conversation.',
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
            ],
          ),
        ),
      );
    }

    final headerCount = hasMore ? 1 : 0;

    return ListView.builder(
      controller: _scrollController,
      padding: const EdgeInsets.symmetric(
        horizontal: AppSpacing.lg,
        vertical: AppSpacing.md,
      ),
      itemCount: messages.length + headerCount,
      itemBuilder: (context, index) {
        if (hasMore && index == 0) {
          return Padding(
            padding: const EdgeInsets.only(bottom: AppSpacing.md),
            child: Center(
              child: OutlinedButton(
                onPressed: isLoadingOlder
                    ? null
                    : () => context
                        .read<ChatProvider>()
                        .loadOlderMessages(widget.conversation.id),
                child: isLoadingOlder
                    ? const SizedBox(
                        width: 16,
                        height: 16,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : const Text('Load earlier messages'),
              ),
            ),
          );
        }

        final msgIndex = index - headerCount;
        final msg = messages[msgIndex];
        final prev = msgIndex > 0 ? messages[msgIndex - 1] : null;
        final showDayHeader =
            msg.dateSent != null && !_isSameDay(prev?.dateSent, msg.dateSent);

        return Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            if (showDayHeader)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: AppSpacing.md),
                child: Center(
                  child: Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: AppSpacing.md,
                      vertical: AppSpacing.xs,
                    ),
                    decoration: BoxDecoration(
                      color: theme.colorScheme.surfaceContainerHighest,
                      borderRadius: BorderRadius.circular(12),
                      border: Border.all(color: theme.colorScheme.outline),
                    ),
                    child: Text(
                      _formatDayLabel(msg.dateSent!),
                      style: theme.textTheme.labelSmall?.merge(
                        AppTheme.tabularStyle,
                      ),
                    ),
                  ),
                ),
              ),
            _MessageBubble(
              message: msg,
              isMine: msg.senderId == widget.currentUserId,
              showSenderHeader:
                  conversation.isGroup && msg.senderId != widget.currentUserId,
              onOpenImage: _openImageViewer,
              onOpenFile: _openExternalUrl,
            ),
          ],
        );
      },
    );
  }

  Widget _buildComposer(ThemeData theme, bool isSending) {
    return Container(
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        border: Border(top: BorderSide(color: theme.colorScheme.outline)),
      ),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.symmetric(
            horizontal: AppSpacing.sm,
            vertical: AppSpacing.sm,
          ),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.end,
            children: [
              IconButton(
                tooltip: 'Attach image',
                onPressed: isSending ? null : _pickAndSendImage,
                icon: const Icon(Icons.image_outlined, size: 22),
              ),
              IconButton(
                tooltip: 'Attach file',
                onPressed: isSending ? null : _pickAndSendFile,
                icon: const Icon(Icons.attach_file_outlined, size: 22),
              ),
              Expanded(
                child: TextField(
                  controller: _composerController,
                  minLines: 1,
                  maxLines: 4,
                  textInputAction: TextInputAction.send,
                  onSubmitted: (_) => _sendText(),
                  decoration: const InputDecoration(
                    hintText: 'Write a message',
                    isDense: true,
                    contentPadding: EdgeInsets.symmetric(
                      horizontal: AppSpacing.md,
                      vertical: 10,
                    ),
                  ),
                ),
              ),
              const SizedBox(width: AppSpacing.xs),
              IconButton.filled(
                tooltip: 'Send message',
                onPressed: isSending ? null : _sendText,
                style: IconButton.styleFrom(
                  backgroundColor: theme.colorScheme.primary,
                  foregroundColor: theme.colorScheme.onPrimary,
                  minimumSize: const Size(42, 42),
                  shape: RoundedRectangleBorder(
                    borderRadius: BorderRadius.circular(10),
                  ),
                ),
                icon: isSending
                    ? SizedBox(
                        width: 18,
                        height: 18,
                        child: CircularProgressIndicator(
                          strokeWidth: 2,
                          color: theme.colorScheme.onPrimary,
                        ),
                      )
                    : const Icon(Icons.send_outlined, size: 18),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _MessageBubble extends StatelessWidget {
  final ChatMessage message;
  final bool isMine;
  final bool showSenderHeader;
  final void Function(String url) onOpenImage;
  final void Function(String url) onOpenFile;

  const _MessageBubble({
    required this.message,
    required this.isMine,
    required this.showSenderHeader,
    required this.onOpenImage,
    required this.onOpenFile,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final bubbleColor =
        isMine ? theme.colorScheme.primary : theme.colorScheme.surface;
    final textColor =
        isMine ? theme.colorScheme.onPrimary : theme.colorScheme.onSurface;
    final mutedTextColor = isMine
        ? theme.colorScheme.onPrimary.withValues(alpha: 0.78)
        : theme.colorScheme.onSurfaceVariant;

    final resolvedMedia = AppConfig.resolveMediaUrl(message.fileUrl);
    final timeLabel = DateFormatter.formatTimeOnly(message.dateSent);

    return Padding(
      padding: const EdgeInsets.only(bottom: AppSpacing.sm),
      child: Row(
        mainAxisAlignment:
            isMine ? MainAxisAlignment.end : MainAxisAlignment.start,
        crossAxisAlignment: CrossAxisAlignment.end,
        children: [
          if (!isMine && showSenderHeader) ...[
            UserAvatar(
              name: message.senderName,
              imageUrl: message.senderProfilePicture,
              isDeleted: message.isDeletedUser,
              radius: 13,
            ),
            const SizedBox(width: AppSpacing.sm),
          ],
          Flexible(
            child: ConstrainedBox(
              constraints: BoxConstraints(
                maxWidth: MediaQuery.of(context).size.width * 0.76,
              ),
              child: Column(
                crossAxisAlignment:
                    isMine ? CrossAxisAlignment.end : CrossAxisAlignment.start,
                children: [
                  if (showSenderHeader)
                    Padding(
                      padding: const EdgeInsets.only(
                        left: AppSpacing.xs,
                        bottom: AppSpacing.xs,
                      ),
                      child: Text(
                        message.senderName,
                        style: theme.textTheme.labelSmall,
                      ),
                    ),
                  Container(
                    padding: const EdgeInsets.all(AppSpacing.md),
                    decoration: BoxDecoration(
                      color: bubbleColor,
                      borderRadius: BorderRadius.circular(12),
                      border: isMine
                          ? null
                          : Border.all(color: theme.colorScheme.outline),
                    ),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        if (message.isImage && resolvedMedia != null) ...[
                          GestureDetector(
                            onTap: () => onOpenImage(resolvedMedia),
                            child: ClipRRect(
                              borderRadius: BorderRadius.circular(8),
                              child: ConstrainedBox(
                                constraints: const BoxConstraints(
                                  maxHeight: 240,
                                  minWidth: 140,
                                ),
                                child: Image.network(
                                  resolvedMedia,
                                  fit: BoxFit.cover,
                                  loadingBuilder: (context, child, progress) {
                                    if (progress == null) return child;
                                    return Container(
                                      height: 150,
                                      width: 200,
                                      color: theme
                                          .colorScheme.surfaceContainerHighest,
                                      alignment: Alignment.center,
                                      child: const SizedBox(
                                        width: 20,
                                        height: 20,
                                        child: CircularProgressIndicator(
                                          strokeWidth: 2,
                                        ),
                                      ),
                                    );
                                  },
                                  errorBuilder: (_, _, _) => Container(
                                    height: 120,
                                    width: 180,
                                    color: theme
                                        .colorScheme.surfaceContainerHighest,
                                    alignment: Alignment.center,
                                    child: Icon(
                                      Icons.broken_image_outlined,
                                      color: theme.colorScheme.onSurfaceVariant,
                                    ),
                                  ),
                                ),
                              ),
                            ),
                          ),
                          if (message.content.trim().isNotEmpty)
                            const SizedBox(height: AppSpacing.sm),
                        ],
                        if (message.isFile && resolvedMedia != null) ...[
                          InkWell(
                            borderRadius: BorderRadius.circular(8),
                            onTap: () => onOpenFile(resolvedMedia),
                            child: Container(
                              padding: const EdgeInsets.symmetric(
                                horizontal: AppSpacing.md,
                                vertical: AppSpacing.sm,
                              ),
                              decoration: BoxDecoration(
                                color: isMine
                                    ? theme.colorScheme.onPrimary
                                        .withValues(alpha: 0.14)
                                    : theme.colorScheme.surfaceContainerHighest,
                                borderRadius: BorderRadius.circular(8),
                                border: Border.all(
                                  color: isMine
                                      ? theme.colorScheme.onPrimary
                                          .withValues(alpha: 0.24)
                                      : theme.colorScheme.outline,
                                ),
                              ),
                              child: Row(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Icon(
                                    Icons.insert_drive_file_outlined,
                                    size: 18,
                                    color: textColor,
                                  ),
                                  const SizedBox(width: AppSpacing.sm),
                                  Flexible(
                                    child: Column(
                                      crossAxisAlignment:
                                          CrossAxisAlignment.start,
                                      children: [
                                        Text(
                                          message.attachmentFileName,
                                          maxLines: 1,
                                          overflow: TextOverflow.ellipsis,
                                          style: theme.textTheme.bodySmall
                                              ?.copyWith(
                                            color: textColor,
                                            fontWeight: FontWeight.w500,
                                          ),
                                        ),
                                        Text(
                                          'Open attachment',
                                          style: theme.textTheme.labelSmall
                                              ?.copyWith(color: mutedTextColor),
                                        ),
                                      ],
                                    ),
                                  ),
                                  const SizedBox(width: AppSpacing.sm),
                                  Icon(
                                    Icons.open_in_new,
                                    size: 16,
                                    color: mutedTextColor,
                                  ),
                                ],
                              ),
                            ),
                          ),
                          if (message.content.trim().isNotEmpty)
                            const SizedBox(height: AppSpacing.sm),
                        ],
                        if (message.content.trim().isNotEmpty)
                          Text(
                            message.content,
                            style: theme.textTheme.bodyMedium?.copyWith(
                              color: textColor,
                            ),
                          ),
                        if (timeLabel.isNotEmpty) ...[
                          const SizedBox(height: AppSpacing.xs),
                          Align(
                            alignment: Alignment.centerRight,
                            child: Text(
                              timeLabel,
                              style: theme.textTheme.labelSmall
                                  ?.merge(AppTheme.tabularStyle)
                                  .copyWith(color: mutedTextColor),
                            ),
                          ),
                        ],
                      ],
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}
