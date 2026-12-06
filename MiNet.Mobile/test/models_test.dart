import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/features/auth/models/auth_models.dart';
import 'package:minet_mobile/features/chat/models/chat_models.dart';
import 'package:minet_mobile/features/explore/models/explore_models.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/social/models/social_models.dart';

void main() {
  group('API DTO JSON deserialization', () {
    test('parses AuthResponse and UserProfile matching MiNet backend schema',
        () {
      final auth = AuthResponse.fromJson({
        'accessToken': 'jwt-token',
        'refreshToken': 'refresh-token',
        'expiresIn': 3600,
        'expiresAt': '2026-11-30T11:00:00',
        'user': {
          'id': 7,
          'name': 'Sang Dev',
          'email': 'sang@minet.dev',
          'userName': 'sangdev',
          'profilePictureUrl': '/images/avatar/user.png',
          'bio': 'Backend & Flutter',
          'roles': ['User'],
        },
      });
      expect(auth.accessToken, 'jwt-token');
      expect(auth.user.id, 7);
      expect(auth.user.isAdmin, isFalse);

      final profile = UserProfile.fromJson({
        'id': 7,
        'name': 'Sang Dev',
        'email': 'sang@minet.dev',
        'userName': 'sangdev',
        'gitHubLogin': 'sangcachop-cell',
        'gitHubId': 123456,
        'gitHubSyncedAt': '2026-11-30T09:15:00',
        'roles': ['User'],
        'languages': [
          {'language': 'C#', 'repoCount': 6},
          {'language': 'Dart', 'repoCount': 3},
        ],
      });
      expect(profile.isGitHubLinked, isTrue);
      expect(profile.languages, hasLength(2));
      expect(profile.languages.first.repoCount, 6);
    });

    test('parses PagedPosts with repoShare and comments', () {
      final page = PagedPosts.fromJson({
        'items': [
          {
            'id': 11,
            'content': 'Check this out',
            'imageUrl': '/images/posts/pic.png',
            'language': 'csharp',
            'languageLabel': 'C#',
            'isPrivate': false,
            'isEdited': true,
            'dateCreated': '2026-11-30T08:00:00',
            'dateUpdate': '2026-11-30T08:10:00',
            'likesCount': 4,
            'commentsCount': 1,
            'favoritesCount': 2,
            'isLikedByMe': true,
            'isFavoritedByMe': false,
            'isOwner': true,
            'author': {
              'id': 7,
              'name': 'Sang Dev',
              'userName': 'sangdev',
            },
            'repoShare': {
              'repoFullName': 'tuantran2409/MiNet',
              'repoHtmlUrl': 'https://github.com/tuantran2409/MiNet',
              'stars': 42,
              'forks': 5,
            },
            'comments': [
              {
                'id': 101,
                'content': 'Clean implementation',
                'dateCreated': '2026-11-30T08:15:00',
                'author': {'id': 8, 'name': 'Tuan'},
              },
            ],
          },
        ],
        'skip': 0,
        'take': 20,
        'totalCount': 1,
        'hasMore': false,
      });

      expect(page.items, hasLength(1));
      expect(page.items.first.repoShare?.repoFullName, 'tuantran2409/MiNet');
      expect(page.items.first.comments.single.author.name, 'Tuan');
    });

    test('parses ExploreResponse and ConversationSummary / Notifications', () {
      final explore = ExploreResponse.fromJson({
        'from': '2026-11-23',
        'to': '2026-11-30',
        'sort': 'rising',
        'candidatePool': 50,
        'totalCount': 1000,
        'rateLimited': false,
        'fromCache': true,
        'remainingRequests': 29,
        'repoOfTheDay': {
          'fullName': 'dotnet/aspnetcore',
          'htmlUrl': 'https://github.com/dotnet/aspnetcore',
          'language': 'C#',
          'stars': 35000,
          'forks': 9800,
          'starsPerDay': 12.5,
          'isBookmarked': true,
          'networkShareCount': 3,
        },
        'items': [],
      });
      expect(explore.repoOfTheDay?.fullName, 'dotnet/aspnetcore');
      expect(explore.repoOfTheDay?.isBookmarked, isTrue);

      final conv = ConversationSummary.fromJson({
        'id': 5,
        'title': null,
        'isGroup': false,
        'dateCreated': '2026-11-30T07:00:00',
        'members': [
          {'userId': 7, 'name': 'Sang Dev', 'isDeleted': false},
          {'userId': 8, 'name': 'Tuan Tran', 'isDeleted': false},
        ],
        'lastMessage': {
          'id': 55,
          'conversationId': 5,
          'senderId': 8,
          'senderName': 'Tuan Tran',
          'content': '',
          'type': 1,
          'fileUrl': '/attachments/chat/img.png',
          'dateSent': '2026-11-30T07:05:00',
          'isDeletedUser': false,
        },
      });
      expect(conv.displayTitle(7), 'Tuan Tran');
      expect(conv.lastMessage?.isImage, isTrue);
      expect(conv.lastMessage?.previewText, 'Image attachment');

      final callLog = ChatMessage.fromJson({
        'id': 56,
        'conversationId': 5,
        'senderId': 7,
        'senderName': 'Sang Dev',
        'content': 'Video call ended',
        'type': ChatMessageType.callLog,
        'dateSent': '2026-11-30T07:06:00',
      });
      expect(callLog.isCallLog, isTrue);
      expect(callLog.previewText, 'Video call ended');

      final notifs = NotificationsResponse.fromJson({
        'unreadCount': 2,
        'items': [
          {
            'id': 9,
            'message': 'Tuan liked your post',
            'isRead': false,
            'type': 'Like',
            'postId': 11,
            'dateCreated': '2026-11-30T09:00:00',
          },
        ],
      });
      expect(notifs.unreadCount, 2);
      expect(notifs.items.single.postId, 11);

      final device = DeviceTokenItem.fromJson({
        'id': 3,
        'platform': 'android',
        'deviceName': 'Pixel 8',
        'tokenSuffix': 'abcd1234',
        'dateCreated': '2026-11-30T09:00:00',
      });
      expect(device.platform, 'android');
      expect(device.tokenSuffix, 'abcd1234');
    });
  });
}
