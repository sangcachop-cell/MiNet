import 'package:dio/dio.dart';

/// Typed API error parsed from MiNet's RFC 7807 application/problem+json responses.
class ApiException implements Exception {
  final int? statusCode;
  final String title;
  final String message;
  final Map<String, List<String>>? fieldErrors;

  const ApiException({
    this.statusCode,
    required this.title,
    required this.message,
    this.fieldErrors,
  });

  factory ApiException.fromDio(DioException error) {
    final response = error.response;
    final statusCode = response?.statusCode;
    final data = response?.data;

    if (data is Map<String, dynamic>) {
      final title = (data['title'] ?? 'Request failed').toString();
      final detail = data['detail']?.toString();
      final parsedErrors = _extractValidationErrors(data['errors']);

      String message;
      if (detail != null && detail.trim().isNotEmpty) {
        message = detail.trim();
      } else if (parsedErrors != null && parsedErrors.isNotEmpty) {
        message = parsedErrors.values.expand((e) => e).join(' ');
      } else {
        message = title;
      }

      return ApiException(
        statusCode: statusCode,
        title: title,
        message: message,
        fieldErrors: parsedErrors,
      );
    }

    if (error.type == DioExceptionType.connectionTimeout ||
        error.type == DioExceptionType.receiveTimeout ||
        error.type == DioExceptionType.sendTimeout) {
      return const ApiException(
        title: 'Timeout',
        message: 'Server request timed out. Check your connection and server URL.',
      );
    }

    if (error.type == DioExceptionType.connectionError) {
      return const ApiException(
        title: 'Connection error',
        message: 'Unable to reach MiNet server. Make sure the backend is running.',
      );
    }

    return ApiException(
      statusCode: statusCode,
      title: 'Request failed',
      message: error.message ?? 'An unexpected network error occurred.',
    );
  }

  static Map<String, List<String>>? _extractValidationErrors(dynamic raw) {
    if (raw is! Map) return null;
    final result = <String, List<String>>{};
    raw.forEach((key, value) {
      if (value is List) {
        result[key.toString()] = value.map((e) => e.toString()).toList();
      } else if (value != null) {
        result[key.toString()] = [value.toString()];
      }
    });
    return result.isEmpty ? null : result;
  }

  @override
  String toString() => message;
}
