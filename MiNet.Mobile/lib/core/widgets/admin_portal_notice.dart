import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../../features/auth/providers/auth_provider.dart';
import '../theme/app_theme.dart';

/// Safely checks whether the current authenticated session belongs to an Admin.
bool isAdminSession(BuildContext context, {bool listen = false}) {
  try {
    if (listen) {
      return context.select<AuthProvider, bool>(
        (auth) => auth.currentUser?.isAdmin ?? false,
      );
    }
    return context.read<AuthProvider>().currentUser?.isAdmin ?? false;
  } on ProviderNotFoundException {
    return false;
  }
}

/// Calm, non-error notice shown on User-only mobile surfaces when signed in as Admin.
class AdminPortalNotice extends StatelessWidget {
  final String title;
  final String message;
  final bool fullTab;

  const AdminPortalNotice.fullTab({
    super.key,
    required String sectionName,
  })  : title = '$sectionName is unavailable for admins',
        message =
            'Administrator accounts manage MiNet via the Web Admin portal. Chat, Profile, and Devices remain available on mobile.',
        fullTab = true;

  const AdminPortalNotice.card({
    super.key,
    this.title = 'Web Admin portal',
    this.message =
        'Administrator accounts manage MiNet via the Web Admin portal and do not publish user feed posts.',
  }) : fullTab = false;

  @override
  Widget build(BuildContext context) {
    final card = _AdminPortalCard(title: title, message: message);
    if (!fullTab) {
      return card;
    }

    return LayoutBuilder(
      builder: (context, constraints) => SingleChildScrollView(
        physics: const AlwaysScrollableScrollPhysics(),
        child: ConstrainedBox(
          constraints: BoxConstraints(minHeight: constraints.maxHeight),
          child: Center(
            child: Padding(
              padding: const EdgeInsets.all(AppSpacing.xxl),
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 420),
                child: card,
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _AdminPortalCard extends StatelessWidget {
  final String title;
  final String message;

  const _AdminPortalCard({
    required this.title,
    required this.message,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(AppSpacing.xl),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Container(
              width: 38,
              height: 38,
              decoration: BoxDecoration(
                color: theme.colorScheme.surfaceContainerHighest,
                borderRadius: BorderRadius.circular(10),
                border: Border.all(color: theme.colorScheme.outline),
              ),
              alignment: Alignment.center,
              child: Icon(
                Icons.admin_panel_settings_outlined,
                size: 20,
                color: theme.colorScheme.onSurfaceVariant,
              ),
            ),
            const SizedBox(height: AppSpacing.md),
            Text(
              title,
              style: theme.textTheme.titleMedium,
            ),
            const SizedBox(height: AppSpacing.xs),
            Text(
              message,
              style: theme.textTheme.bodySmall?.copyWith(
                fontSize: 13,
                height: 1.45,
              ),
            ),
          ],
        ),
      ),
    );
  }
}
