import 'dart:async';
import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:image_picker/image_picker.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/realtime/signalr_service.dart';
import '../../../core/storage/token_storage.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/user_avatar.dart';
import '../../calls/call_controller.dart';
import '../../calls/models/call_models.dart';
import '../../calls/services/call_signaling.dart';
import '../../calls/widgets/call_history_sheet.dart';
import '../models/chat_models.dart';
import '../providers/chat_provider.dart';
import 'conversations_screen.dart';

class ChatRoomScreen extends StatefulWidget {
  final ConversationSummary conversation;
  final int currentUserId;
  final ValueChanged<int>? onUserTap;

  const ChatRoomScreen({
    super.key,
    required this.conversation,
    required this.currentUserId,
    this.onUserTap,
  });

  @override
  State<ChatRoomScreen> createState() => _ChatRoomScreenState();
}

class _PendingAttachment {
  final Uint8List bytes;
  final String name;
  final bool image;
  const _PendingAttachment(this.bytes, this.name, this.image);
}

class _ChatRoomScreenState extends State<ChatRoomScreen>
    with WidgetsBindingObserver {
  final _composer = TextEditingController();
  final _searchController = TextEditingController();
  final _scroll = ScrollController();
  final _picker = ImagePicker();
  ChatProvider? _provider;
  CallController? _calls;
  Timer? _heartbeat;
  Timer? _typingTimer;
  Timer? _searchDebounce;
  DateTime? _lastTyping;
  DateTime? _lastRecoverAt;
  ChatConnectionStatus? _connectionStatus;
  bool _foreground = true;
  bool _routeCurrent = false;
  bool _opened = false;
  bool _ready = false;
  bool _recovering = false;
  bool _searching = false;
  bool _searchLoading = false;
  String? _searchError;
  List<ChatMessage> _searchResults = const [];
  int _searchRequest = 0;
  bool _atLatest = true;
  bool _sending = false;
  bool _picking = false;
  bool _callObscured = false;
  int _overlays = 0;
  int? _tailCutoff;
  int _renderedTail = 0;
  int _laidOutTail = 0;
  _PendingAttachment? _attachment;
  String? _accessToken;
  bool _tokenLoading = true;

  int get _id => widget.conversation.id;
  bool get _visible =>
      _opened &&
      _foreground &&
      _routeCurrent &&
      _overlays == 0 &&
      _calls?.hasCall != true &&
      _provider?.activeConversationId == _id;
  bool get _canSend =>
      _ready &&
      !_recovering &&
      _visible &&
      _provider?.isConnected == true &&
      _provider?.isLoadingMessages(_id) != true &&
      _provider?.roomError(_id) == null;

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
    _foreground =
        WidgetsBinding.instance.lifecycleState == null ||
        WidgetsBinding.instance.lifecycleState == AppLifecycleState.resumed;
    _scroll.addListener(_onScroll);
    WidgetsBinding.instance.addPostFrameCallback((_) async {
      if (!mounted) return;
      final provider = _provider!;
      provider.setCurrentUser(widget.currentUserId);
      _composer.text = provider.draftFor(_id);
      _composer.addListener(_onComposerChanged);
      provider.setAppForeground(_foreground);
      await provider.openConversation(_id);
      if (!mounted) return;
      setState(() {
        _opened = true;
        _ready = provider.isConnected && provider.roomError(_id) == null;
      });
      _syncVisibility();
      _jumpLatest();
    });
    _heartbeat = Timer.periodic(const Duration(seconds: 20), (_) {
      if (!mounted) return;
      _syncVisibility();
      if (_visible && _atLatest) _scheduleRead();
    });
  }

  @override
  void didChangeDependencies() {
    super.didChangeDependencies();
    final calls = context.read<CallController?>();
    if (!identical(calls, _calls)) {
      _calls?.removeListener(_callsChanged);
      _calls = calls;
      _callObscured = calls?.hasCall == true;
      _laidOutTail = 0;
      calls?.addListener(_callsChanged);
    }
    final provider = context.read<ChatProvider>();
    if (!identical(provider, _provider)) {
      _provider?.removeListener(_providerChanged);
      _provider = provider;
      _connectionStatus = provider.connectionStatus;
      provider.addListener(_providerChanged);
    }
    unawaited(_loadAccessToken());
    _routeCurrent = ModalRoute.isCurrentOf(context) ?? true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) {
        if (_opened &&
            _routeCurrent &&
            _provider!.activeConversationId != _id) {
          unawaited(_recover());
        }
        _syncVisibility();
        _scheduleRead();
      }
    });
  }

  void _callsChanged() {
    final obscured = _calls?.hasCall == true;
    if (obscured == _callObscured) return;
    _callObscured = obscured;
    // Invalidate layout before reopening visibility so pending reads cannot drain early.
    _laidOutTail = 0;
    _syncVisibility();
    if (!obscured) _scheduleRead();
  }

  void _providerChanged() {
    if (_opened &&
        _routeCurrent &&
        !_recovering &&
        _provider!.activeConversationId != _id) {
      _ready = false;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted && _routeCurrent && !_recovering) unawaited(_recover());
      });
    }
    final status = _provider!.connectionStatus;
    if (status != _connectionStatus) {
      _connectionStatus = status;
      _ready = false;
      if (status == ChatConnectionStatus.connected && _opened && !_recovering) {
        WidgetsBinding.instance.addPostFrameCallback((_) {
          if (mounted && !_recovering) unawaited(_recover());
        });
      }
    }
  }

  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    _foreground = state == AppLifecycleState.resumed;
    _provider?.setAppForeground(_foreground);
    if (!_foreground) {
      _ready = false;
      _stopTyping();
    }
    _syncVisibility();
    if (_foreground && _opened) unawaited(_recover());
  }

  void _syncVisibility() {
    final messages = _provider?.messagesFor(_id) ?? const <ChatMessage>[];
    final tail = messages.isEmpty ? 0 : messages.last.id;
    _provider?.setRoomVisible(
      _id,
      _visible,
      atLatest:
          _atLatest && _tailCutoff == null && _ready && tail == _laidOutTail,
    );
    if (!_visible) _stopTyping();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _calls?.removeListener(_callsChanged);
    _calls?.routeDisposed(_id);
    _heartbeat?.cancel();
    _typingTimer?.cancel();
    _searchDebounce?.cancel();
    _provider?.removeListener(_providerChanged);
    _provider?.saveDraft(_id, _composer.text);
    _provider?.setRoomVisible(_id, false);
    unawaited(
      (_provider?.closeConversation(_id) ?? Future<void>.value()).catchError(
        (Object _) {},
      ),
    );
    _composer.dispose();
    _searchController.dispose();
    _scroll.dispose();
    super.dispose();
  }

  Future<T?> _overlay<T>(Future<T?> Function() show) async {
    _overlays++;
    _syncVisibility();
    try {
      return await show();
    } finally {
      _overlays--;
      if (mounted) {
        _syncVisibility();
        _scheduleRead();
      }
    }
  }

  void _onScroll() {
    if (!_scroll.hasClients) return;
    final latest = _scroll.offset <= 32;
    if (!latest && _atLatest) {
      final messages = _provider!.messagesFor(_id);
      setState(() {
        _atLatest = false;
        _tailCutoff = messages.isEmpty ? null : messages.last.id;
      });
    } else if (latest && !_atLatest) {
      final messages = _provider!.messagesFor(_id);
      if (messages.isEmpty || _tailCutoff == messages.last.id) {
        setState(() {
          _atLatest = true;
          _tailCutoff = null;
        });
      }
    }
    _syncVisibility();
    if (_atLatest) _scheduleRead();
  }

  void _jumpLatest() {
    if (!mounted) return;
    setState(() {
      _tailCutoff = null;
      _atLatest = true;
    });
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted) return;
      if (_scroll.hasClients) _scroll.jumpTo(0);
      _syncVisibility();
      _scheduleRead();
    });
  }

  // A queued frame may be stale by the time it runs; compare the rendered tail again.
  void _scheduleRead([int? renderedTail]) {
    if (!_ready || !_visible || !_atLatest || _tailCutoff != null) return;
    final tail = renderedTail ?? _renderedTail;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!mounted ||
          !_ready ||
          !_visible ||
          !_atLatest ||
          _tailCutoff != null ||
          tail == 0) {
        return;
      }
      final current = _provider!.messagesFor(_id);
      if (current.isEmpty ||
          current.last.id != tail ||
          _renderedTail != tail ||
          (_scroll.hasClients && _scroll.offset > 32)) {
        return;
      }
      _laidOutTail = tail;
      _syncVisibility();
      unawaited(_provider!.markVisibleRead(_id));
    });
  }

  Future<void> _recover({bool manual = false}) async {
    if (_recovering || !mounted) return;
    final status = _provider?.connectionStatus;
    if (!manual &&
        (status == ChatConnectionStatus.connecting ||
            status == ChatConnectionStatus.reconnecting)) {
      return;
    }
    final now = DateTime.now();
    if (!manual &&
        _lastRecoverAt != null &&
        now.difference(_lastRecoverAt!) < const Duration(seconds: 2)) {
      return;
    }
    _lastRecoverAt = now;
    _recovering = true;
    setState(() => _ready = false);
    _syncVisibility();
    try {
      if (!_provider!.isConnected) await _provider!.reconnect();
      if (!mounted || !_routeCurrent) return;
      if (_provider!.activeConversationId != _id) {
        await _provider!.openConversation(_id);
      } else {
        await _provider!.resync();
      }
      if (!mounted) return;
      setState(
        () => _ready =
            _provider!.isConnected && _provider!.roomError(_id) == null,
      );
      _syncVisibility();
      unawaited(_loadAccessToken());
      // Wait for a build containing all recovered messages before marking read.
    } catch (error) {
      _feedback(ChatProvider.friendlyError(error));
    } finally {
      _recovering = false;
    }
  }

  void _toggleSearch() {
    setState(() {
      _searching = !_searching;
      _searchDebounce?.cancel();
      if (!_searching) {
        _searchController.clear();
        _searchResults = const [];
        _searchError = null;
        _searchLoading = false;
        _searchRequest++;
      }
    });
  }

  void _onSearchChanged(String value) {
    _searchDebounce?.cancel();
    final trimmed = value.trim();
    if (trimmed.isEmpty) {
      setState(() {
        _searchResults = const [];
        _searchError = null;
        _searchLoading = false;
        _searchRequest++;
      });
      return;
    }
    _searchDebounce = Timer(const Duration(milliseconds: 300), () {
      if (mounted) unawaited(_runSearch(trimmed));
    });
  }

  Future<void> _runSearch(String query) async {
    final trimmed = query.trim();
    if (trimmed.isEmpty || !mounted) return;
    final requestId = ++_searchRequest;
    setState(() {
      _searchLoading = true;
      _searchError = null;
    });
    try {
      final page = await _provider!.searchMessages(_id, trimmed);
      if (!mounted || requestId != _searchRequest) return;
      setState(() {
        _searchResults = page.items.reversed.toList();
      });
    } catch (error) {
      if (!mounted || requestId != _searchRequest) return;
      setState(() => _searchError = ChatProvider.friendlyError(error));
    } finally {
      if (mounted && requestId == _searchRequest) {
        setState(() => _searchLoading = false);
      }
    }
  }

  void _feedback(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
        .showSnackBar(SnackBar(content: Text(message)));
  }

  Future<void> _guard(Future<void> Function() work) async {
    try {
      await work();
    } catch (error) {
      _feedback(ChatProvider.friendlyError(error));
    }
  }

  void _onComposerChanged() {
    _provider?.saveDraft(_id, _composer.text);
    _typingTimer?.cancel();
    if (_composer.text.trim().isEmpty || !_visible) {
      _stopTyping();
      return;
    }
    final now = DateTime.now();
    if (_lastTyping == null ||
        now.difference(_lastTyping!) >= const Duration(seconds: 2)) {
      _lastTyping = now;
      unawaited(_provider!.sendTyping(true));
    }
    _typingTimer = Timer(const Duration(milliseconds: 2500), _stopTyping);
  }

  void _stopTyping() {
    final wasTyping = _lastTyping != null;
    _typingTimer?.cancel();
    _lastTyping = null;
    if (wasTyping) {
      unawaited(_provider?.sendTyping(false) ?? Future<void>.value());
    }
  }

  Future<void> _send() async {
    if (_sending || _provider!.isSending || !_canSend) return;
    final original = _composer.text;
    final text = original.trim();
    final attachment = _attachment;
    if (text.isEmpty && attachment == null) return;
    if (text.length > 4000) {
      _feedback('Message cannot exceed 4,000 characters.');
      return;
    }
    setState(() => _sending = true);
    try {
      if (attachment == null) {
        await _provider!.sendText(_id, text);
      } else if (attachment.image) {
        await _provider!.sendImageBytes(
          _id,
          attachment.bytes,
          attachment.name,
          caption: text,
        );
      } else {
        await _provider!.sendFileBytes(
          _id,
          attachment.bytes,
          attachment.name,
          caption: text,
        );
      }
      if (!mounted) return;
      if (_composer.text == original) _composer.clear();
      if (identical(_attachment, attachment)) {
        setState(() => _attachment = null);
      }
      _stopTyping();
      _jumpLatest();
    } catch (error) {
      _feedback(ChatProvider.friendlyError(error));
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  Future<void> _pickImage(ImageSource source) async {
    if (_picking) return;
    _picking = true;
    try {
      final picked = await _overlay(() => _picker.pickImage(source: source));
      if (picked == null || !mounted) return;
      if (await picked.length() > AppConfig.maxUploadBytes) {
        _feedback('Image exceeds the 10 MB upload limit.');
        return;
      }
      final bytes = await picked.readAsBytes();
      if (bytes.length > AppConfig.maxUploadBytes) {
        _feedback('Image exceeds the 10 MB upload limit.');
        return;
      }
      if (mounted) {
        setState(
          () => _attachment = _PendingAttachment(bytes, picked.name, true),
        );
      }
    } catch (_) {
      _feedback('Unable to select an image. Check permissions and retry.');
    } finally {
      _picking = false;
    }
  }

  Future<void> _pickFile() async {
    if (_picking) return;
    _picking = true;
    try {
      final picked = await _overlay(() => FilePicker.pickFile());
      if (picked == null || !mounted) return;
      final length = picked.lengthSync() ?? await picked.length();
      if (length != null && length > AppConfig.maxUploadBytes) {
        _feedback('File exceeds the 10 MB upload limit.');
        return;
      }
      final bytes = await picked.readAsBytes();
      if (bytes.length > AppConfig.maxUploadBytes) {
        _feedback('File exceeds the 10 MB upload limit.');
        return;
      }
      if (mounted) {
        setState(
          () => _attachment = _PendingAttachment(bytes, picked.name, false),
        );
      }
    } catch (_) {
      _feedback('Unable to select a file. Check permissions and retry.');
    } finally {
      _picking = false;
    }
  }

  Future<void> _loadAccessToken() async {
    final storage = context.read<TokenStorage?>();
    if (storage == null) {
      if (mounted && _tokenLoading) {
        setState(() => _tokenLoading = false);
      }
      return;
    }
    try {
      final token = await storage.readAccessToken();
      if (!mounted) return;
      if (token != _accessToken || _tokenLoading) {
        setState(() {
          _accessToken = token;
          _tokenLoading = false;
        });
      }
    } catch (_) {
      if (mounted && _tokenLoading) {
        setState(() => _tokenLoading = false);
      }
    }
  }

  bool _isProtectedChatAttachment(String url) {
    final uri = Uri.tryParse(url);
    final base = Uri.tryParse(AppConfig.baseUrl);
    if (uri == null || base == null) return false;
    return uri.scheme == base.scheme &&
        uri.host == base.host &&
        uri.port == base.port &&
        uri.path.toLowerCase().startsWith('/attachments/chat/');
  }

  Map<String, String>? _mediaHeaders(String url) {
    final token = _accessToken;
    if (token == null || token.isEmpty || !_isProtectedChatAttachment(url)) {
      return null;
    }
    return {'Authorization': 'Bearer $token'};
  }

  Future<void> _openUrl(String url) async {
    var uri = Uri.tryParse(url);
    if (uri == null || !['http', 'https'].contains(uri.scheme)) {
      _feedback('Attachment URL is invalid.');
      return;
    }
    if (_isProtectedChatAttachment(url)) {
      final token =
          await context.read<TokenStorage?>()?.readAccessToken() ??
          _accessToken;
      if (token != null && token.isNotEmpty) {
        final query = Map<String, String>.from(uri.queryParameters);
        query['access_token'] = token;
        uri = uri.replace(queryParameters: query);
      }
    }
    try {
      if (!await launchUrl(uri, mode: LaunchMode.externalApplication)) {
        _feedback('Unable to open attachment.');
      }
    } catch (_) {
      _feedback('Unable to open attachment.');
    }
  }

  void _openImage(String url) {
    final headers = _mediaHeaders(url);
    unawaited(
      _overlay<void>(
        () => showDialog<void>(
          context: context,
          builder: (dialogContext) => Dialog.fullscreen(
            child: Scaffold(
              appBar: AppBar(
                title: const Text('Image attachment'),
                actions: [
                  IconButton(
                    tooltip: 'Open image in browser',
                    onPressed: () => _openUrl(url),
                    icon: const Icon(Icons.open_in_new),
                  ),
                ],
              ),
              body: InteractiveViewer(
                minScale: .8,
                maxScale: 5,
                child: Center(
                  child: Image.network(
                    url,
                    headers: headers,
                    fit: BoxFit.contain,
                    errorBuilder: (_, _, _) => const Text('Image unavailable'),
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }

  Future<String?> _textDialog(String title, String initial, int limit) async {
    final controller = TextEditingController(text: initial);
    try {
      return await _overlay(
        () => showDialog<String>(
          context: context,
          builder: (dialogContext) => AlertDialog(
            title: Text(title),
            content: TextField(
              controller: controller,
              autofocus: true,
              maxLength: limit,
              minLines: 1,
              maxLines: 5,
            ),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(dialogContext),
                child: const Text('Cancel'),
              ),
              FilledButton(
                onPressed: () {
                  if (controller.text.trim().isNotEmpty) {
                    Navigator.pop(dialogContext, controller.text.trim());
                  }
                },
                child: const Text('Save'),
              ),
            ],
          ),
        ),
      );
    } finally {
      controller.dispose();
    }
  }

  Future<bool> _confirm(String title, String text) async =>
      await _overlay(
        () => showDialog<bool>(
          context: context,
          builder: (dialogContext) => AlertDialog(
            title: Text(title),
            content: Text(text),
            actions: [
              TextButton(
                onPressed: () => Navigator.pop(dialogContext, false),
                child: const Text('Cancel'),
              ),
              FilledButton(
                onPressed: () => Navigator.pop(dialogContext, true),
                child: const Text('Confirm'),
              ),
            ],
          ),
        ),
      ) ==
      true;

  Future<void> _edit(ChatMessage message) async {
    final text = await _textDialog('Edit message', message.content, 4000);
    if (text != null && text != message.content && mounted) {
      await _guard(() => _provider!.editMessage(message.id, text));
    }
  }

  Future<void> _delete(ChatMessage message) async {
    if (await _confirm('Delete message', 'Delete this message for everyone?') &&
        mounted) {
      await _guard(() => _provider!.deleteMessage(message));
    }
  }

  Future<void> _leave() async {
    if (!await _confirm(
          'Leave conversation',
          'You will no longer receive messages in this conversation.',
        ) ||
        !mounted) {
      return;
    }
    await _guard(() async {
      await _provider!.leaveConversation(_id);
      if (mounted) Navigator.of(context).pop();
    });
  }

  Future<void> _rename(ConversationSummary conversation) async {
    final title = await _textDialog(
      'Rename group',
      conversation.title ?? '',
      100,
    );
    if (title != null && mounted) {
      await _guard(() => _provider!.renameGroup(_id, title));
    }
  }

  Future<void> _addMembers(ConversationSummary conversation) async {
    final ids = await _overlay(
      () => showModalBottomSheet<List<int>>(
        context: context,
        isScrollControlled: true,
        useSafeArea: true,
        builder: (_) => ChatFriendsPicker(
          addMembers: true,
          excludedIds: conversation.members.map((m) => m.userId).toSet(),
        ),
      ),
    );
    if (ids != null && ids.isNotEmpty && mounted) {
      await _guard(() => _provider!.addMembers(_id, ids));
    }
  }

  Future<void> _members() async {
    await _overlay<void>(
      () => showModalBottomSheet<void>(
        context: context,
        useSafeArea: true,
        builder: (sheetContext) => Consumer<ChatProvider>(
          builder: (_, provider, _) {
            final conversation =
                provider.conversationById(_id) ?? widget.conversation;
            return SizedBox(
              height: MediaQuery.sizeOf(sheetContext).height * .65,
              child: Column(
                children: [
                  ListTile(
                    title: const Text('Group members'),
                    trailing: IconButton(
                      tooltip: 'Close',
                      onPressed: () => Navigator.pop(sheetContext),
                      icon: const Icon(Icons.close),
                    ),
                  ),
                  Expanded(
                    child: ListView(
                      children: conversation.members
                          .map(
                            (member) => ListTile(
                              leading: UserAvatar(
                                name: member.name,
                                imageUrl: member.profilePictureUrl,
                                isDeleted: member.isDeleted,
                                radius: 20,
                              ),
                              title: Text(member.name),
                              subtitle: Text(
                                '${member.role}${member.isOnline ? ' · Online' : ''}',
                              ),
                              onTap:
                                  member.isDeleted || widget.onUserTap == null
                                  ? null
                                  : () {
                                      Navigator.pop(sheetContext);
                                      widget.onUserTap!(member.userId);
                                    },
                              trailing:
                                  conversation.myRole != 'Owner' ||
                                      member.userId == widget.currentUserId
                                  ? null
                                  : PopupMenuButton<String>(
                                      tooltip: 'Member actions',
                                      itemBuilder: (_) => [
                                        if (!member.isDeleted)
                                          const PopupMenuItem(
                                            value: 'owner',
                                            child: Text('Make owner'),
                                          ),
                                        const PopupMenuItem(
                                          value: 'remove',
                                          child: Text('Remove member'),
                                        ),
                                      ],
                                      onSelected: (action) async {
                                        final transfer = action == 'owner';
                                        if (await _confirm(
                                              transfer
                                                  ? 'Transfer ownership'
                                                  : 'Remove member',
                                              transfer
                                                  ? 'Make ${member.name} the group owner? You will become a member.'
                                                  : 'Remove ${member.name} from this group?',
                                            ) &&
                                            mounted) {
                                          await _guard(
                                            () => transfer
                                                ? provider.transferOwnership(
                                                    _id,
                                                    member.userId,
                                                  )
                                                : provider.removeMember(
                                                    _id,
                                                    member.userId,
                                                  ),
                                          );
                                        }
                                      },
                                    ),
                            ),
                          )
                          .toList(),
                    ),
                  ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }

  Future<void> _openCallHistory(ConversationSummary conversation) async {
    final repo = context.read<CallRepository?>();
    if (repo == null) return;
    await _overlay<void>(
      () => showModalBottomSheet<void>(
        context: context,
        isScrollControlled: true,
        useSafeArea: true,
        builder: (_) => CallHistorySheet(
          currentUserId: widget.currentUserId,
          title: conversation.displayTitle(widget.currentUserId),
          loadPage: ({required skip, required take}) =>
              repo.getHistory(_id, skip: skip, take: take),
        ),
      ),
    );
  }

  String _dayLabel(DateTime day) =>
      '${day.day.toString().padLeft(2, '0')}/${day.month.toString().padLeft(2, '0')}/${day.year}';

  @override
  Widget build(BuildContext context) {
    final provider = context.watch<ChatProvider>();
    final calls = context.watch<CallController?>();
    final conversation = provider.conversationById(_id) ?? widget.conversation;
    final all = provider.messagesFor(_id);
    final messages = all
        .where((m) => _tailCutoff == null || m.id <= _tailCutoff!)
        .toList()
        .reversed
        .toList();
    final buffered = _tailCutoff == null
        ? 0
        : all.where((m) => m.id > _tailCutoff!).length;
    final other = conversation.otherMember(widget.currentUserId);
    final title = conversation.displayTitle(widget.currentUserId);
    final loading = provider.isLoadingMessages(_id);
    final roomError = provider.roomError(_id);
    final busy = _sending || provider.isSending;
    final unavailable = _opened && provider.activeConversationId != _id;
    final names = provider.typingNames(_id);
    final theme = Theme.of(context);
    _renderedTail = messages.isEmpty ? 0 : messages.first.id;
    if (all.isNotEmpty && !loading && _ready) _scheduleRead(_renderedTail);
    return Scaffold(
      appBar: AppBar(
        titleSpacing: 0,
        title: _searching
            ? TextField(
                controller: _searchController,
                autofocus: true,
                textInputAction: TextInputAction.search,
                onChanged: _onSearchChanged,
                onSubmitted: (value) => unawaited(_runSearch(value)),
                decoration: const InputDecoration(
                  hintText: 'Search messages…',
                  border: InputBorder.none,
                  isDense: true,
                ),
              )
            : InkWell(
          onTap: conversation.isGroup
              ? _members
              : other != null && !other.isDeleted && widget.onUserTap != null
              ? () => widget.onUserTap!(other.userId)
              : null,
          child: Row(
            children: [
              if (conversation.isGroup)
                const CircleAvatar(
                  radius: 17,
                  child: Icon(Icons.groups_outlined, size: 20),
                )
              else
                UserAvatar(
                  name: other?.name ?? title,
                  imageUrl: other?.profilePictureUrl,
                  isDeleted: other?.isDeleted ?? false,
                  radius: 17,
                ),
              const SizedBox(width: 10),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      title,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: theme.textTheme.titleMedium,
                    ),
                    Text(
                      conversation.isGroup
                          ? '${conversation.members.length} members'
                          : other?.isDeleted == true
                          ? 'Account unavailable'
                          : other?.isOnline == true
                          ? 'Online'
                          : 'Offline',
                      style: theme.textTheme.labelSmall,
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
        actions: [
          if (_searching)
            IconButton(
              tooltip: 'Close search',
              onPressed: _toggleSearch,
              icon: const Icon(Icons.close),
            )
          else ...[
            IconButton(
              tooltip: 'Search messages',
              onPressed: _toggleSearch,
              icon: const Icon(Icons.search),
            ),
            if (calls?.canCall(conversation) == true) ...[
              IconButton(
                tooltip: 'Start audio call',
                onPressed: () =>
                    unawaited(calls!.start(conversation, CallKind.audio)),
                icon: const Icon(Icons.call_outlined),
              ),
              IconButton(
                tooltip: 'Start video call',
                onPressed: () =>
                    unawaited(calls!.start(conversation, CallKind.video)),
                icon: const Icon(Icons.videocam_outlined),
              ),
            ],
            PopupMenuButton<String>(
            tooltip: 'Conversation options',
            onSelected: (value) {
              switch (value) {
                case 'mute':
                  unawaited(
                    _guard(() => provider.setMute(_id, !conversation.isMuted)),
                  );
                case 'members':
                  unawaited(_members());
                case 'rename':
                  unawaited(_rename(conversation));
                case 'add':
                  unawaited(_addMembers(conversation));
                case 'call_history':
                  unawaited(_openCallHistory(conversation));
                case 'leave':
                  unawaited(_leave());
              }
            },
            itemBuilder: (_) => [
              PopupMenuItem(
                value: 'mute',
                child: Text(
                  conversation.isMuted
                      ? 'Unmute conversation'
                      : 'Mute conversation',
                ),
              ),
              if (!conversation.isGroup &&
                  context.read<CallRepository?>() != null)
                const PopupMenuItem(
                  value: 'call_history',
                  child: Text('Call history'),
                ),
              if (conversation.isGroup)
                const PopupMenuItem(
                  value: 'members',
                  child: Text('View members'),
                ),
              if (conversation.isGroup && conversation.myRole == 'Owner') ...[
                const PopupMenuItem(
                  value: 'rename',
                  child: Text('Rename group'),
                ),
                const PopupMenuItem(value: 'add', child: Text('Add friends')),
              ],
              const PopupMenuItem(
                value: 'leave',
                child: Text('Leave conversation'),
              ),
            ],
          ),
          ],
        ],
      ),
      body: Column(
        children: [
          if (unavailable)
            MaterialBanner(
              content: const Text(
                'You are no longer viewing an active conversation.',
              ),
              actions: [
                TextButton(
                  onPressed: () => Navigator.of(context).pop(),
                  child: const Text('Back to Messages'),
                ),
              ],
            )
          else if (!provider.isConnected || roomError != null || !_ready)
            MaterialBanner(
              content: Text(
                !provider.isConnected
                    ? (provider.connectionStatus ==
                                  ChatConnectionStatus.connecting ||
                              provider.connectionStatus ==
                                  ChatConnectionStatus.reconnecting
                          ? 'Connecting to chat…'
                          : 'Chat is offline. Your draft and attachment are kept.')
                    : (roomError ?? 'Refreshing conversation…'),
              ),
              actions: [
                TextButton(
                  onPressed:
                      _recovering ||
                          provider.connectionStatus ==
                              ChatConnectionStatus.connecting ||
                          provider.connectionStatus ==
                              ChatConnectionStatus.reconnecting
                      ? null
                      : () => _recover(manual: true),
                  child: const Text('Retry'),
                ),
              ],
            ),
          if (_searching && _searchController.text.trim().isNotEmpty)
            Expanded(
              child: _searchLoading
                  ? const Center(child: CircularProgressIndicator())
                  : _searchError != null
                  ? Center(
                      child: Padding(
                        padding: const EdgeInsets.all(24),
                        child: Column(
                          mainAxisSize: MainAxisSize.min,
                          children: [
                            Text(_searchError!),
                            TextButton(
                              onPressed: () =>
                                  _runSearch(_searchController.text),
                              child: const Text('Retry'),
                            ),
                          ],
                        ),
                      ),
                    )
                  : _searchResults.isEmpty
                  ? const Center(
                      child: Padding(
                        padding: EdgeInsets.all(24),
                        child: Text('No matching messages found.'),
                      ),
                    )
                  : ListView.builder(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 14,
                        vertical: 12,
                      ),
                      itemCount: _searchResults.length,
                      itemBuilder: (_, index) {
                        final message = _searchResults[index];
                        final mine = message.senderId == widget.currentUserId;
                        return _MessageBubble(
                          message: message,
                          mine: mine,
                          group: conversation.isGroup,
                          mediaHeaders: _mediaHeaders,
                          deferImage: (url) =>
                              _tokenLoading && _isProtectedChatAttachment(url),
                          onImage: _openImage,
                          onFile: (url) => unawaited(_openUrl(url)),
                          onUser:
                              message.senderId == null ||
                                  message.isDeletedUser ||
                                  widget.onUserTap == null
                              ? null
                              : () => widget.onUserTap!(message.senderId!),
                        );
                      },
                    ),
            )
          else
            Expanded(
            child: Stack(
              children: [
                if (loading && messages.isEmpty)
                  const Center(child: CircularProgressIndicator())
                else if (messages.isEmpty)
                  const Center(
                    child: Padding(
                      padding: EdgeInsets.all(24),
                      child: Text(
                        'No messages yet. Send a message, image, or file.',
                      ),
                    ),
                  )
                else
                  ListView.builder(
                    controller: _scroll,
                    reverse: true,
                    padding: const EdgeInsets.symmetric(
                      horizontal: 14,
                      vertical: 12,
                    ),
                    itemCount:
                        messages.length +
                        (provider.hasMoreMessages(_id) ? 1 : 0),
                    findChildIndexCallback: (key) {
                      if (key is! ValueKey<int>) return null;
                      final index = messages.indexWhere(
                        (m) => m.id == key.value,
                      );
                      return index < 0 ? null : index;
                    },
                    itemBuilder: (_, index) {
                      if (index == messages.length) {
                        return Center(
                          child: TextButton(
                            onPressed: provider.isLoadingOlderMessages(_id)
                                ? null
                                : () => provider.loadOlderMessages(_id),
                            child: Text(
                              provider.isLoadingOlderMessages(_id)
                                  ? 'Loading…'
                                  : 'Load earlier messages',
                            ),
                          ),
                        );
                      }
                      final message = messages[index];
                      final previousDate = index + 1 < messages.length
                          ? messages[index + 1].dateSent
                          : null;
                      final day = message.dateSent;
                      final showDay =
                          day != null &&
                          (previousDate == null ||
                              day.year != previousDate.year ||
                              day.month != previousDate.month ||
                              day.day != previousDate.day);
                      final mine = message.senderId == widget.currentUserId;
                      return Column(
                        key: ValueKey<int>(message.id),
                        children: [
                          if (showDay)
                            Padding(
                              padding: const EdgeInsets.symmetric(vertical: 12),
                              child: Text(
                                _dayLabel(day),
                                style: theme.textTheme.labelSmall,
                              ),
                            ),
                          _MessageBubble(
                            message: message,
                            mine: mine,
                            group: conversation.isGroup,
                            mediaHeaders: _mediaHeaders,
                            deferImage: (url) =>
                                _tokenLoading &&
                                _isProtectedChatAttachment(url),
                            seen:
                                mine &&
                                    !message.isDeleted &&
                                    !message.isSystem &&
                                    !message.isCallLog
                                ? provider.seenLabel(_id, message)
                                : null,
                            onImage: _openImage,
                            onFile: (url) => unawaited(_openUrl(url)),
                            onUser:
                                message.senderId == null ||
                                    message.isDeletedUser ||
                                    widget.onUserTap == null
                                ? null
                                : () => widget.onUserTap!(message.senderId!),
                            onEdit: mine && message.isText && !message.isDeleted
                                ? () => _edit(message)
                                : null,
                            onDelete:
                                mine &&
                                    !message.isSystem &&
                                    !message.isCallLog &&
                                    !message.isDeleted
                                ? () => _delete(message)
                                : null,
                          ),
                        ],
                      );
                    },
                  ),
                if (!_atLatest || buffered > 0)
                  Positioned(
                    bottom: 12,
                    right: 14,
                    child: FilledButton.tonalIcon(
                      onPressed: _jumpLatest,
                      icon: const Icon(Icons.arrow_downward, size: 18),
                      label: Text(
                        buffered > 0
                            ? '$buffered new messages'
                            : 'Jump to latest',
                      ),
                    ),
                  ),
              ],
            ),
          ),
          if (names.isNotEmpty && _visible)
            Padding(
              padding: const EdgeInsets.all(6),
              child: Text(
                '${names.join(', ')} typing…',
                style: theme.textTheme.labelSmall,
              ),
            ),
          SafeArea(
            top: false,
            child: Container(
              padding: const EdgeInsets.all(8),
              decoration: BoxDecoration(
                color: theme.colorScheme.surface,
                border: Border(top: BorderSide(color: theme.dividerColor)),
              ),
              child: Column(
                children: [
                  if (_attachment != null)
                    ListTile(
                      dense: true,
                      contentPadding: const EdgeInsets.symmetric(horizontal: 8),
                      leading: _attachment!.image
                          ? Image.memory(
                              _attachment!.bytes,
                              width: 40,
                              height: 40,
                              fit: BoxFit.cover,
                            )
                          : const Icon(Icons.insert_drive_file_outlined),
                      title: Text(
                        _attachment!.name,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                      ),
                      subtitle: const Text(
                        'Ready to send · Kept if sending fails',
                      ),
                      trailing: IconButton(
                        tooltip: 'Remove attachment',
                        onPressed: busy
                            ? null
                            : () => setState(() => _attachment = null),
                        icon: const Icon(Icons.close),
                      ),
                    ),
                  Row(
                    crossAxisAlignment: CrossAxisAlignment.end,
                    children: [
                      PopupMenuButton<String>(
                        tooltip: 'Attach image or file',
                        enabled: !busy && !_picking,
                        icon: const Icon(Icons.add_circle_outline),
                        onSelected: (value) {
                          if (value == 'file') {
                            unawaited(_pickFile());
                          } else {
                            unawaited(
                              _pickImage(
                                value == 'camera'
                                    ? ImageSource.camera
                                    : ImageSource.gallery,
                              ),
                            );
                          }
                        },
                        itemBuilder: (_) => const [
                          PopupMenuItem(
                            value: 'gallery',
                            child: Text('Photo library'),
                          ),
                          PopupMenuItem(value: 'camera', child: Text('Camera')),
                          PopupMenuItem(value: 'file', child: Text('File')),
                        ],
                      ),
                      Expanded(
                        child: TextField(
                          controller: _composer,
                          minLines: 1,
                          maxLines: 4,
                          maxLength: 4000,
                          decoration: const InputDecoration(
                            hintText: 'Write a message',
                            counterText: '',
                            isDense: true,
                          ),
                          textInputAction: TextInputAction.newline,
                        ),
                      ),
                      const SizedBox(width: 8),
                      ValueListenableBuilder<TextEditingValue>(
                        valueListenable: _composer,
                        builder: (_, value, _) => IconButton.filled(
                          tooltip: 'Send message',
                          onPressed:
                              busy ||
                                  unavailable ||
                                  !_canSend ||
                                  (value.text.trim().isEmpty &&
                                      _attachment == null)
                              ? null
                              : _send,
                          icon: busy
                              ? const SizedBox(
                                  width: 18,
                                  height: 18,
                                  child: CircularProgressIndicator(
                                    strokeWidth: 2,
                                  ),
                                )
                              : const Icon(Icons.send_outlined),
                        ),
                      ),
                    ],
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

class _MessageBubble extends StatelessWidget {
  final ChatMessage message;
  final bool mine;
  final bool group;
  final String? seen;
  final Map<String, String>? Function(String url)? mediaHeaders;
  final bool Function(String url)? deferImage;
  final void Function(String) onImage;
  final void Function(String) onFile;
  final VoidCallback? onUser;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;
  const _MessageBubble({
    required this.message,
    required this.mine,
    required this.group,
    this.seen,
    this.mediaHeaders,
    this.deferImage,
    required this.onImage,
    required this.onFile,
    this.onUser,
    this.onEdit,
    this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    if (message.isSystem || message.isCallLog) {
      return Padding(
        padding: const EdgeInsets.symmetric(vertical: 10),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          mainAxisSize: MainAxisSize.min,
          children: [
            if (message.isCallLog) const Icon(Icons.call_outlined, size: 16),
            if (message.isCallLog) const SizedBox(width: 6),
            Flexible(
              child: Text(
                message.content,
                textAlign: TextAlign.center,
                style: theme.textTheme.bodySmall,
              ),
            ),
          ],
        ),
      );
    }
    final url = AppConfig.resolveMediaUrl(message.fileUrl);
    return Align(
      alignment: mine ? Alignment.centerRight : Alignment.centerLeft,
      child: Container(
        constraints: BoxConstraints(
          maxWidth: MediaQuery.sizeOf(context).width * .82,
        ),
        margin: const EdgeInsets.only(bottom: 10),
        padding: const EdgeInsets.fromLTRB(12, 8, 12, 8),
        decoration: BoxDecoration(
          color: mine
              ? theme.colorScheme.primaryContainer
              : theme.colorScheme.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(12),
        ),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          mainAxisSize: MainAxisSize.min,
          children: [
            if (group && !mine)
              InkWell(
                onTap: onUser,
                child: Padding(
                  padding: const EdgeInsets.only(bottom: 6),
                  child: Text(
                    message.senderName,
                    style: theme.textTheme.labelSmall?.copyWith(
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ),
            if (!message.isDeleted && message.isImage && url != null)
              InkWell(
                onTap: () => onImage(url),
                child: SizedBox(
                  width: 240,
                  height: 180,
                  child: ClipRRect(
                    borderRadius: BorderRadius.circular(8),
                    child: deferImage?.call(url) == true
                        ? const Center(
                            child: SizedBox(
                              width: 20,
                              height: 20,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            ),
                          )
                        : Image.network(
                            url,
                            headers: mediaHeaders?.call(url),
                            fit: BoxFit.cover,
                            errorBuilder: (_, _, _) =>
                                const Center(child: Text('Image unavailable')),
                          ),
                  ),
                ),
              ),
            if (!message.isDeleted && message.isFile && url != null)
              TextButton.icon(
                style: TextButton.styleFrom(
                  foregroundColor: mine
                      ? theme.colorScheme.onPrimaryContainer
                      : theme.colorScheme.primary,
                ),
                onPressed: () => onFile(url),
                icon: const Icon(Icons.download_outlined),
                label: Text(
                  message.attachmentFileName,
                  maxLines: 2,
                  overflow: TextOverflow.ellipsis,
                ),
              ),
            if (message.isDeleted || message.content.isNotEmpty)
              Padding(
                padding: const EdgeInsets.symmetric(vertical: 4),
                child: Text(
                  message.isDeleted ? 'Message deleted' : message.content,
                  style: TextStyle(
                    color: mine
                        ? theme.colorScheme.onPrimaryContainer
                        : theme.colorScheme.onSurface,
                  ),
                ),
              ),
            Text(
              '${DateFormatter.formatTimeOnly(message.dateSent)}${message.dateEdited == null ? '' : ' · Edited'}${seen == null ? '' : ' · $seen'}',
              style: theme.textTheme.labelSmall?.copyWith(
                color: mine
                    ? theme.colorScheme.onPrimaryContainer.withValues(
                        alpha: 0.78,
                      )
                    : theme.colorScheme.onSurfaceVariant,
              ),
            ),
            if (onEdit != null || onDelete != null)
              Row(
                mainAxisSize: MainAxisSize.min,
                children: [
                  if (onEdit != null)
                    TextButton(
                      style: TextButton.styleFrom(
                        foregroundColor: mine
                            ? theme.colorScheme.onPrimaryContainer
                            : theme.colorScheme.primary,
                      ),
                      onPressed: onEdit,
                      child: const Text('Edit'),
                    ),
                  if (onDelete != null)
                    TextButton(
                      style: TextButton.styleFrom(
                        foregroundColor: mine
                            ? theme.colorScheme.onPrimaryContainer
                            : theme.colorScheme.error,
                      ),
                      onPressed: onDelete,
                      child: const Text('Delete'),
                    ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}
