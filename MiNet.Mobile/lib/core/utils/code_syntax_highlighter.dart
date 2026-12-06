import 'package:flutter/material.dart';

/// Lightweight pure-Dart syntax highlighter producing colored TextSpans
/// for fenced code blocks without requiring external parser dependencies.
class CodeSyntaxHighlighter {
  static const Color _commentColor = Color(0xFF8B949E);
  static const Color _stringColor = Color(0xFFA5D6FF);
  static const Color _keywordColor = Color(0xFFFF7B72);
  static const Color _typeColor = Color(0xFFFFA657);
  static const Color _numberColor = Color(0xFF79C0FF);

  static const Set<String> _keywords = {
    'abstract', 'as', 'async', 'await', 'break', 'case', 'catch', 'class',
    'const', 'continue', 'def', 'default', 'do', 'elif', 'else', 'enum',
    'export', 'extends', 'false', 'final', 'finally', 'fn', 'for', 'from',
    'func', 'function', 'if', 'implements', 'import', 'in', 'interface', 'is',
    'let', 'match', 'mut', 'namespace', 'new', 'null', 'None', 'override',
    'package', 'private', 'protected', 'pub', 'public', 'record', 'return',
    'sealed', 'select', 'static', 'struct', 'super', 'switch', 'this',
    'throw', 'true', 'try', 'type', 'typeof', 'using', 'val', 'var', 'void',
    'where', 'while', 'with', 'yield',
  };

  static final RegExp _tokenRegex = RegExp(
    r'(\/\/.*$|\/\*[\s\S]*?\*\/|#.*$)|'
    r'("(?:\\.|[^"\\])*"|'
    r"'(?:\\.|[^'\\])*'|"
    r'`(?:\\.|[^`\\])*`)|'
    r'\b(\d+(?:\.\d+)?)\b|'
    r'\b([A-Za-z_][A-Za-z0-9_]*)\b',
    multiLine: true,
  );

  static TextSpan format(String code, TextStyle baseStyle) {
    final spans = <TextSpan>[];
    var index = 0;

    for (final match in _tokenRegex.allMatches(code)) {
      if (match.start > index) {
        spans.add(TextSpan(text: code.substring(index, match.start)));
      }
      final comment = match.group(1);
      final str = match.group(2);
      final numLit = match.group(3);
      final ident = match.group(4);

      if (comment != null) {
        spans.add(
          TextSpan(
            text: comment,
            style: const TextStyle(
              color: _commentColor,
              fontStyle: FontStyle.italic,
            ),
          ),
        );
      } else if (str != null) {
        spans.add(
          TextSpan(text: str, style: const TextStyle(color: _stringColor)),
        );
      } else if (numLit != null) {
        spans.add(
          TextSpan(text: numLit, style: const TextStyle(color: _numberColor)),
        );
      } else if (ident != null) {
        if (_keywords.contains(ident)) {
          spans.add(
            TextSpan(
              text: ident,
              style: const TextStyle(
                color: _keywordColor,
                fontWeight: FontWeight.w500,
              ),
            ),
          );
        } else if (ident.length > 1 &&
            ident.codeUnitAt(0) >= 65 &&
            ident.codeUnitAt(0) <= 90) {
          spans.add(
            TextSpan(text: ident, style: const TextStyle(color: _typeColor)),
          );
        } else {
          spans.add(TextSpan(text: ident));
        }
      }
      index = match.end;
    }

    if (index < code.length) {
      spans.add(TextSpan(text: code.substring(index)));
    }
    if (spans.isEmpty) {
      return TextSpan(text: code, style: baseStyle);
    }
    return TextSpan(style: baseStyle, children: spans);
  }
}
