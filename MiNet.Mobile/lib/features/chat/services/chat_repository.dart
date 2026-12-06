import 'package:dio/dio.dart';
import 'package:http_parser/http_parser.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../models/chat_models.dart';

/// REST client for MiNet conversations and file/image uploads.
class ChatRepository {
  final ApiClient _apiClient;

  ChatRepository({required this._apiClient});

  Future<List<ConversationSummary>> getConversations() async {
    final data = await _apiClient.get<List<dynamic>>('/api/conversations');
    return data
        .whereType<Map>()
        .map((e) => ConversationSummary.fromJson(Map<String, dynamic>.from(e)))
        .toList();
  }

  Future<PagedConversations> getConversationPage({
    int skip = 0,
    int take = 30,
    String? query,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/conversations/paged',
      queryParameters: {
        'skip': skip,
        'take': take,
        if (query?.trim().isNotEmpty == true) 'q': query!.trim(),
      },
    );
    return PagedConversations.fromJson(data);
  }

  Future<ConversationSummary> getConversation(int id) async =>
      ConversationSummary.fromJson(
        await _apiClient.get<Map<String, dynamic>>('/api/conversations/$id'),
      );

  Future<List<ConversationMember>> getFriends() async {
    final data = await _apiClient.get<List<dynamic>>('/api/friends');
    return data
        .whereType<Map>()
        .where((e) => e['user'] is Map)
        .map(
          (e) => ConversationMember.fromJson(
            Map<String, dynamic>.from(e['user'] as Map),
          ),
        )
        .where((e) => !e.isDeleted)
        .toList();
  }

  Future<Map<String, dynamic>> markRead(int id, int lastReadMessageId) =>
      _apiClient.post<Map<String, dynamic>>(
        '/api/conversations/$id/read',
        data: {'lastReadMessageId': lastReadMessageId},
      );

  Future<ConversationSummary> setMute(int id, bool isMuted) async =>
      ConversationSummary.fromJson(
        await _apiClient.post<Map<String, dynamic>>(
          '/api/conversations/$id/mute',
          data: {'isMuted': isMuted},
        ),
      );

  Future<ChatMessage> editMessage(int id, String content) async =>
      ChatMessage.fromJson(
        await _apiClient.put<Map<String, dynamic>>(
          '/api/messages/$id',
          data: {'content': content},
        ),
      );

  Future<void> deleteMessage(int id) => _apiClient.delete('/api/messages/$id');

  Future<ConversationSummary> renameGroup(int id, String title) async =>
      ConversationSummary.fromJson(
        await _apiClient.put<Map<String, dynamic>>(
          '/api/conversations/$id',
          data: {'title': title},
        ),
      );

  Future<ConversationSummary> addMembers(int id, List<int> ids) async =>
      ConversationSummary.fromJson(
        await _apiClient.post<Map<String, dynamic>>(
          '/api/conversations/$id/members',
          data: {'memberIds': ids},
        ),
      );

  Future<ConversationSummary> transferOwnership(int id, int userId) async =>
      ConversationSummary.fromJson(
        await _apiClient.put<Map<String, dynamic>>(
          '/api/conversations/$id/owner',
          data: {'userId': userId},
        ),
      );

  Future<void> removeMember(int id, int userId) =>
      _apiClient.delete('/api/conversations/$id/members/$userId');

  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = AppConfig.defaultChatPageSize,
    int? beforeId,
    int? afterId,
    int? throughId,
    String? query,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/conversations/$conversationId/messages',
      queryParameters: <String, dynamic>{
        'skip': skip,
        'take': take,
        'beforeId': ?beforeId,
        'afterId': ?afterId,
        'throughId': ?throughId,
        if (query?.trim().isNotEmpty == true) 'q': query!.trim(),
      },
    );
    return PagedMessages.fromJson(data);
  }

  Future<ConversationSummary> startPrivateChat(int targetUserId) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/conversations/private',
      data: <String, dynamic>{'targetUserId': targetUserId},
    );
    return ConversationSummary.fromJson(data);
  }

  Future<ConversationSummary> createGroup({
    required String title,
    required List<int> memberIds,
  }) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/conversations/group',
      data: <String, dynamic>{'title': title.trim(), 'memberIds': memberIds},
    );
    return ConversationSummary.fromJson(data);
  }

  Future<void> leaveConversation(int conversationId) async {
    await _apiClient.postVoid('/api/conversations/$conversationId/leave');
  }

  Future<UploadResult> uploadImage({
    required String filePath,
    required String fileName,
    String type = 'post',
  }) async {
    final multipart = await MultipartFile.fromFile(
      filePath,
      filename: fileName,
      contentType: _inferImageMediaType(fileName),
    );

    final formData = FormData.fromMap(<String, dynamic>{'file': multipart});

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/upload/image',
      queryParameters: <String, dynamic>{'type': type},
      data: formData,
    );
    return UploadResult.fromJson(data);
  }

  Future<UploadResult> uploadImageBytes({
    required List<int> bytes,
    required String fileName,
    String type = 'post',
  }) async {
    final multipart = MultipartFile.fromBytes(
      bytes,
      filename: fileName,
      contentType: _inferImageMediaType(fileName),
    );

    final formData = FormData.fromMap(<String, dynamic>{'file': multipart});

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/upload/image',
      queryParameters: <String, dynamic>{'type': type},
      data: formData,
    );
    return UploadResult.fromJson(data);
  }

  Future<UploadResult> uploadFile({
    required String filePath,
    required String fileName,
  }) async {
    final multipart = await MultipartFile.fromFile(
      filePath,
      filename: fileName,
    );

    final formData = FormData.fromMap(<String, dynamic>{'file': multipart});

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/upload/file',
      data: formData,
    );
    return UploadResult.fromJson(data);
  }

  Future<UploadResult> uploadFileBytes({
    required List<int> bytes,
    required String fileName,
  }) async {
    final multipart = MultipartFile.fromBytes(bytes, filename: fileName);

    final formData = FormData.fromMap(<String, dynamic>{'file': multipart});

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/upload/file',
      data: formData,
    );
    return UploadResult.fromJson(data);
  }

  static MediaType _inferImageMediaType(String fileName) {
    final lower = fileName.toLowerCase();
    if (lower.endsWith('.png')) return MediaType('image', 'png');
    if (lower.endsWith('.gif')) return MediaType('image', 'gif');
    if (lower.endsWith('.webp')) return MediaType('image', 'webp');
    return MediaType('image', 'jpeg');
  }
}
