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

  String get _initial {
    final trimmed = name.trim();
    if (trimmed.isEmpty) return '?';
    return trimmed.substring(0, 1).toUpperCase();
  }

  @override
  Widget build(BuildContext context) {
    final resolved = isDeleted ? null : AppConfig.resolveMediaUrl(imageUrl);
    final theme = Theme.of(context);

    return CircleAvatar(
      radius: radius,
      backgroundColor: theme.colorScheme.surfaceContainerHighest,
      foregroundColor: theme.colorScheme.onSurfaceVariant,
      foregroundImage: resolved != null ? NetworkImage(resolved) : null,
      onForegroundImageError: resolved != null ? (_, _) {} : null,
      child: Text(
        _initial,
        style: TextStyle(
          fontSize: radius * 0.78,
          fontWeight: FontWeight.w500,
        ),
      ),
    );
  }
}
