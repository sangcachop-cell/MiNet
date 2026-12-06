import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/utils/code_syntax_highlighter.dart';

void main() {
  test('CodeSyntaxHighlighter preserves exact text while styling tokens', () {
    const sample =
        '// greeting\npublic class Demo {\n  var msg = "hi";\n  return 42;\n}';
    const baseStyle = TextStyle(color: Colors.white);
    final span = CodeSyntaxHighlighter.format(sample, baseStyle);

    expect(span.toPlainText(), sample);
    expect(span.children, isNotNull);
    expect(
      span.children!.whereType<TextSpan>().any((s) => s.style?.color != null),
      isTrue,
    );
  });
}
