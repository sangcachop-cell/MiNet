import 'package:dio/dio.dart';
import 'package:http_parser/http_parser.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../models/post_models.dart';

class FeedRepository {
  final ApiClient _apiClient;

  FeedRepository({required this._apiClient});

  Future<PagedPosts> getFeed({
    String? language,
    int skip = 0,
    int take = AppConfig.defaultFeedPageSize,
  }) async {
    final query = <String, dynamic>{
      'skip': skip,
      'take': take,
    };
    final normalizedLang = language?.trim();
    if (normalizedLang != null && normalizedLang.isNotEmpty) {
      query['language'] = normalizedLang;
    }

    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/feed',
      queryParameters: query,
    );
    return PagedPosts.fromJson(data);
  }

  Future<List<FeedLanguageFacet>> getFeedLanguages() async {
    final data = await _apiClient.get<List<dynamic>>('/api/feed/languages');
    return data
        .whereType<Map>()
        .map(
          (item) => FeedLanguageFacet.fromJson(
            item.map((key, value) => MapEntry(key.toString(), value)),
          ),
        )
        .toList();
  }

  Future<PostItem> getPost(int postId) async {
    final data = await _apiClient.get<Map<String, dynamic>>(
      '/api/posts/$postId',
    );
    return PostItem.fromJson(data);
  }

  Future<PostItem> createPostJson({
    required String content,
    String? imageUrl,
  }) async {
    final payload = <String, dynamic>{
      'content': content,
    };
    final trimmedUrl = imageUrl?.trim();
    if (trimmedUrl != null && trimmedUrl.isNotEmpty) {
      payload['imageUrl'] = trimmedUrl;
    }

    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts',
      data: payload,
      options: Options(contentType: Headers.jsonContentType),
    );
    return PostItem.fromJson(data);
  }

  Future<PostItem> createPostMultipart({
    String? content,
    required String filePath,
    required String fileName,
  }) async {
    final fields = <String, dynamic>{};
    final trimmedContent = content?.trim();
    if (trimmedContent != null && trimmedContent.isNotEmpty) {
      fields['content'] = trimmedContent;
    }

    fields['image'] = await MultipartFile.fromFile(
      filePath,
      filename: fileName,
      contentType: _imageMediaType(fileName),
    );

    final formData = FormData.fromMap(fields);
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts',
      data: formData,
    );
    return PostItem.fromJson(data);
  }

  Future<PostItem> createPostMultipartBytes({
    String? content,
    required List<int> bytes,
    required String fileName,
  }) async {
    final fields = <String, dynamic>{};
    final trimmedContent = content?.trim();
    if (trimmedContent != null && trimmedContent.isNotEmpty) {
      fields['content'] = trimmedContent;
    }

    fields['image'] = MultipartFile.fromBytes(
      bytes,
      filename: fileName,
      contentType: _imageMediaType(fileName),
    );

    final formData = FormData.fromMap(fields);
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts',
      data: formData,
    );
    return PostItem.fromJson(data);
  }

  Future<PostItem> updatePost(int postId, String content) async {
    final data = await _apiClient.put<Map<String, dynamic>>(
      '/api/posts/$postId',
      data: {'content': content},
    );
    return PostItem.fromJson(data);
  }

  Future<void> deletePost(int postId) {
    return _apiClient.delete('/api/posts/$postId');
  }

  Future<ToggleResult> toggleLike(int postId) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts/$postId/like',
    );
    return ToggleResult.fromJson(data);
  }

  Future<ToggleResult> toggleFavorite(int postId) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts/$postId/favorite',
    );
    return ToggleResult.fromJson(data);
  }

  Future<PostComment> addComment(int postId, String content) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts/$postId/comments',
      data: {'content': content},
    );
    return PostComment.fromJson(data);
  }

  Future<void> deleteComment(int commentId) {
    return _apiClient.delete('/api/comments/$commentId');
  }

  Future<void> reportPost(int postId) {
    return _apiClient.postVoid('/api/posts/$postId/report');
  }

  Future<PostItem> toggleVisibility(int postId) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/posts/$postId/visibility',
    );
    return PostItem.fromJson(data);
  }

  static MediaType _imageMediaType(String fileName) {
    final lower = fileName.toLowerCase();
    if (lower.endsWith('.png')) return MediaType('image', 'png');
    if (lower.endsWith('.gif')) return MediaType('image', 'gif');
    if (lower.endsWith('.webp')) return MediaType('image', 'webp');
    return MediaType('image', 'jpeg');
  }
}
