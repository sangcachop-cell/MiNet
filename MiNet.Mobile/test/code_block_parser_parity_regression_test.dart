import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/utils/code_block_parser.dart';

List<Map<String, Object?>> _segments(String content) =>
    CodeBlockParser.parse(content)
        .map((s) => {'code': s.isCode, 'text': s.text, 'language': s.language})
        .toList();

Map<String, Object?> _text(String text) => {
  'code': false,
  'text': text,
  'language': null,
};

Map<String, Object?> _code(String text, [String? language]) => {
  'code': true,
  'text': text,
  'language': language,
};

void main() {
  group('CodeBlockParser backend parity', () {
    test('normalizes the backend aliases, preserving unknown safe tags', () {
      const aliases = {
        'cs': 'csharp',
        'c#': 'csharp',
        'csharp': 'csharp',
        'js': 'javascript',
        'javascript': 'javascript',
        'ts': 'typescript',
        'typescript': 'typescript',
        'py': 'python',
        'python': 'python',
        'sh': 'bash',
        'shell': 'bash',
        'bash': 'bash',
        'ps': 'powershell',
        'ps1': 'powershell',
        'c++': 'cpp',
        'cpp': 'cpp',
        'c': 'c',
        'html': 'xml',
        'xml': 'xml',
        'cshtml': 'xml',
        'razor': 'xml',
        'yml': 'yaml',
        'yaml': 'yaml',
        'rb': 'ruby',
        'ruby': 'ruby',
        'kt': 'kotlin',
        'kotlin': 'kotlin',
        'sql': 'sql',
        'json': 'json',
        'css': 'css',
        'go': 'go',
        'rust': 'rust',
        'java': 'java',
        'php': 'php',
        'swift': 'swift',
        'dart': 'dart',
        'rs': 'rs',
        'custom-tag_1': 'custom-tag_1',
      };
      expect({
        for (final tag in aliases.keys)
          tag: CodeBlockParser.normalizeLanguage(' ${tag.toUpperCase()} '),
      }, aliases);
    });

    test(
      'strips every leading dot before alias and safe-tag normalization',
      () {
        expect(
          [
            for (final tag in ['.CS', '..py', '...custom', '....'])
              CodeBlockParser.normalizeLanguage(tag),
          ],
          ['csharp', 'python', 'custom', null],
        );
      },
    );

    test(
      'rejects malformed or oversized tags like the backend SafeTagPattern',
      () {
        final invalid = [
          '',
          ' ',
          'cs lang',
          '. cs',
          '<script>',
          'x/y',
          'a' * 21,
          'é',
          'cs\njs',
        ];
        expect(
          invalid.map(CodeBlockParser.normalizeLanguage).toList(),
          List<String?>.filled(invalid.length, null),
        );
        expect(CodeBlockParser.normalizeLanguage(null), isNull);
        expect(CodeBlockParser.normalizeLanguage('a' * 20), 'a' * 20);
      },
    );

    test('renders an unclosed fence as code rather than plain text', () {
      expect(_segments('Before\n```cs\n  var x = 1;\n'), [
        _text('Before'),
        _code('  var x = 1;', 'csharp'),
      ]);
    });

    test('recognizes indented fence lines and retains code indentation', () {
      expect(_segments('  ```ps1\n    Get-Date\n  ```\nAfter'), [
        _code('    Get-Date', 'powershell'),
        _text('After'),
      ]);
    });

    test('inline triple backticks remain prose', () {
      const content = 'Use ```cs\nvar x = 1;\n``` inline';
      expect(_segments(content), [_text('Use ```cs\nvar x = 1;')]);
    });

    test('inline triple backticks inside code do not close a block', () {
      expect(_segments('```js\nconst ticks = "```";\nend();\n```'), [
        _code('const ticks = "```";\nend();', 'javascript'),
      ]);
    });

    test('preserves prose spaces and normalizes CRLF like the backend', () {
      expect(
        _segments(
          '\n  Before  \r\n\r\n```js\r\n  x();  \r\n\r\n```\r\n After \n',
        ),
        [_text('  Before  '), _code('  x();', 'javascript'), _text(' After ')],
      );
    });

    test('omits empty and whitespace-only text/code buffers', () {
      expect(_segments('  \n```cs\n \t\n```\n  '), isEmpty);
      expect(_segments(''), isEmpty);
      expect(_segments(' \n\t'), isEmpty);
    });

    test(
      'a malformed language still opens a code block with auto-detection',
      () {
        expect(_segments('```not a language\nvalue\n```'), [_code('value')]);
      },
    );

    test('a closing fence ignores any suffix on the same line', () {
      expect(_segments('```js\nvalue\n```ignored\nAfter'), [
        _code('value', 'javascript'),
        _text('After'),
      ]);
    });

    test('normalizes leading-dot tags when parsing a block', () {
      expect(_segments('```..cshtml\n<p>Hello</p>\n```'), [
        _code('<p>Hello</p>', 'xml'),
      ]);
    });

    test('normalizes plain text CRLF without trimming its spaces', () {
      expect(_segments('  One  \r\nTwo \n'), [_text('  One  \nTwo ')]);
    });

    test(
      'normalizes the optional fallback only for missing or invalid tags',
      () {
        for (final tag in ['', 'not a tag']) {
          final parsed = CodeBlockParser.parse(
            '```$tag\nvalue\n```',
            defaultLanguage: '..PS1',
          );
          expect(parsed.single.language, 'powershell');
        }
        expect(
          CodeBlockParser.parse(
            '```js\nvalue\n```',
            defaultLanguage: 'cs',
          ).single.language,
          'javascript',
        );
        expect(
          CodeBlockParser.parse(
            '```\nvalue\n```',
            defaultLanguage: '<script>',
          ).single.language,
          isNull,
        );
      },
    );

    test('accepts null content like the backend', () {
      expect(CodeBlockParser.parse(null), isEmpty);
    });

    test('keeps multiple blocks and intervening prose in order', () {
      expect(
        _segments(
          'First\n```yml\na: 1\n```\nMiddle\n```ps\nGet-Date\n```\nLast',
        ),
        [
          _text('First'),
          _code('a: 1', 'yaml'),
          _text('Middle'),
          _code('Get-Date', 'powershell'),
          _text('Last'),
        ],
      );
    });
  });
}
