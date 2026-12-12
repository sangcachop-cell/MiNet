import 'dart:convert';
import 'dart:math';
import 'package:crypto/crypto.dart';

class PkcePair {
  final String codeVerifier;
  final String codeChallenge;
  final String state;

  const PkcePair({
    required this.codeVerifier,
    required this.codeChallenge,
    required this.state,
  });
}

/// RFC 7636 PKCE S256 helper matching MiNet's MobileOAuthApiController requirements.
class PkceHelper {
  static PkcePair generate() {
    final random = Random.secure();
    final verifierBytes = List<int>.generate(48, (_) => random.nextInt(256));
    final stateBytes = List<int>.generate(24, (_) => random.nextInt(256));

    final verifier = _base64UrlNoPad(verifierBytes);
    final challenge = computeChallenge(verifier);
    final state = _base64UrlNoPad(stateBytes);

    return PkcePair(
      codeVerifier: verifier,
      codeChallenge: challenge,
      state: state,
    );
  }

  static String computeChallenge(String codeVerifier) {
    final digest = sha256.convert(ascii.encode(codeVerifier));
    return _base64UrlNoPad(digest.bytes);
  }

  static String _base64UrlNoPad(List<int> bytes) {
    return base64Url.encode(bytes).replaceAll('=', '');
  }
}
