import '../../../core/config/app_config.dart';
import '../../../core/network/api_client.dart';
import '../../../core/utils/pkce_helper.dart';
import '../models/auth_models.dart';

class AuthRepository {
  final ApiClient _apiClient;

  AuthRepository({required this._apiClient});

  Future<AuthResponse> login({
    required String email,
    required String password,
  }) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/auth/login',
      data: {
        'email': email.trim(),
        'password': password,
      },
    );
    return AuthResponse.fromJson(data);
  }

  Future<AuthResponse> register({
    required String firstName,
    required String lastName,
    required String email,
    required String password,
  }) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/auth/register',
      data: {
        'firstName': firstName.trim(),
        'lastName': lastName.trim(),
        'email': email.trim(),
        'password': password,
      },
    );
    return AuthResponse.fromJson(data);
  }

  Future<void> logout({required String refreshToken}) async {
    await _apiClient.postVoid(
      '/api/auth/logout',
      data: {'refreshToken': refreshToken},
    );
  }

  Future<void> logoutAll() async {
    await _apiClient.postVoid('/api/auth/logout-all');
  }

  Future<String> forgotPassword({required String email}) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/auth/forgot-password',
      data: {'email': email.trim()},
    );
    return data['message']?.toString() ??
        'If the account is eligible, recovery instructions will be sent.';
  }

  Future<void> resetPassword({
    required String email,
    required String token,
    required String newPassword,
    required String confirmPassword,
  }) async {
    await _apiClient.postVoid(
      '/api/auth/reset-password',
      data: {
        'email': email.trim(),
        'token': token.trim(),
        'newPassword': newPassword,
        'confirmPassword': confirmPassword,
      },
    );
  }

  Future<String> requestEmailConfirmation({required String email}) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/auth/email/confirmation',
      data: {'email': email.trim()},
    );
    return data['message']?.toString() ??
        'If the account is eligible, confirmation instructions will be sent.';
  }

  Future<void> confirmEmail({
    required int userId,
    required String token,
  }) async {
    await _apiClient.postVoid(
      '/api/auth/confirm-email',
      data: {'userId': userId, 'token': token.trim()},
    );
  }

  Future<UserProfile> getMe() async {
    final data = await _apiClient.get<Map<String, dynamic>>('/api/me');
    return UserProfile.fromJson(data);
  }

  Uri buildGitHubOAuthStartUri(PkcePair pkce) {
    final baseUri = Uri.parse('${AppConfig.baseUrl}/api/auth/github/start');
    return baseUri.replace(
      queryParameters: {
        'redirectUri': AppConfig.oauthRedirectUri,
        'codeChallenge': pkce.codeChallenge,
        'codeChallengeMethod': 'S256',
        'state': pkce.state,
      },
    );
  }

  Future<AuthResponse> exchangeGitHubCode({
    required String code,
    required String codeVerifier,
    required String state,
  }) async {
    final data = await _apiClient.post<Map<String, dynamic>>(
      '/api/auth/github/exchange',
      data: {
        'code': code,
        'redirectUri': AppConfig.oauthRedirectUri,
        'codeVerifier': codeVerifier,
        'state': state,
      },
    );
    return AuthResponse.fromJson(data);
  }
}
