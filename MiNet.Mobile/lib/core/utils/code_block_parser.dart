/// Parsed segment of post content: either plain text or a fenced ```lang code block.
class ContentSegment {
  final bool isCode;
  final String text;
  final String? language;

  const ContentSegment({
    required this.isCode,
    required this.text,
    this.language,
  });
}

/// Splits post text containing Markdown triple-backtick fences into ordered segments,
/// mirroring MiNet.Data.Helpers.CodeBlockParser.
class CodeBlockParser {
  static final RegExp _fencePattern = RegExp(
    r'```([A-Za-z0-9_+#.\-]*)[ \t]*\r?\n([\s\S]*?)```',
    multiLine: true,
  );

  static const Map<String, String> _aliases = {
    'cs': 'csharp',
    'c#': 'csharp',
    'ts': 'typescript',
    'js': 'javascript',
    'py': 'python',
    'rb': 'ruby',
    'rs': 'rust',
    'sh': 'bash',
    'shell': 'bash',
    'c++': 'cpp',
    'kt': 'kotlin',
    'html': 'xml',
  };

  static String? normalizeLanguage(String? raw) {
    if (raw == null) return null;
    final trimmed = raw.trim().toLowerCase();
    if (trimmed.isEmpty) return null;
    return _aliases[trimmed] ?? trimmed;
  }

  static List<ContentSegment> parse(String content) {
    if (content.isEmpty) return const [];

    final segments = <ContentSegment>[];
    var cursor = 0;

    for (final match in _fencePattern.allMatches(content)) {
      if (match.start > cursor) {
        final textPart = content.substring(cursor, match.start).trim();
        if (textPart.isNotEmpty) {
          segments.add(ContentSegment(isCode: false, text: textPart));
        }
      }

      final lang = normalizeLanguage(match.group(1));
      final code = (match.group(2) ?? '').replaceAll(RegExp(r'\r?\n$'), '');
      segments.add(ContentSegment(isCode: true, text: code, language: lang));
      cursor = match.end;
    }

    if (cursor < content.length) {
      final tail = content.substring(cursor).trim();
      if (tail.isNotEmpty) {
        segments.add(ContentSegment(isCode: false, text: tail));
      }
    }

    return segments;
  }
}
