import '../../../core/utils/date_formatter.dart';

int _parseInt(dynamic raw, {int fallback = 0}) {
  if (raw is int) return raw;
  if (raw is num) return raw.toInt();
  if (raw is String) return int.tryParse(raw.trim()) ?? fallback;
  return fallback;
}

int? _parseNullableInt(dynamic raw) {
  if (raw == null) return null;
  if (raw is int) return raw;
  if (raw is num) return raw.toInt();
  if (raw is String) return int.tryParse(raw.trim());
  return null;
}

String? _parseNullableString(dynamic raw) {
  if (raw == null) return null;
  final text = raw.toString().trim();
  return text.isEmpty ? null : text;
}

List<String> _parseStringList(dynamic raw) {
  if (raw is! List) return const [];
  return raw
      .map((item) => item?.toString().trim() ?? '')
      .where((item) => item.isNotEmpty)
      .toList(growable: false);
}

class ApiUserSummary {
  final int id;
  final String name;
  final String? email;
  final String? userName;
  final String? profilePictureUrl;
  final String? bio;
  final List<String> roles;

  const ApiUserSummary({
    required this.id,
    required this.name,
    this.email,
    this.userName,
    this.profilePictureUrl,
    this.bio,
    this.roles = const [],
  });

  bool get isAdmin => roles.any((role) => role.toLowerCase() == 'admin');

  factory ApiUserSummary.fromJson(Map<String, dynamic> json) {
    return ApiUserSummary(
      id: _parseInt(json['id']),
      name: (json['name'] ?? '').toString(),
      email: _parseNullableString(json['email']),
      userName: _parseNullableString(json['userName']),
      profilePictureUrl: _parseNullableString(json['profilePictureUrl']),
      bio: _parseNullableString(json['bio']),
      roles: _parseStringList(json['roles']),
    );
  }
}

class AuthResponse {
  final String accessToken;
  final String refreshToken;
  final int expiresIn;
  final DateTime expiresAt;
  final ApiUserSummary user;

  const AuthResponse({
    required this.accessToken,
    required this.refreshToken,
    required this.expiresIn,
    required this.expiresAt,
    required this.user,
  });

  factory AuthResponse.fromJson(Map<String, dynamic> json) {
    final expiresIn = _parseInt(json['expiresIn']);
    final expiresAt = DateFormatter.parseServerDate(json['expiresAt']) ??
        DateTime.now().add(Duration(seconds: expiresIn));
    final rawUser = json['user'];
    final userMap = rawUser is Map
        ? Map<String, dynamic>.from(rawUser)
        : const <String, dynamic>{};

    return AuthResponse(
      accessToken: (json['accessToken'] ?? '').toString(),
      refreshToken: (json['refreshToken'] ?? '').toString(),
      expiresIn: expiresIn,
      expiresAt: expiresAt,
      user: ApiUserSummary.fromJson(userMap),
    );
  }
}

class UserLanguageItem {
  final String language;
  final int repoCount;

  const UserLanguageItem({
    required this.language,
    required this.repoCount,
  });

  factory UserLanguageItem.fromJson(Map<String, dynamic> json) {
    return UserLanguageItem(
      language: (json['language'] ?? '').toString(),
      repoCount: _parseInt(json['repoCount']),
    );
  }
}

class UserProfile {
  final int id;
  final String name;
  final String? email;
  final String? userName;
  final String? profilePictureUrl;
  final String? bio;
  final String? gitHubLogin;
  final int? gitHubId;
  final DateTime? gitHubSyncedAt;
  final List<String> roles;
  final List<UserLanguageItem> languages;

  const UserProfile({
    required this.id,
    required this.name,
    this.email,
    this.userName,
    this.profilePictureUrl,
    this.bio,
    this.gitHubLogin,
    this.gitHubId,
    this.gitHubSyncedAt,
    this.roles = const [],
    this.languages = const [],
  });

  bool get isAdmin => roles.any((role) => role.toLowerCase() == 'admin');
  bool get isGitHubLinked =>
      gitHubLogin != null && gitHubLogin!.trim().isNotEmpty;

  factory UserProfile.fromJson(Map<String, dynamic> json) {
    final rawLanguages = json['languages'];
    final languages = rawLanguages is List
        ? rawLanguages
            .whereType<Map>()
            .map((item) =>
                UserLanguageItem.fromJson(Map<String, dynamic>.from(item)))
            .toList(growable: false)
        : const <UserLanguageItem>[];

    return UserProfile(
      id: _parseInt(json['id']),
      name: (json['name'] ?? '').toString(),
      email: _parseNullableString(json['email']),
      userName: _parseNullableString(json['userName']),
      profilePictureUrl: _parseNullableString(json['profilePictureUrl']),
      bio: _parseNullableString(json['bio']),
      gitHubLogin:
          _parseNullableString(json['gitHubLogin'] ?? json['githubLogin']),
      gitHubId: _parseNullableInt(json['gitHubId'] ?? json['githubId']),
      gitHubSyncedAt: DateFormatter.parseServerDate(
        json['gitHubSyncedAt'] ?? json['githubSyncedAt'],
      ),
      roles: _parseStringList(json['roles']),
      languages: languages,
    );
  }

  factory UserProfile.fromSummary(ApiUserSummary summary) {
    return UserProfile(
      id: summary.id,
      name: summary.name,
      email: summary.email,
      userName: summary.userName,
      profilePictureUrl: summary.profilePictureUrl,
      bio: summary.bio,
      roles: summary.roles,
    );
  }
}
