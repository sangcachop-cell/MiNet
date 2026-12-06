import 'dart:io' show Platform;
import 'package:flutter/foundation.dart' show kIsWeb;

/// Runtime configuration for connecting MiNet.Mobile to the MiNet backend API.
class AppConfig {
  static const String _envBaseUrl = String.fromEnvironment('MINET_API_URL');

  /// Must match MobileAuthOptions.AllowedRedirectUris on the backend.
  static const String oauthRedirectUri = 'minet://auth/callback';

  static const int defaultFeedPageSize = 20;
  static const int defaultChatPageSize = 50;
  static const int maxUploadBytes = 10 * 1024 * 1024;

  static String _baseUrl = _computeDefaultBaseUrl();

  static String get baseUrl => _baseUrl;

  static String get chatHubUrl => '$_baseUrl/chatHub';
  static String get notificationHubUrl => '$_baseUrl/notificationHub';
  static String get callHubUrl => '$_baseUrl/callHub';

  static String _computeDefaultBaseUrl() {
    if (_envBaseUrl.trim().isNotEmpty) {
      return normalizeBaseUrl(_envBaseUrl);
    }
    if (!kIsWeb) {
      try {
        if (Platform.isAndroid) {
          // Android Emulator loopback alias to host machine localhost:5223
          return 'http://10.0.2.2:5223';
        }
      } catch (_) {
        // Fallback for environments where Platform is unavailable
      }
    }
    return 'http://localhost:5223';
  }

  static String normalizeBaseUrl(String raw) {
    final trimmed = raw.trim();
    return trimmed.endsWith('/') ? trimmed.substring(0, trimmed.length - 1) : trimmed;
  }

  static void setBaseUrl(String url) {
    final normalized = normalizeBaseUrl(url);
    if (normalized.isNotEmpty) {
      _baseUrl = normalized;
    }
  }

  /// Resolves relative media paths returned by the MiNet API (e.g. "/images/posts/abc.png")
  /// against the active server baseUrl. External http(s) URLs stay untouched.
  static String? resolveMediaUrl(String? rawPath, {String? overrideBaseUrl}) {
    if (rawPath == null) return null;
    final trimmed = rawPath.trim();
    if (trimmed.isEmpty) return null;

    final lower = trimmed.toLowerCase();
    if (lower.startsWith('http://') || lower.startsWith('https://')) {
      return trimmed;
    }

    final base = normalizeBaseUrl(overrideBaseUrl ?? _baseUrl);
    final cleanPath = trimmed.replaceFirst(RegExp(r'^[~/]+'), '');
    if (cleanPath.isEmpty) return null;
    return '$base/$cleanPath';
  }
}
