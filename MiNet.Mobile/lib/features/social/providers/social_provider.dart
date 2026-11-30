import 'dart:async';

import 'package:flutter/foundation.dart';

import '../../../core/network/api_exception.dart';
import '../../../core/realtime/signalr_service.dart';
import '../models/social_models.dart';
import '../services/social_repository.dart';

/// Manages friends, suggestions, friend requests, notifications, profile posts,
/// registered push devices, and real-time SignalR unread notification count.
class SocialProvider extends ChangeNotifier {
  final SocialRepository _repository;
  final SignalRService _signalR;

  StreamSubscription<int>? _unreadSub;
  bool _disposed = false;
  int _sessionGeneration = 0;

  List<FriendItem> _friends = <FriendItem>[];
  List<SuggestedFriend> _suggestions = <SuggestedFriend>[];
  FriendsRequestsOverview _requests = const FriendsRequestsOverview();
  bool _isLoadingFriends = false;
  bool _hasLoadedFriends = false;
  String? _friendsError;

  List<NotificationItem> _notifications = <NotificationItem>[];
  int _unreadCount = 0;
  bool _isLoadingNotifications = false;
  bool _isSilentSyncingNotifications = false;
  bool _hasLoadedNotifications = false;
  String? _notificationsError;

  List<UserPostSummary> _myPosts = <UserPostSummary>[];
  bool _isLoadingPosts = false;
  bool _hasLoadedPosts = false;
  String? _postsError;

  List<DeviceTokenItem> _devices = <DeviceTokenItem>[];
  bool _isLoadingDevices = false;
  bool _hasLoadedDevices = false;
  String? _devicesError;

  final Set<String> _busyKeys = <String>{};

  SocialProvider({
    required this._repository,
    required this._signalR,
  }) {
    _unreadSub = _signalR.onUnreadNotificationCount.listen(_onUnreadCountUpdate);
  }

  List<FriendItem> get friends => List<FriendItem>.unmodifiable(_friends);
  List<SuggestedFriend> get suggestions =>
      List<SuggestedFriend>.unmodifiable(_suggestions);
  FriendsRequestsOverview get requests => _requests;
  bool get isLoadingFriends => _isLoadingFriends;
  bool get hasLoadedFriends => _hasLoadedFriends;
  String? get friendsError => _friendsError;

  List<NotificationItem> get notifications =>
      List<NotificationItem>.unmodifiable(_notifications);
  int get unreadCount => _unreadCount;
  bool get isLoadingNotifications => _isLoadingNotifications;
  bool get hasLoadedNotifications => _hasLoadedNotifications;
  String? get notificationsError => _notificationsError;

  List<UserPostSummary> get myPosts => List<UserPostSummary>.unmodifiable(_myPosts);
  bool get isLoadingPosts => _isLoadingPosts;
  bool get hasLoadedPosts => _hasLoadedPosts;
  String? get postsError => _postsError;

  List<DeviceTokenItem> get devices => List<DeviceTokenItem>.unmodifiable(_devices);
  bool get isLoadingDevices => _isLoadingDevices;
  bool get hasLoadedDevices => _hasLoadedDevices;
  String? get devicesError => _devicesError;

  bool isBusy(String key) => _busyKeys.contains(key);

  void _onUnreadCountUpdate(int count) {
    if (_disposed) return;
    final normalized = count < 0 ? 0 : count;
    if (_unreadCount != normalized) {
      _unreadCount = normalized;
      _safeNotify();
    }
    if (!_isLoadingNotifications) {
      unawaited(loadNotifications(silent: true));
    }
  }

  Future<void> loadNotifications({bool silent = false}) async {
    if (silent && (_isLoadingNotifications || _isSilentSyncingNotifications)) {
      return;
    }

    final gen = _sessionGeneration;
    if (silent) {
      _isSilentSyncingNotifications = true;
    } else {
      _isLoadingNotifications = true;
      _notificationsError = null;
      _safeNotify();
    }

    try {
      final response = await _repository.getNotifications();
      if (gen != _sessionGeneration || _disposed) return;
      _notifications = List<NotificationItem>.from(response.items);
      _unreadCount = response.unreadCount;
      _notificationsError = null;
      _hasLoadedNotifications = true;
      if (silent) {
        _safeNotify();
      }
    } catch (e) {
      if (gen != _sessionGeneration || _disposed) return;
      if (!silent) {
        _notificationsError = _formatError(e);
      }
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        if (silent) {
          _isSilentSyncingNotifications = false;
        } else {
          _isLoadingNotifications = false;
          _safeNotify();
        }
      }
    }
  }

  Future<void> markNotificationRead(int id) async {
    final key = 'notif_$id';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      final result = await _repository.markNotificationRead(id);
      if (gen != _sessionGeneration || _disposed) return;
      _unreadCount = result.unreadCount;
      _notifications = _notifications
          .map((item) => item.id == id ? item.copyWith(isRead: true) : item)
          .toList();
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> loadFriendsOverview() async {
    final gen = _sessionGeneration;
    _isLoadingFriends = true;
    _friendsError = null;
    _safeNotify();

    try {
      final results = await Future.wait<dynamic>([
        _repository.getFriends(),
        _repository.getFriendRequests(),
        _repository.getSuggestions(),
      ]);
      if (gen != _sessionGeneration || _disposed) return;

      _friends = List<FriendItem>.from(results[0] as List<FriendItem>);
      _requests = results[1] as FriendsRequestsOverview;
      _suggestions =
          List<SuggestedFriend>.from(results[2] as List<SuggestedFriend>);
      _hasLoadedFriends = true;
    } catch (e) {
      if (gen != _sessionGeneration || _disposed) return;
      _friendsError = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isLoadingFriends = false;
        _safeNotify();
      }
    }
  }

  Future<void> sendFriendRequest(int receiverId) async {
    final key = 'add_$receiverId';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      final created = await _repository.sendFriendRequest(receiverId);
      if (gen != _sessionGeneration || _disposed) return;
      _suggestions =
          _suggestions.where((s) => s.user.id != receiverId).toList();
      if (created != null) {
        _requests = FriendsRequestsOverview(
          received: _requests.received,
          sent: <FriendRequestItem>[created, ..._requests.sent],
        );
      } else {
        final refreshed = await _repository.getFriendRequests();
        if (gen != _sessionGeneration || _disposed) return;
        _requests = refreshed;
      }
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> acceptRequest(int id) async {
    final key = 'req_$id';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      await _repository.updateFriendRequest(id, 'Accepted');
      if (gen != _sessionGeneration || _disposed) return;
      final results = await Future.wait<dynamic>([
        _repository.getFriends(),
        _repository.getFriendRequests(),
      ]);
      if (gen != _sessionGeneration || _disposed) return;
      _friends = List<FriendItem>.from(results[0] as List<FriendItem>);
      _requests = results[1] as FriendsRequestsOverview;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> rejectRequest(int id) async {
    final key = 'req_$id';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      await _repository.updateFriendRequest(id, 'Rejected');
      if (gen != _sessionGeneration || _disposed) return;
      _requests = FriendsRequestsOverview(
        received: _requests.received.where((r) => r.id != id).toList(),
        sent: _requests.sent,
      );
      final refreshedSuggestions = await _repository.getSuggestions();
      if (gen != _sessionGeneration || _disposed) return;
      _suggestions = refreshedSuggestions;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> cancelRequest(int id) async {
    final key = 'req_$id';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      await _repository.updateFriendRequest(id, 'Canceled');
      if (gen != _sessionGeneration || _disposed) return;
      _requests = FriendsRequestsOverview(
        received: _requests.received,
        sent: _requests.sent.where((r) => r.id != id).toList(),
      );
      final refreshedSuggestions = await _repository.getSuggestions();
      if (gen != _sessionGeneration || _disposed) return;
      _suggestions = refreshedSuggestions;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> removeFriend(int friendshipId) async {
    final key = 'friend_$friendshipId';
    if (_busyKeys.contains(key)) return;
    final gen = _sessionGeneration;
    _busyKeys.add(key);
    _safeNotify();

    try {
      await _repository.removeFriend(friendshipId);
      if (gen != _sessionGeneration || _disposed) return;
      _friends =
          _friends.where((f) => f.friendshipId != friendshipId).toList();
      final refreshedSuggestions = await _repository.getSuggestions();
      if (gen != _sessionGeneration || _disposed) return;
      _suggestions = refreshedSuggestions;
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _busyKeys.remove(key);
        _safeNotify();
      }
    }
  }

  Future<void> loadMyPosts(int userId) async {
    if (userId <= 0) return;
    final gen = _sessionGeneration;
    _isLoadingPosts = true;
    _postsError = null;
    _safeNotify();

    try {
      final fetched = await _repository.getUserPosts(userId);
      if (gen != _sessionGeneration || _disposed) return;
      _myPosts = List<UserPostSummary>.from(fetched);
      _hasLoadedPosts = true;
    } catch (e) {
      if (gen != _sessionGeneration || _disposed) return;
      _postsError = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isLoadingPosts = false;
        _safeNotify();
      }
    }
  }

  Future<void> loadDevices() async {
    final gen = _sessionGeneration;
    _isLoadingDevices = true;
    _devicesError = null;
    _safeNotify();

    try {
      final fetched = await _repository.getDevices();
      if (gen != _sessionGeneration || _disposed) return;
      _devices = List<DeviceTokenItem>.from(fetched);
      _hasLoadedDevices = true;
    } catch (e) {
      if (gen != _sessionGeneration || _disposed) return;
      _devicesError = _formatError(e);
    } finally {
      if (gen == _sessionGeneration && !_disposed) {
        _isLoadingDevices = false;
        _safeNotify();
      }
    }
  }

  Future<DeviceTokenItem> registerDeviceToken(
    String token,
    String platform, {
    String? deviceName,
  }) async {
    final gen = _sessionGeneration;
    final saved = await _repository.registerDeviceToken(
      token: token,
      platform: platform,
      deviceName: deviceName,
    );
    if (gen != _sessionGeneration || _disposed) return saved;

    final updated = _devices.where((d) => d.id != saved.id).toList();
    updated.insert(0, saved);
    _devices = updated;
    _safeNotify();
    return saved;
  }

  Future<void> unregisterDeviceToken(String token) async {
    final gen = _sessionGeneration;
    await _repository.unregisterDeviceToken(token);
    if (gen != _sessionGeneration || _disposed) return;
    await loadDevices();
  }

  void reset() {
    _sessionGeneration++;
    _friends = <FriendItem>[];
    _suggestions = <SuggestedFriend>[];
    _requests = const FriendsRequestsOverview();
    _isLoadingFriends = false;
    _hasLoadedFriends = false;
    _friendsError = null;

    _notifications = <NotificationItem>[];
    _unreadCount = 0;
    _isLoadingNotifications = false;
    _isSilentSyncingNotifications = false;
    _hasLoadedNotifications = false;
    _notificationsError = null;

    _myPosts = <UserPostSummary>[];
    _isLoadingPosts = false;
    _hasLoadedPosts = false;
    _postsError = null;

    _devices = <DeviceTokenItem>[];
    _isLoadingDevices = false;
    _hasLoadedDevices = false;
    _devicesError = null;

    _busyKeys.clear();
    _safeNotify();
  }

  static String _formatError(Object error) {
    if (error is ApiException) return error.message;
    return error.toString();
  }

  void _safeNotify() {
    if (!_disposed) {
      notifyListeners();
    }
  }

  @override
  void dispose() {
    _disposed = true;
    _unreadSub?.cancel();
    super.dispose();
  }
}
