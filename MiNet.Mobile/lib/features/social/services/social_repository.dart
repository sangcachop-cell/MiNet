import 'package:dio/dio.dart';
import 'package:http_parser/http_parser.dart';

import '../../../core/network/api_client.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/storage/token_storage.dart';
import '../../auth/models/auth_models.dart';
import '../../feed/models/post_models.dart';
import '../models/social_models.dart';
import '../models/parity_models.dart';

/// REST client for friends, notifications, user posts, and push device tokens.
class SocialRepository {
  final ApiClient _apiClient;

  SocialRepository({required this._apiClient, required TokenStorage tokenStorage});

  Future<List<FriendItem>> getFriends() async {
    final data = await _apiClient.get<List<dynamic>>('/api/friends');
    return data
        .whereType<Map>()
        .map((e) => FriendItem.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<List<SuggestedFriend>> getSuggestions() async {
    final data = await _apiClient.get<List<dynamic>>(
      '/api/friends/suggestions',
    );
    return data
        .whereType<Map>()
        .map((e) => SuggestedFriend.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<FriendsRequestsOverview> getFriendRequests() async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/friends/requests',
    );
    return FriendsRequestsOverview.fromJson(data);
  }

  Future<FriendRequestItem?> sendFriendRequest(int receiverId) async {
    final data = await _apiClient.post<dynamic>(
      '/api/friends/requests',
      data: <String, dynamic>{'receiverId': receiverId},
    );
    if (data is Map) {
      return FriendRequestItem.fromJson(Map<String, dynamic>.from(data));
    }
    return null;
  }

  Future<FriendRequestItem> updateFriendRequest(int id, String status) async {
    final data = await _apiClient.put<Map<String, dynamic>>(
      '/api/friends/requests/$id',
      data: <String, dynamic>{'status': status},
    );
    return FriendRequestItem.fromJson(data);
  }

  Future<void> removeFriend(int friendshipId) async {
    await _apiClient.delete('/api/friends/$friendshipId');
  }

  Future<NotificationsResponse> getNotifications({
    int skip = 0,
    int take = 20,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/notifications',
      queryParameters: {'skip': skip, 'take': take},
    );
    return NotificationsResponse.fromJson(data);
  }

  Future<MarkNotificationReadResult> markNotificationRead(int id) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/notifications/$id/read',
    );
    return MarkNotificationReadResult.fromJson(data);
  }

  Future<PagedPosts> getUserPosts(
    int userId, {
    int skip = 0,
    int take = 20,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/users/$userId/posts',
      queryParameters: {'skip': skip, 'take': take},
    );
    return PagedPosts.fromJson(data);
  }

  Future<PagedPosts> getFavorites({int skip = 0, int take = 20}) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/favorites',
      queryParameters: {'skip': skip, 'take': take},
    );
    return PagedPosts.fromJson(data);
  }

  Future<PublicUserProfile> getUserProfile(int id) async =>
      PublicUserProfile.fromJson(
        await _apiClient.get<Map<String, dynamic>>('/api/users/$id'),
      );

  Future<SearchResponse> search({
    String query = '',
    String? hashtag,
    String type = 'all',
    int skip = 0,
    int take = 20,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/search',
      queryParameters: {
        'q': query,
        'hashtag': ?hashtag,
        'type': type,
        'skip': skip,
        'take': take,
      },
    );
    return SearchResponse.fromJson(data);
  }

  Future<int> markAllNotificationsRead() async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/notifications/read-all',
    );
    return (data['unreadCount'] as num?)?.toInt() ?? 0;
  }

  Future<void> deleteDevice(
    int id, {
    bool Function()? isSessionCurrent,
  }) async {
    if (isSessionCurrent != null && !isSessionCurrent()) return;
    await _apiClient.delete('/api/devices/$id');
  }

  Future<UserProfile> updateProfile({
    required String name,
    required String userName,
    String? bio,
  }) async => UserProfile.fromJson(
    await _apiClient.put<Map<String, dynamic>>(
      '/api/me',
      data: {
        'name': name.trim(),
        'userName': userName.trim(),
        'bio': bio?.trim(),
      },
    ),
  );

  Future<UserProfile> updateAvatar(List<int> bytes, String fileName) async {
    final dotIndex = fileName.lastIndexOf('.');
    final ext = dotIndex >= 0 ? fileName.substring(dotIndex + 1).toLowerCase() : '';
    final subtype = switch (ext) {
      'png' => 'png',
      'gif' => 'gif',
      'webp' => 'webp',
      _ => 'jpeg',
    };
    final data = await _apiClient.put<Map<String, dynamic>>(
      '/api/me/avatar',
      data: FormData.fromMap({
        'image': MultipartFile.fromBytes(
          bytes,
          filename: fileName,
          contentType: MediaType('image', subtype),
        ),
      }),
    );
    return UserProfile.fromJson(data);
  }

  Future<void> changePassword(
    String current,
    String password,
    String confirm,
  ) async {
    await _apiClient.put<dynamic>(
      '/api/me/password',
      data: {
        'currentPassword': current,
        'newPassword': password,
        'confirmPassword': confirm,
      },
    );
  }

  Future<UserProfile> syncGitHub(String login) async => UserProfile.fromJson(
    await _apiClient.post<Map<String, dynamic>>(
      '/api/me/github',
      data: {'gitHubLogin': login.trim()},
    ),
  );

  Future<UserProfile> clearGitHub() async {
    return UserProfile.fromJson(
      await _apiClient.deleteJson<Map<String, dynamic>>('/api/me/github'),
    );
  }

  Future<List<DeviceTokenItem>> getDevices() async {
    final data = await _apiClient.get<List<dynamic>>('/api/devices');
    return data
        .whereType<Map>()
        .map((e) => DeviceTokenItem.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<DeviceTokenItem> registerDeviceToken({
    required String token,
    required String platform,
    String? deviceName,
    required int registrationSequence,
  }) async {
    final payload = <String, dynamic>{
      'token': token.trim(),
      'platform': platform.trim().toLowerCase(),
      'registrationSequence': registrationSequence,
    };
    final trimmedName = deviceName?.trim();
    if (trimmedName != null && trimmedName.isNotEmpty) {
      payload['deviceName'] = trimmedName;
    }

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/devices/register',
      data: payload,
    );
    return DeviceTokenItem.fromJson(data);
  }

  Future<List<TrendingHashtag>> getTrendingHashtags({int take = 10}) async {
    try {
      final data = await _apiClient.get<List<dynamic>>(
        '/api/hashtags/trending',
        queryParameters: {'take': take},
      );
      return data
          .whereType<Map>()
          .map((e) => TrendingHashtag.fromJson(Map<String, dynamic>.from(e)))
          .where((tag) => tag.name.trim().isNotEmpty)
          .toList();
    } on ApiException catch (e) {
      if (e.statusCode == 404) return const [];
      rethrow;
    }
  }

  Future<LoginMethodsInfo> getLoginMethods() async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/me/login-methods',
    );
    return LoginMethodsInfo.fromJson(data);
  }

  Future<String> requestSetPassword() async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/me/password/set/request',
    );
    return data['message']?.toString() ??
        'Verification instructions to set a password have been sent.';
  }

  Future<void> setPassword({
    required String token,
    required String newPassword,
    required String confirmPassword,
  }) async {
    await _apiClient.postVoid(
      '/api/me/password/set',
      data: {
        'token': token.trim(),
        'newPassword': newPassword,
        'confirmPassword': confirmPassword,
      },
    );
  }

  Future<void> unlinkGitHubLogin({
    String? currentPassword,
    String? reauthenticationCode,
  }) async {
    await _apiClient.delete(
      '/api/me/login-methods/github',
      data: {
        if (currentPassword != null && currentPassword.isNotEmpty)
          'currentPassword': currentPassword,
        if (reauthenticationCode != null && reauthenticationCode.isNotEmpty)
          'reauthenticationCode': reauthenticationCode,
      },
    );
  }

  Future<void> deleteAccount({
    String? currentPassword,
    String? reauthenticationCode,
  }) async {
    await _apiClient.delete(
      '/api/me',
      data: {
        'reauthentication': {
          if (currentPassword != null && currentPassword.isNotEmpty)
            'currentPassword': currentPassword,
          if (reauthenticationCode != null && reauthenticationCode.isNotEmpty)
            'reauthenticationCode': reauthenticationCode,
        },
      },
    );
  }

  Future<void> unregisterDeviceToken(
    String token, {
    required int registrationSequence,
  }) async {
    await _apiClient.postVoid(
      '/api/devices/unregister',
      data: <String, dynamic>{
        'token': token.trim(),
        'registrationSequence': registrationSequence,
      },
    );
  }
}
