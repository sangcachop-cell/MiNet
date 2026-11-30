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

  Future<PagedMessages> getMessages(
    int conversationId, {
    int skip = 0,
    int take = AppConfig.defaultChatPageSize,
  }) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/conversations/$conversationId/messages',
      queryParameters: <String, dynamic>{
        'skip': skip,
        'take': take,
      },
    );
    return PagedMessages.fromJson(data);
  }

  Future<ConversationSummary> startPrivateChat(int targetUserId) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/conversations/private',
      data: <String, dynamic>{
        'targetUserId': targetUserId,
      },
    );
    return ConversationSummary.fromJson(data);
  }

  Future<ConversationSummary> createGroup({
    required String title,
    required List<int> memberIds,
  }) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/conversations/group',
      data: <String, dynamic>{
        'title': title.trim(),
        'memberIds': memberIds,
      },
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

    final formData = FormData.fromMap(<String, dynamic>{
      'file': multipart,
    });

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

    final formData = FormData.fromMap(<String, dynamic>{
      'file': multipart,
    });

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

    final formData = FormData.fromMap(<String, dynamic>{
      'file': multipart,
    });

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
    final multipart = MultipartFile.fromBytes(
      bytes,
      filename: fileName,
    );

    final formData = FormData.fromMap(<String, dynamic>{
      'file': multipart,
    });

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
