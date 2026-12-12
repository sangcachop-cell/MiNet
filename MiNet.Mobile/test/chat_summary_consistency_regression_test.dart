import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';

Map<String, dynamic> message({
  bool deleted = false,
  String content = 'Original',
  String? edited,
  int id = 100,
}) => {
  'id': id,
  'conversationId': 42,
  'senderId': 2,
  'senderName': 'Peer',
  'content': content,
  'type': 1,
  'fileUrl': '/attachments/chat/private.png',
  'dateSent': '2026-12-06T01:00:00',
  'isDeleted': deleted,
  'dateEdited': edited,
};
Map<String, dynamic> summary({
  Map<String, dynamic>? last,
  String role = 'Member',
  int unread = 2,
  bool muted = false,
  String title = 'Group',
}) => {
  'id': 42,
  'isGroup': true,
  'title': title,
  'myRole': role,
  'isMuted': muted,
  'lastReadMessageId': 50,
  'lastReadAt': '2026-12-06T00:00:00',
  'dateCreated': '2026-12-05T00:00:00',
  'updatedAt': '2026-12-06T01:00:00',
  'unreadCount': unread,
  'totalUnreadCount': 20 + unread,
  'lastMessage': last ?? message(),
  'members': [
    {'userId': 1, 'name': 'Me', 'role': role, 'lastReadMessageId': 50},
    {
      'userId': 2,
      'name': 'Peer',
      'role': role == 'Owner' ? 'Member' : 'Owner',
      'lastReadMessageId': 50,
    },
  ],
};
PagedConversations page(Map<String, dynamic> value) => PagedConversations(
  items: [ConversationSummary.fromJson(value)],
  totalCount: 1,
  totalUnreadCount: value['totalUnreadCount'] as int,
  hasMore: false,
);

class Signals extends SignalRService {
  final updates = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  final deletions = StreamController<Map<String, dynamic>>.broadcast(
    sync: true,
  );
  final edits = StreamController<Map<String, dynamic>>.broadcast(sync: true);
  Signals() : super(tokenStorage: MemoryTokenStorage());
  @override
  Stream<Map<String, dynamic>> get onConversationUpdated => updates.stream;
  @override
  Stream<Map<String, dynamic>> get onMessageDeleted => deletions.stream;
  @override
  Stream<Map<String, dynamic>> get onMessageUpdated => edits.stream;
  @override
  Future<void> joinConversation(int id) async {}
  @override
  Future<void> leaveConversation(int id) async {}
  @override
  Future<void> setActiveConversation(int id, bool active) async {}
  @override
  Future<void> sendTyping(int id, bool typing) async {}
  @override
  Future<void> dispose() async {
    await updates.close();
    await deletions.close();
    await edits.close();
    await super.dispose();
  }
}

class Repository extends ChatRepository {
  Map<String, dynamic> server = summary();
  String? hold;
  final entered = Completer<void>();
  final response = Completer<ConversationSummary>();
  final listResponse = Completer<PagedConversations>();
  int gets = 0;
  Repository()
    : super(apiClient: ApiClient(tokenStorage: MemoryTokenStorage()));
  Future<ConversationSummary> result(String action) {
    if (hold == action) {
      hold = null;
      entered.complete();
      return response.future;
    }
    return Future.value(ConversationSummary.fromJson(server));
  }

  @override
  Future<ConversationSummary> getConversation(int id) {
    gets++;
    return result('get');
  }

  @override
  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) {
    if (hold == 'list') {
      hold = null;
      entered.complete();
      return listResponse.future;
    }
    return Future.value(page(server));
  }

  @override
  Future<ConversationSummary> setMute(int id, bool muted) => result('mute');
  @override
  Future<ConversationSummary> addMembers(int id, List<int> ids) =>
      result('members');
  @override
  Future<ConversationSummary> renameGroup(int id, String title) =>
      result('rename');
  @override
  Future<ConversationSummary> transferOwnership(int id, int userId) =>
      result('owner');
  @override
  Future<void> deleteMessage(int id) async {}
  @override
  Future<PagedMessages> getMessages(
    int id, {
    int skip = 0,
    int take = 50,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async => PagedMessages(
    items: [
      ChatMessage.fromJson(server['lastMessage'] as Map<String, dynamic>),
    ],
    skip: 0,
    take: 50,
    totalCount: 1,
    hasMore: false,
    latestMessageId: 100,
  );
}

Future<void> settle() async {
  for (var n = 0; n < 6; n++) {
    await Future<void>.delayed(Duration.zero);
  }
}

Future<void> runAction(ChatProvider provider, String action) async {
  switch (action) {
    case 'get':
      await provider.getConversation(42);
    case 'list':
      await provider.loadConversations();
    case 'mute':
      await provider.setMute(42, true);
    case 'rename':
      await provider.renameGroup(42, 'Renamed');
    case 'owner':
      await provider.transferOwnership(42, 2);
    case 'members':
      await provider.addMembers(42, [3]);
  }
}

void main() {
  late Repository repo;
  late Signals signals;
  late ChatProvider provider;
  setUp(() async {
    repo = Repository();
    signals = Signals();
    provider = ChatProvider(repository: repo, signalR: signals)
      ..setCurrentUser(1);
    await provider.loadConversations();
  });
  tearDown(() async {
    provider.dispose();
    await signals.dispose();
  });

  for (final open in [false, true]) {
    for (final scenario in [
      'delete',
      'edit',
      'promote',
      'demote',
      'unread N-1',
    ]) {
      for (final action in [
        'get',
        'list',
        'mute',
        'rename',
        'owner',
        'members',
      ]) {
        test(
          '${open ? "room" : "sidebar"} $action immutable S0 cannot undo live $scenario with equal message/read/time cursors',
          () async {
            if (scenario == 'demote') {
              repo.server = summary(role: 'Owner');
              signals.updates.add(repo.server);
            }
            if (open) await provider.openConversation(42);
            final old = Map<String, dynamic>.from(repo.server);
            repo.hold = action;
            final pending = runAction(provider, action);
            await repo.entered.future;
            final live = summary(
              last: scenario == 'delete'
                  ? message(deleted: true)
                  : scenario == 'edit'
                  ? message(
                      content: 'Edited live',
                      edited: '2026-12-06T01:05:00',
                    )
                  : null,
              role: scenario == 'promote' ? 'Owner' : 'Member',
              unread: scenario == 'unread N-1' ? 1 : 2,
            );
            repo.server = {
              ...live,
              if (action == 'mute') 'isMuted': true,
              if (action == 'rename') 'title': 'Renamed',
            };
            if (scenario == 'delete') {
              signals.deletions.add(
                live['lastMessage'] as Map<String, dynamic>,
              );
            }
            if (scenario == 'edit') {
              signals.edits.add(live['lastMessage'] as Map<String, dynamic>);
            }
            signals.updates.add(live);
            final accepted = provider.conversationById(42)!;
            expect(accepted.myRole, live['myRole']);
            expect(accepted.unreadCount, live['unreadCount']);
            final ack = {
              ...old,
              if (action == 'mute') 'isMuted': true,
              if (action == 'rename') 'title': 'Renamed',
            };
            if (action == 'list') {
              repo.listResponse.complete(page(ack));
            } else {
              repo.response.complete(ConversationSummary.fromJson(ack));
            }
            await pending;
            final result = provider.conversationById(42)!;
            expect(result.myRole, live['myRole']);
            expect(
              result.members.map((m) => m.role),
              (live['members'] as List).map((m) => m['role']),
            );
            expect(result.unreadCount, live['unreadCount']);
            expect(result.lastMessage!.isDeleted, scenario == 'delete');
            if (scenario == 'delete') {
              expect(result.lastMessage!.content, '');
              expect(result.lastMessage!.fileUrl, isNull);
            }
            if (scenario == 'edit') {
              expect(result.lastMessage!.content, 'Edited live');
            }
            if (action == 'mute') {
              expect(
                result.isMuted,
                isTrue,
                reason: 'Unrelated live fields must not discard a valid mute acknowledgement',
              );
            }
            if (action == 'rename') {
              expect(result.title, 'Renamed');
            }
            expect(
              provider.totalUnreadCount,
              live['totalUnreadCount'],
              reason: 'Do not sum only the loaded page',
            );
            if (open && scenario == 'delete') {
              expect(provider.messagesFor(42).single.isDeleted, isTrue);
              expect(provider.messagesFor(42).single.fileUrl, isNull);
            }
            if (open && scenario == 'edit') {
              expect(provider.messagesFor(42).single.content, 'Edited live');
            }
            await settle();
            expect(provider.conversationById(42)!.myRole, live['myRole']);
            expect(
              repo.gets,
              lessThanOrEqualTo(action == 'get' ? 2 : 1),
              reason: 'Reconcile is bounded, not recursive',
            );
          },
        );
      }
    }
  }
  test(
    'equal edit timestamps preserve accepted content then reconcile once',
    () async {
      repo.server = summary(
        last: message(content: 'Accepted', edited: '2026-12-06T01:05:00'),
      );
      await provider.loadConversations();
      await provider.openConversation(42);
      repo.server = summary(
        last: message(content: 'Authoritative', edited: '2026-12-06T01:05:00'),
      );
      signals.edits.add(repo.server['lastMessage'] as Map<String, dynamic>);
      expect(provider.messagesFor(42).single.content, 'Accepted');
      await settle();
      expect(repo.gets, 1);
      expect(
        provider.conversationById(42)!.lastMessage!.content,
        'Authoritative',
      );
      expect(provider.messagesFor(42).single.content, 'Authoritative');
    },
  );
  test('full replacement requested after tombstone cannot resurrect sidebar content or attachment', () async {
    signals.deletions.add(message(deleted: true));
    expect(provider.conversationById(42)!.lastMessage!.isDeleted, isTrue);
    await provider.loadConversations();
    final value = provider.conversationById(42)!.lastMessage!;
    expect(value.isDeleted, isTrue);
    expect(value.content, '');
    expect(value.fileUrl, isNull);
  });
  test('synthetic deletion without dateEdited defeats an edited open-room message and stale preview', () async {
    repo.server = summary(
      last: message(content: 'Edited', edited: '2026-12-06T01:05:00'),
    );
    await provider.loadConversations();
    await provider.openConversation(42);
    await provider.deleteMessage(provider.messagesFor(42).single);
    await provider.loadConversations();
    expect(provider.messagesFor(42).single.isDeleted, isTrue);
    expect(provider.messagesFor(42).single.content, '');
    expect(provider.messagesFor(42).single.fileUrl, isNull);
    expect(provider.conversationById(42)!.lastMessage!.isDeleted, isTrue);
  });
  test('same-scope stale mute acknowledgement keeps live state and performs at most one reconcile', () async {
    repo.hold = 'mute';
    final pending = provider.setMute(42, false);
    await repo.entered.future;
    repo.server = summary(muted: true);
    signals.updates.add(repo.server);
    repo.response.complete(ConversationSummary.fromJson(summary(muted: false)));
    await pending;
    expect(provider.conversationById(42)!.isMuted, isTrue);
    await settle();
    expect(repo.gets, 1);
  });
}
