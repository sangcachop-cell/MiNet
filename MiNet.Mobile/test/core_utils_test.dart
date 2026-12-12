import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/config/app_config.dart';
import 'package:minet_mobile/core/network/api_exception.dart';
import 'package:minet_mobile/core/utils/code_block_parser.dart';
import 'package:minet_mobile/core/utils/date_formatter.dart';
import 'package:minet_mobile/core/utils/pkce_helper.dart';

void main() {
  group('AppConfig.resolveMediaUrl', () {
    test('prepends baseUrl to relative paths and strips leading ~/', () {
      expect(
        AppConfig.resolveMediaUrl(
          '/images/posts/demo.png',
          overrideBaseUrl: 'http://10.0.2.2:5223/',
        ),
        'http://10.0.2.2:5223/images/posts/demo.png',
      );
      expect(
        AppConfig.resolveMediaUrl(
          '~/images/avatar/user.png',
          overrideBaseUrl: 'http://localhost:5223',
        ),
        'http://localhost:5223/images/avatar/user.png',
      );
    });

    test('preserves external http/https URLs and returns null for empty input',
        () {
      expect(
        AppConfig.resolveMediaUrl('https://avatars.githubusercontent.com/u/1'),
        'https://avatars.githubusercontent.com/u/1',
      );
      expect(AppConfig.resolveMediaUrl(null), isNull);
      expect(AppConfig.resolveMediaUrl('   '), isNull);
    });
  });

  group('CodeBlockParser', () {
    test('splits mixed prose and fenced code blocks with language aliases', () {
      const content = 'Check this C# helper:\n'
          '```cs\n'
          'var now = DateTime.Now;\n'
          '```\n'
          'Works everywhere.';

      final segments = CodeBlockParser.parse(content);
      expect(segments, hasLength(3));
      expect(segments[0].isCode, isFalse);
      expect(segments[0].text, 'Check this C# helper:');

      expect(segments[1].isCode, isTrue);
      expect(segments[1].language, 'csharp');
      expect(segments[1].text, 'var now = DateTime.Now;');

      expect(segments[2].isCode, isFalse);
      expect(segments[2].text, 'Works everywhere.');
    });

    test('returns plain text segment when no code fences exist', () {
      final segments = CodeBlockParser.parse('Plain technical update');
      expect(segments, hasLength(1));
      expect(segments.first.isCode, isFalse);
      expect(segments.first.text, 'Plain technical update');
    });
  });

  group('DateFormatter', () {
    test('parses server-local timestamps without UTC timezone shift', () {
      final dt = DateFormatter.parseServerDate('2026-11-30T09:45:12.123');
      expect(dt, isNotNull);
      expect(dt!.year, 2026);
      expect(dt.month, 11);
      expect(dt.day, 30);
      expect(dt.hour, 9);
      expect(dt.minute, 45);
      expect(dt.isUtc, isFalse);

      final strippedZ = DateFormatter.parseServerDate('2026-11-30T09:45:00Z');
      expect(strippedZ?.hour, 9);
      expect(strippedZ?.minute, 45);
      expect(strippedZ?.isUtc, isFalse);
    });

    test('formats relative and exact times consistently', () {
      final ref = DateTime(2026, 11, 30, 12, 0);
      expect(
        DateFormatter.formatRelative(DateTime(2026, 11, 30, 11, 59, 30),
            now: ref),
        'Just now',
      );
      expect(
        DateFormatter.formatRelative(DateTime(2026, 11, 30, 11, 45), now: ref),
        '15m ago',
      );
      expect(
        DateFormatter.formatRelative(DateTime(2026, 11, 30, 9, 0), now: ref),
        '3h ago',
      );
      expect(
        DateFormatter.formatExact(DateTime(2026, 11, 5, 8, 7)),
        '05/11/2026 08:07',
      );
    });
  });

  group('PkceHelper', () {
    test('generates valid RFC 7636 S256 verifier, challenge, and state', () {
      final pair = PkceHelper.generate();
      expect(pair.codeVerifier.length, inInclusiveRange(43, 128));
      expect(pair.codeChallenge, PkceHelper.computeChallenge(pair.codeVerifier));
      expect(pair.codeChallenge.contains('='), isFalse);
      expect(pair.state.length, greaterThanOrEqualTo(24));
    });

    test('matches RFC 7636 Appendix B test vector for S256', () {
      const verifier = 'dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk';
      const expectedChallenge = 'E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM';
      expect(PkceHelper.computeChallenge(verifier), expectedChallenge);
    });
  });

  group('ApiException.fromDio', () {
    test('extracts detail and validation errors from RFC 7807 ProblemDetails',
        () {
      final requestOptions = RequestOptions(path: '/api/posts');
      final dioErr = DioException(
        requestOptions: requestOptions,
        response: Response<Map<String, dynamic>>(
          requestOptions: requestOptions,
          statusCode: 400,
          data: {
            'title': 'One or more validation errors occurred.',
            'detail': 'Post content cannot be empty.',
            'errors': {
              'Content': ['Post content cannot be empty.'],
            },
          },
        ),
        type: DioExceptionType.badResponse,
      );

      final parsed = ApiException.fromDio(dioErr);
      expect(parsed.statusCode, 400);
      expect(parsed.message, 'Post content cannot be empty.');
      expect(parsed.fieldErrors?['Content'], ['Post content cannot be empty.']);
    });

    test('handles connection errors cleanly', () {
      final dioErr = DioException(
        requestOptions: RequestOptions(path: '/api/auth/me'),
        type: DioExceptionType.connectionError,
      );

      final parsed = ApiException.fromDio(dioErr);
      expect(parsed.statusCode, isNull);
      expect(parsed.title, 'Connection error');
    });
  });
}
