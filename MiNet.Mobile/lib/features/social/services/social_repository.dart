import '../../../core/network/api_client.dart';
import '../models/social_models.dart';

/// REST client for friends, notifications, user posts, and push device tokens.
class SocialRepository {
  final ApiClient _apiClient;

  SocialRepository({required this._apiClient});

  Future<List<FriendItem>> getFriends() async {
    final data = await _apiClient.get<List<dynamic>>('/api/friends');
    return data
        .whereType<Map>()
        .map((e) => FriendItem.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<List<SuggestedFriend>> getSuggestions() async {
    final data = await _apiClient.get<List<dynamic>>('/api/friends/suggestions');
    return data
        .whereType<Map>()
        .map((e) => SuggestedFriend.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<FriendsRequestsOverview> getFriendRequests() async {
    final data = await _apiClient.get<Map<String, dynamic>>('/api/friends/requests');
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

  Future<NotificationsResponse> getNotifications() async {
    final data = await _apiClient.get<Map<String, dynamic>>('/api/notifications');
    return NotificationsResponse.fromJson(data);
  }

  Future<MarkNotificationReadResult> markNotificationRead(int id) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/notifications/$id/read',
    );
    return MarkNotificationReadResult.fromJson(data);
  }

  Future<List<UserPostSummary>> getUserPosts(int userId) async {
    final data = await _apiClient.get<List<dynamic>>('/api/users/$userId/posts');
    return data
        .whereType<Map>()
        .map((e) => UserPostSummary.fromJson(Map<String, dynamic>.from(e)))
        .toList();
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
  }) async {
    final payload = <String, dynamic>{
      'token': token.trim(),
      'platform': platform.trim().toLowerCase(),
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

  Future<void> unregisterDeviceToken(String token) async {
    await _apiClient.postVoid(
      '/api/devices/unregister',
      data: <String, dynamic>{'token': token.trim()},
    );
  }
}
