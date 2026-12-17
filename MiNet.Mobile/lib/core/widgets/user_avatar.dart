import 'package:flutter/material.dart';
import '../config/app_config.dart';

/// Quiet circular user avatar resolving MiNet relative image paths against baseUrl.
class UserAvatar extends StatelessWidget {
  final String name;
  final String? imageUrl;
  final double radius;
  final bool isDeleted;

  const UserAvatar({
    super.key,
    required this.name,
    this.imageUrl,
    this.radius = 18,
    this.isDeleted = false,
  });

  /// Detects the server's transparent default silhouette avatar so clients can
  /// render a crisp theme-aware initial instead of overlapping dark line art.
  static bool isDefaultAvatar(String? rawPath) {
    if (rawPath == null) return true;
    final trimmed = rawPath.trim();
    if (trimmed.isEmpty) return true;
    final lower = trimmed.toLowerCase();
    final path = Uri.tryParse(lower)?.path ?? lower;
    final clean = path.replaceFirst(RegExp(r'^[~/]+'), '');
    return clean == 'images/avatar/user.png' ||
        clean.endsWith('/images/avatar/user.png');
  }

  String get _initial {
    final trimmed = name.trim();
    if (trimmed.isEmpty) return '?';
    return trimmed.substring(0, 1).toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    final resolved = isDeleted || isDefaultAvatar(imageUrl)
        ? null
        : AppConfig.resolveMediaUrl(imageUrl);
    final theme = Theme.of(context);
    final diameter = radius * 2;
    final initialWidget = Text(
      _initial,
      style: TextStyle(
        fontSize: radius * 0.78,
        fontWeight: FontWeight.w600,
      ),
    );

    return CircleAvatar(
      radius: radius,
      backgroundColor: theme.colorScheme.surfaceContainerHighest,
      foregroundColor: theme.colorScheme.onSurfaceVariant,
      child: resolved == null
          ? initialWidget
          : ClipOval(
              child: Image.network(
                resolved,
                width: diameter,
                height: diameter,
                fit: BoxFit.cover,
                frameBuilder: (_, child, frame, _) =>
                    frame != null ? child : Center(child: initialWidget),
                errorBuilder: (_, _, _) => Center(child: initialWidget),
              ),
            ),
    );
  }
}
