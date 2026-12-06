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
  static const String _fence = '```';
  static final RegExp _safeTagPattern = RegExp(r'^[a-zA-Z0-9+#._-]{1,20}$');

  static const Map<String, String> _aliases = {
    'cs': 'csharp',
    'c#': 'csharp',
    'ts': 'typescript',
    'js': 'javascript',
    'py': 'python',
    'rb': 'ruby',
    'sh': 'bash',
    'shell': 'bash',
    'ps': 'powershell',
    'ps1': 'powershell',
    'c++': 'cpp',
    'kt': 'kotlin',
    'html': 'xml',
    'cshtml': 'xml',
    'razor': 'xml',
    'yml': 'yaml',
  };

  static String? normalizeLanguage(String? raw) {
    if (raw == null) return null;
    final tag = raw.trim().replaceFirst(RegExp(r'^\.+'), '');
    if (!_safeTagPattern.hasMatch(tag)) return null;
    final normalized = tag.toLowerCase();
    return _aliases[normalized] ?? normalized;
  }

  static List<ContentSegment> parse(
    String? content, {
    String? defaultLanguage,
  }) {
    if (content == null || content.trim().isEmpty) return const [];

    final segments = <ContentSegment>[];
    final textBuffer = <String>[];
    final codeBuffer = <String>[];
    String? language;
    var inCode = false;

    void addText() {
      final text = textBuffer.join('\n').replaceAll(RegExp(r'^\n+|\n+$'), '');
      textBuffer.clear();
      if (text.trim().isNotEmpty) {
        segments.add(ContentSegment(isCode: false, text: text));
      }
    }

    void addCode() {
      final code = codeBuffer.join('\n').trimRight();
      codeBuffer.clear();
      if (code.trim().isNotEmpty) {
        segments.add(
          ContentSegment(isCode: true, text: code, language: language),
        );
      }
    }

    for (final line in content.replaceAll('\r\n', '\n').split('\n')) {
      final trimmed = line.trimLeft();
      if (trimmed.startsWith(_fence)) {
        if (!inCode) {
          addText();
          inCode = true;
          language =
              normalizeLanguage(trimmed.substring(_fence.length)) ??
              normalizeLanguage(defaultLanguage);
          codeBuffer.clear();
        } else {
          addCode();
          inCode = false;
          language = null;
        }
        continue;
      }
      (inCode ? codeBuffer : textBuffer).add(line);
    }

    // Like the backend, retain the typed code even without a closing fence.
    if (inCode) {
      addCode();
    } else {
      addText();
    }
    return segments;
  }
}
