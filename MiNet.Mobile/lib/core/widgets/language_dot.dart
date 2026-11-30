import 'package:flutter/material.dart';
import '../theme/app_theme.dart';

/// MiNet's signature UI detail: a small colored language dot with a quiet monospace label.
class LanguageBadge extends StatelessWidget {
  final String language;
  final String? label;
  final int? count;

  const LanguageBadge({
    super.key,
    required this.language,
    this.label,
    this.count,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final display = label ?? language;
    final dotColor = AppTheme.languageDotColor(language);

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(
        color: theme.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Container(
            width: 7,
            height: 7,
            decoration: BoxDecoration(
              color: dotColor,
              shape: BoxShape.circle,
            ),
          ),
          const SizedBox(width: 6),
          Text(
            count != null ? '$display  $count' : display,
            style: AppTheme.monoStyle.copyWith(
              fontSize: 11,
              fontWeight: FontWeight.w500,
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
        ],
      ),
    );
  }
}
