import 'package:dio/dio.dart';
import 'package:http_parser/http_parser.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../../../core/network/api_exception.dart';
import '../models/story_models.dart';

class StoriesRepository {
  final ApiClient _apiClient;

  StoriesRepository({required ApiClient apiClient}) : _apiClient = apiClient;

  int get sessionEpoch => _apiClient.sessionEpoch;

  Future<List<StoryItem>> getStories() async {
    final data = await _apiClient.get<List<dynamic>>('/api/stories');
    return data.map((item) {
      if (item is! Map) throw const FormatException('Invalid story response.');
      return StoryItem.fromJson(Map<String, dynamic>.from(item));
    }).toList();
  }

  Future<StoryItem> createStory({
    required List<int> bytes,
    required String fileName,
  }) async {
    if (bytes.isEmpty || bytes.length > AppConfig.maxUploadBytes) {
      throw const ApiException(
        title: 'Invalid image',
        message: 'Select an image up to 10 MB.',
      );
    }
    final extension = fileName.toLowerCase().split('.').last;
    final type = switch (extension) {
      'jpg' || 'jpeg' => 'jpeg',
      'png' || 'gif' || 'webp' => extension,
      _ => null,
    };
    if (type == null) {
      throw const ApiException(
        title: 'Invalid image',
        message: 'Only JPG, PNG, GIF, or WEBP images are supported.',
      );
    }
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/stories',
      data: FormData.fromMap({
        'image': MultipartFile.fromBytes(
          bytes,
          filename: fileName,
          contentType: MediaType('image', type),
        ),
      }),
    );
    return StoryItem.fromJson(data);
  }

  Future<void> deleteStory(int id) => _apiClient.delete('/api/stories/$id');
}
