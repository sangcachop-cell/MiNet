import 'package:flutter/material.dart';
import 'package:provider/provider.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../core/config/app_config.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/theme/app_theme.dart';
import '../../../core/utils/date_formatter.dart';
import '../../../core/widgets/admin_portal_notice.dart';
import '../../../core/widgets/language_dot.dart';
import '../models/explore_models.dart';
import '../providers/explore_provider.dart';

/// Explore and Saved Repositories screen with calm technical developer chrome.
class ExploreScreen extends StatefulWidget {
  final bool isActive;
  final VoidCallback? onRepoShared;

  const ExploreScreen({
    super.key,
    this.isActive = true,
    this.onRepoShared,
  });

  @override
  State<ExploreScreen> createState() => _ExploreScreenState();
}

class _ExploreScreenState extends State<ExploreScreen> {
  @override
  void initState() {
    super.initState();
    if (widget.isActive) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        _ensureInitialLoad();
      });
    }
  }

  @override
  void didUpdateWidget(covariant ExploreScreen oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (!oldWidget.isActive && widget.isActive) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        _ensureInitialLoad();
      });
    }
  }

  void _ensureInitialLoad() {
    if (!mounted || isAdminSession(context)) return;
    final provider = context.read<ExploreProvider>();
    if (provider.explore == null && !provider.isLoadingExplore) {
      provider.loadExplore();
    }
    if (!provider.hasLoadedBookmarks && !provider.isLoadingBookmarks) {
      provider.loadBookmarks();
    }
  }

  void _showMessage(String text) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(text),
          behavior: SnackBarBehavior.floating,
          duration: const Duration(seconds: 2),
        ),
      );
  }

  Future<void> _openExternalUrl(String rawUrl) async {
    final uri = Uri.tryParse(rawUrl.trim());
    if (uri == null || (uri.scheme != 'https' && uri.scheme != 'http')) {
      _showMessage('Invalid repository link.');
      return;
    }

    try {
      final launched = await launchUrl(
        uri,
        mode: LaunchMode.externalApplication,
      );
      if (!launched && mounted) {
        _showMessage('Could not open repository link.');
      }
    } catch (_) {
      if (mounted) {
        _showMessage('Could not open repository link.');
      }
    }
  }

  Future<void> _handleToggleBookmark(ExploreRepo repo) async {
    final provider = context.read<ExploreProvider>();
    try {
      final saved = await provider.toggleBookmark(repo);
      if (!mounted) return;
      _showMessage(
        saved ? 'Saved ${repo.fullName}' : 'Removed ${repo.fullName}',
      );
    } on ApiException catch (e) {
      if (!mounted) return;
      _showMessage(e.message);
    } catch (_) {
      if (!mounted) return;
      _showMessage('Could not update bookmark.');
    }
  }

  Future<void> _handleRemoveBookmark(RepoBookmark bookmark) async {
    final provider = context.read<ExploreProvider>();
    try {
      await provider.removeBookmark(bookmark.repoFullName);
      if (!mounted) return;
      _showMessage('Removed ${bookmark.repoFullName}');
    } on ApiException catch (e) {
      if (!mounted) return;
      _showMessage(e.message);
    } catch (_) {
      if (!mounted) return;
      _showMessage('Could not remove bookmark.');
    }
  }

  Future<void> _openShareDialog(ExploreRepo repo) async {
    final provider = context.read<ExploreProvider>();
    final shared = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => _ShareRepoDialog(
        repo: repo,
        onSubmit: (comment) => provider.shareRepo(repo, comment: comment),
      ),
    );

    if (shared == true && mounted) {
      widget.onRepoShared?.call();
      _showMessage('Shared ${repo.fullName} to feed');
    }
  }

  @override
  Widget build(BuildContext context) {
    if (isAdminSession(context, listen: true)) {
      return Scaffold(
        appBar: AppBar(title: const Text('Explore')),
        body: const AdminPortalNotice.fullTab(sectionName: 'Explore'),
      );
    }

    final theme = Theme.of(context);

    return DefaultTabController(
      length: 2,
      child: Scaffold(
        appBar: AppBar(
          title: const Text('Explore'),
          bottom: TabBar(
            indicatorColor: theme.colorScheme.primary,
            indicatorWeight: 2,
            indicatorSize: TabBarIndicatorSize.label,
            dividerColor: Colors.transparent,
            labelColor: theme.colorScheme.onSurface,
            unselectedLabelColor: theme.colorScheme.onSurfaceVariant,
            labelStyle: const TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w600,
            ),
            unselectedLabelStyle: const TextStyle(
              fontSize: 13,
              fontWeight: FontWeight.w500,
            ),
            tabs: const [
              Tab(text: 'Discover'),
              Tab(text: 'Saved'),
            ],
          ),
        ),
        body: TabBarView(
          children: [
            _DiscoverTab(
              onToggleBookmark: _handleToggleBookmark,
              onShareRepo: _openShareDialog,
              onOpenUrl: _openExternalUrl,
            ),
            _SavedTab(
              onOpenUrl: _openExternalUrl,
              onRemoveBookmark: _handleRemoveBookmark,
            ),
          ],
        ),
      ),
    );
  }
}

class _DiscoverTab extends StatelessWidget {
  final Future<void> Function(ExploreRepo repo) onToggleBookmark;
  final Future<void> Function(ExploreRepo repo) onShareRepo;
  final Future<void> Function(String url) onOpenUrl;

  const _DiscoverTab({
    required this.onToggleBookmark,
    required this.onShareRepo,
    required this.onOpenUrl,
  });

  @override
  Widget build(BuildContext context) {
    final provider = context.watch<ExploreProvider>();
    final explore = provider.explore;
    final theme = Theme.of(context);

    return RefreshIndicator(
      onRefresh: provider.loadExplore,
      color: theme.colorScheme.primary,
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.lg),
        children: [
          _FilterPanel(provider: provider),
          if (provider.isLoadingExplore && explore != null) ...[
            const SizedBox(height: AppSpacing.sm),
            ClipRRect(
              borderRadius: BorderRadius.circular(2),
              child: const LinearProgressIndicator(minHeight: 2),
            ),
          ],
          if (provider.errorMessage != null) ...[
            const SizedBox(height: AppSpacing.md),
            _ErrorBanner(
              message: provider.errorMessage!,
              onRetry: provider.loadExplore,
            ),
          ],
          if (explore != null &&
              (explore.rateLimited ||
                  (explore.error != null && explore.error!.isNotEmpty))) ...[
            const SizedBox(height: AppSpacing.md),
            _ExploreWarningBanner(explore: explore),
          ],
          if (explore != null) ...[
            const SizedBox(height: AppSpacing.md),
            _MetaStrip(explore: explore),
          ],
          if (provider.isLoadingExplore && explore == null) ...[
            const SizedBox(height: 56),
            const _LoadingState(label: 'Loading repositories'),
          ] else if (explore != null) ...[
            if (explore.repoOfTheDay != null) ...[
              const SizedBox(height: AppSpacing.md),
              _RepoCard(
                repo: explore.repoOfTheDay!,
                isFeatured: true,
                featuredDate: DateTime.now(),
                isToggling: provider.isTogglingBookmark(
                  explore.repoOfTheDay!.fullName,
                ),
                onToggleBookmark: () =>
                    onToggleBookmark(explore.repoOfTheDay!),
                onShare: () => onShareRepo(explore.repoOfTheDay!),
                onOpen: () => onOpenUrl(explore.repoOfTheDay!.htmlUrl),
              ),
            ],
            if (explore.items.isEmpty &&
                explore.error == null &&
                !explore.rateLimited) ...[
              const SizedBox(height: AppSpacing.lg),
              _EmptyDiscoverCard(
                hasLanguageFilter: provider.selectedLanguage != null,
                onClearLanguage: () => provider.setLanguage(null),
              ),
            ] else ...[
              const SizedBox(height: AppSpacing.md),
              for (var i = 0; i < explore.items.length; i++) ...[
                _RepoCard(
                  repo: explore.items[i],
                  rank: i + 1,
                  isToggling: provider.isTogglingBookmark(
                    explore.items[i].fullName,
                  ),
                  onToggleBookmark: () => onToggleBookmark(explore.items[i]),
                  onShare: () => onShareRepo(explore.items[i]),
                  onOpen: () => onOpenUrl(explore.items[i].htmlUrl),
                ),
                if (i < explore.items.length - 1)
                  const SizedBox(height: AppSpacing.md),
              ],
            ],
          ],
          const SizedBox(height: AppSpacing.xxl),
        ],
      ),
    );
  }
}

class _FilterPanel extends StatelessWidget {
  final ExploreProvider provider;

  const _FilterPanel({required this.provider});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final border = theme.colorScheme.outline;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          _SortSegmentedToggle(
            selectedSort: provider.sort,
            onChanged: provider.setSort,
          ),
          const SizedBox(height: AppSpacing.md),
          Wrap(
            spacing: AppSpacing.sm,
            runSpacing: AppSpacing.sm,
            crossAxisAlignment: WrapCrossAlignment.center,
            alignment: WrapAlignment.spaceBetween,
            children: [
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  for (final days in ExploreProvider.rangeOptions)
                    _RangeChip(
                      label: '$days days',
                      selected:
                          !provider.hasCustomRange &&
                          provider.rangeDays == days,
                      onTap: () => provider.setRangeDays(days),
                    ),
                  _RangeChip(
                    label: provider.hasCustomRange
                        ? _formatCustomRange(
                            provider.customFrom!,
                            provider.customTo!,
                          )
                        : 'Custom',
                    icon: Icons.date_range_outlined,
                    selected: provider.hasCustomRange,
                    onTap: () => _pickCustomRange(context, provider),
                  ),
                ],
              ),
              _LanguageDropdown(
                selectedLanguage: provider.selectedLanguage,
                onChanged: provider.setLanguage,
              ),
            ],
          ),
        ],
      ),
    );
  }
  static String _formatCustomRange(DateTime from, DateTime to) {
    String fmt(DateTime d) =>
        '${d.month.toString().padLeft(2, '0')}/${d.day.toString().padLeft(2, '0')}';
    return '${fmt(from)}–${fmt(to)}';
  }

  Future<void> _pickCustomRange(
    BuildContext context,
    ExploreProvider provider,
  ) async {
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    final initialStart =
        provider.customFrom ??
        today.subtract(Duration(days: provider.rangeDays - 1));
    final initialEnd = provider.customTo ?? today;
    final picked = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2015, 1, 1),
      lastDate: today,
      initialDateRange: DateTimeRange(
        start: initialStart.isAfter(today) ? today : initialStart,
        end: initialEnd.isAfter(today) ? today : initialEnd,
      ),
      helpText: 'Select repository date range',
    );
    if (picked != null) {
      await provider.setCustomDateRange(picked.start, picked.end);
    }
  }
}

class _SortSegmentedToggle extends StatelessWidget {
  final String selectedSort;
  final ValueChanged<String> onChanged;

  const _SortSegmentedToggle({
    required this.selectedSort,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Container(
      padding: const EdgeInsets.all(3),
      decoration: BoxDecoration(
        color: theme.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Row(
        children: [
          Expanded(
            child: _SegmentButton(
              label: 'Most stars',
              icon: Icons.star_outline_rounded,
              selected: selectedSort == ExploreProvider.sortStars,
              onTap: () => onChanged(ExploreProvider.sortStars),
            ),
          ),
          const SizedBox(width: 4),
          Expanded(
            child: _SegmentButton(
              label: 'Rising fast',
              icon: Icons.trending_up_rounded,
              selected: selectedSort == ExploreProvider.sortRising,
              onTap: () => onChanged(ExploreProvider.sortRising),
            ),
          ),
        ],
      ),
    );
  }
}

class _SegmentButton extends StatelessWidget {
  final String label;
  final IconData icon;
  final bool selected;
  final VoidCallback onTap;

  const _SegmentButton({
    required this.label,
    required this.icon,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Material(
      color: selected ? theme.colorScheme.surface : Colors.transparent,
      borderRadius: BorderRadius.circular(7),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(7),
        child: Container(
          constraints: const BoxConstraints(minHeight: 34),
          padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 6),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(7),
            border: Border.all(
              color: selected ? theme.colorScheme.outline : Colors.transparent,
            ),
          ),
          child: Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              Icon(
                icon,
                size: 15,
                color: selected
                    ? theme.colorScheme.primary
                    : theme.colorScheme.onSurfaceVariant,
              ),
              const SizedBox(width: 6),
              Flexible(
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 13,
                    fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
                    color: selected
                        ? theme.colorScheme.onSurface
                        : theme.colorScheme.onSurfaceVariant,
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _RangeChip extends StatelessWidget {
  final String label;
  final IconData? icon;
  final bool selected;
  final VoidCallback onTap;

  const _RangeChip({
    required this.label,
    this.icon,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final accent = theme.colorScheme.primary;
    final foreground = selected ? accent : theme.colorScheme.onSurfaceVariant;

    return Material(
      color: selected
          ? accent.withValues(alpha: 0.12)
          : theme.colorScheme.surfaceContainerHighest,
      borderRadius: BorderRadius.circular(8),
      child: InkWell(
        onTap: onTap,
        borderRadius: BorderRadius.circular(8),
        child: Container(
          height: 34,
          padding: const EdgeInsets.symmetric(horizontal: 10),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(8),
            border: Border.all(
              color: selected
                  ? accent.withValues(alpha: 0.45)
                  : theme.colorScheme.outline,
            ),
          ),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (icon != null) ...[
                Icon(icon, size: 14, color: foreground),
                const SizedBox(width: 4),
              ],
              Text(
                label,
                style: AppTheme.tabularStyle.copyWith(
                  fontSize: 12,
                  fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
                  color: foreground,
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _LanguageDropdown extends StatelessWidget {
  final String? selectedLanguage;
  final ValueChanged<String?> onChanged;

  const _LanguageDropdown({
    required this.selectedLanguage,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final effectiveValue = (selectedLanguage != null &&
            ExploreProvider.supportedLanguages.contains(selectedLanguage))
        ? selectedLanguage
        : null;
    final hasSelection = effectiveValue != null;

    return Container(
      height: 34,
      padding: const EdgeInsets.symmetric(horizontal: 10),
      decoration: BoxDecoration(
        color: theme.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(8),
        border: Border.all(
          color: hasSelection
              ? theme.colorScheme.primary.withValues(alpha: 0.45)
              : theme.colorScheme.outline,
        ),
      ),
      child: DropdownButtonHideUnderline(
        child: DropdownButton<String?>(
          value: effectiveValue,
          isDense: true,
          borderRadius: BorderRadius.circular(10),
          dropdownColor: theme.colorScheme.surface,
          icon: Icon(
            Icons.keyboard_arrow_down_rounded,
            size: 18,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          style: TextStyle(
            fontSize: 12,
            fontWeight: FontWeight.w500,
            color: theme.colorScheme.onSurface,
          ),
          items: [
            DropdownMenuItem<String?>(
              value: null,
              child: Text(
                'All languages',
                style: TextStyle(
                  fontSize: 12,
                  fontWeight: FontWeight.w500,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
              ),
            ),
            ...ExploreProvider.supportedLanguages.map(
              (lang) => DropdownMenuItem<String?>(
                value: lang,
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: 7,
                      height: 7,
                      decoration: BoxDecoration(
                        color: AppTheme.languageDotColor(lang),
                        shape: BoxShape.circle,
                      ),
                    ),
                    const SizedBox(width: 6),
                    Text(
                      lang,
                      style: AppTheme.monoStyle.copyWith(
                        fontSize: 12,
                        fontWeight: FontWeight.w500,
                        color: theme.colorScheme.onSurface,
                      ),
                    ),
                  ],
                ),
              ),
            ),
          ],
          onChanged: onChanged,
        ),
      ),
    );
  }
}

class _MetaStrip extends StatelessWidget {
  final ExploreResponse explore;

  const _MetaStrip({required this.explore});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final muted = theme.colorScheme.onSurfaceVariant;

    final summaryText = explore.items.isNotEmpty
        ? 'Top ${explore.items.length} of ${_formatNumber(explore.totalCount)}'
        : 'No matching repositories';

    return Wrap(
      spacing: AppSpacing.sm,
      runSpacing: AppSpacing.xs,
      alignment: WrapAlignment.spaceBetween,
      crossAxisAlignment: WrapCrossAlignment.center,
      children: [
        Text(
          summaryText,
          style: AppTheme.monoStyle.copyWith(
            fontSize: 12,
            fontWeight: FontWeight.w500,
            color: muted,
          ),
        ),
        if (explore.fromCache || explore.remainingRequests != null)
          Wrap(
            spacing: 6,
            runSpacing: AppSpacing.xs,
            children: [
              if (explore.fromCache) const _QuietTag(label: 'Cached'),
              if (explore.remainingRequests != null)
                _QuietTag(label: 'Quota left ${explore.remainingRequests}'),
            ],
          ),
      ],
    );
  }
}

class _QuietTag extends StatelessWidget {
  final String label;

  const _QuietTag({required this.label});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(
        color: theme.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Text(
        label,
        style: AppTheme.monoStyle.copyWith(
          fontSize: 11,
          fontWeight: FontWeight.w500,
          color: theme.colorScheme.onSurfaceVariant,
        ),
      ),
    );
  }
}

class _ExploreWarningBanner extends StatelessWidget {
  final ExploreResponse explore;

  const _ExploreWarningBanner({required this.explore});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final accent =
        explore.rateLimited ? AppPalette.warning : theme.colorScheme.error;

    final resetLabel = explore.rateLimitResetAt != null
        ? ' Resets at ${DateFormatter.formatTimeOnly(explore.rateLimitResetAt)}.'
        : '';

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: accent.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: accent.withValues(alpha: 0.35)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(
            explore.rateLimited
                ? Icons.schedule_rounded
                : Icons.warning_amber_rounded,
            size: 18,
            color: accent,
          ),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  explore.error ?? 'GitHub search rate limit reached.',
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.onSurface,
                    fontWeight: FontWeight.w600,
                  ),
                ),
                if (explore.rateLimited) ...[
                  const SizedBox(height: 4),
                  Text(
                    'Search quota allows 10 requests per minute without a token.$resetLabel',
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _ErrorBanner extends StatelessWidget {
  final String message;
  final VoidCallback onRetry;

  const _ErrorBanner({
    required this.message,
    required this.onRetry,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final danger = theme.colorScheme.error;

    return Container(
      padding: const EdgeInsets.all(AppSpacing.md),
      decoration: BoxDecoration(
        color: danger.withValues(alpha: 0.08),
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: danger.withValues(alpha: 0.3)),
      ),
      child: Row(
        children: [
          Icon(Icons.error_outline_rounded, size: 18, color: danger),
          const SizedBox(width: AppSpacing.sm),
          Expanded(
            child: Text(
              message,
              style: theme.textTheme.bodySmall?.copyWith(
                color: theme.colorScheme.onSurface,
              ),
            ),
          ),
          const SizedBox(width: AppSpacing.sm),
          TextButton(
            onPressed: onRetry,
            style: TextButton.styleFrom(
              padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
              minimumSize: Size.zero,
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            ),
            child: const Text('Retry'),
          ),
        ],
      ),
    );
  }
}

class _RepoCard extends StatelessWidget {
  final ExploreRepo repo;
  final int? rank;
  final bool isFeatured;
  final DateTime? featuredDate;
  final bool isToggling;
  final VoidCallback onToggleBookmark;
  final VoidCallback onShare;
  final VoidCallback onOpen;

  const _RepoCard({
    required this.repo,
    this.rank,
    this.isFeatured = false,
    this.featuredDate,
    required this.isToggling,
    required this.onToggleBookmark,
    required this.onShare,
    required this.onOpen,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final border = theme.colorScheme.outline;
    final accent = theme.colorScheme.primary;

    final content = Padding(
      padding: EdgeInsets.fromLTRB(
        isFeatured ? AppSpacing.lg + 3 : AppSpacing.lg,
        AppSpacing.md,
        AppSpacing.lg,
        AppSpacing.md,
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (isFeatured) ...[
            Row(
              children: [
                Text(
                  'Repo of the day',
                  style: TextStyle(
                    fontSize: 11,
                    fontWeight: FontWeight.w600,
                    color: accent,
                  ),
                ),
                const Spacer(),
                if (featuredDate != null)
                  Text(
                    _formatDateShort(featuredDate!),
                    style: AppTheme.monoStyle.copyWith(
                      fontSize: 11,
                      color: theme.colorScheme.onSurfaceVariant,
                    ),
                  ),
              ],
            ),
            const SizedBox(height: AppSpacing.sm),
          ],
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              if (rank != null) ...[
                SizedBox(
                  width: 28,
                  child: Padding(
                    padding: const EdgeInsets.only(top: 6),
                    child: Text(
                      '#$rank',
                      style: AppTheme.monoStyle.copyWith(
                        fontSize: 12,
                        fontWeight: FontWeight.w600,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                    ),
                  ),
                ),
                const SizedBox(width: 4),
              ],
              _RepoAvatar(
                avatarUrl: repo.ownerAvatarUrl,
                repoFullName: repo.fullName,
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    _RepoNameTitle(fullName: repo.fullName),
                    if (repo.description != null &&
                        repo.description!.isNotEmpty) ...[
                      const SizedBox(height: 4),
                      Text(
                        repo.description!,
                        maxLines: 3,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.bodySmall?.copyWith(
                          fontSize: 13,
                          height: 1.4,
                          color: theme.colorScheme.onSurfaceVariant,
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          Wrap(
            spacing: AppSpacing.md,
            runSpacing: AppSpacing.sm,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              if (repo.language != null && repo.language!.isNotEmpty)
                LanguageBadge(language: repo.language!),
              _MetricChip(
                icon: Icons.star_outline_rounded,
                value: _formatNumber(repo.stars),
                emphasized: true,
              ),
              _MetricChip(
                icon: Icons.call_split_rounded,
                value: _formatNumber(repo.forks),
              ),
              _VelocityPill(starsPerDay: repo.starsPerDay),
            ],
          ),
          if (repo.networkShareCount > 0) ...[
            const SizedBox(height: AppSpacing.sm),
            Row(
              children: [
                Icon(
                  Icons.people_outline_rounded,
                  size: 14,
                  color: accent,
                ),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    '${repo.networkShareCount} in your network shared this',
                    style: theme.textTheme.bodySmall?.copyWith(
                      color: accent,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ),
              ],
            ),
          ],
          const SizedBox(height: AppSpacing.md),
          Divider(color: border, height: 1, thickness: 1),
          const SizedBox(height: AppSpacing.sm),
          SizedBox(
            width: double.infinity,
            child: Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.xs,
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                Wrap(
                  spacing: AppSpacing.sm,
                  runSpacing: AppSpacing.xs,
                  children: [
                    _CardActionButton(
                      icon: repo.isBookmarked
                          ? Icons.bookmark_rounded
                          : Icons.bookmark_outline_rounded,
                      label: repo.isBookmarked ? 'Saved' : 'Save',
                      highlighted: repo.isBookmarked,
                      loading: isToggling,
                      onTap: onToggleBookmark,
                    ),
                    _CardActionButton(
                      icon: Icons.share_outlined,
                      label: 'Share',
                      onTap: onShare,
                    ),
                  ],
                ),
                _CardActionButton(
                  icon: Icons.open_in_new_rounded,
                  label: 'Open',
                  onTap: onOpen,
                ),
              ],
            ),
          ),
        ],
      ),
    );

    return ClipRRect(
      borderRadius: BorderRadius.circular(12),
      child: Container(
        decoration: BoxDecoration(
          color: theme.colorScheme.surface,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(color: border),
        ),
        child: isFeatured
            ? Stack(
                children: [
                  Positioned(
                    left: 0,
                    top: 0,
                    bottom: 0,
                    width: 3,
                    child: ColoredBox(color: accent),
                  ),
                  content,
                ],
              )
            : content,
      ),
    );
  }
}

class _RepoAvatar extends StatelessWidget {
  final String? avatarUrl;
  final String repoFullName;

  const _RepoAvatar({
    required this.avatarUrl,
    required this.repoFullName,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final resolved = AppConfig.resolveMediaUrl(avatarUrl);
    final initial =
        repoFullName.isNotEmpty ? repoFullName[0].toUpperCase() : '?';

    Widget fallback() {
      return Container(
        width: 34,
        height: 34,
        alignment: Alignment.center,
        decoration: BoxDecoration(
          color: theme.colorScheme.surfaceContainerHighest,
          borderRadius: BorderRadius.circular(8),
          border: Border.all(color: theme.colorScheme.outline),
        ),
        child: Text(
          initial,
          style: AppTheme.monoStyle.copyWith(
            fontSize: 13,
            fontWeight: FontWeight.w600,
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
      );
    }

    if (resolved == null) {
      return fallback();
    }

    return ClipRRect(
      borderRadius: BorderRadius.circular(8),
      child: Container(
        width: 34,
        height: 34,
        color: theme.colorScheme.surfaceContainerHighest,
        child: Image.network(
          resolved,
          width: 34,
          height: 34,
          fit: BoxFit.cover,
          errorBuilder: (_, _, _) => fallback(),
        ),
      ),
    );
  }
}

class _RepoNameTitle extends StatelessWidget {
  final String fullName;

  const _RepoNameTitle({required this.fullName});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final slashIndex = fullName.indexOf('/');

    if (slashIndex <= 0 || slashIndex >= fullName.length - 1) {
      return Text(
        fullName,
        style: theme.textTheme.titleSmall?.copyWith(
          fontWeight: FontWeight.w600,
        ),
      );
    }

    final owner = fullName.substring(0, slashIndex + 1);
    final name = fullName.substring(slashIndex + 1);

    return Text.rich(
      TextSpan(
        children: [
          TextSpan(
            text: owner,
            style: theme.textTheme.titleSmall?.copyWith(
              fontWeight: FontWeight.w400,
              color: theme.colorScheme.onSurfaceVariant,
            ),
          ),
          TextSpan(
            text: name,
            style: theme.textTheme.titleSmall?.copyWith(
              fontWeight: FontWeight.w600,
              color: theme.colorScheme.onSurface,
            ),
          ),
        ],
      ),
      maxLines: 2,
      overflow: TextOverflow.ellipsis,
    );
  }
}

class _MetricChip extends StatelessWidget {
  final IconData icon;
  final String value;
  final bool emphasized;

  const _MetricChip({
    required this.icon,
    required this.value,
    this.emphasized = false,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final color = emphasized
        ? theme.colorScheme.onSurface
        : theme.colorScheme.onSurfaceVariant;

    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 14, color: theme.colorScheme.onSurfaceVariant),
        const SizedBox(width: 4),
        Text(
          value,
          style: AppTheme.monoStyle.copyWith(
            fontSize: 12,
            fontWeight: emphasized ? FontWeight.w600 : FontWeight.w500,
            color: color,
          ),
        ),
      ],
    );
  }
}

class _VelocityPill extends StatelessWidget {
  final double starsPerDay;

  const _VelocityPill({required this.starsPerDay});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 7, vertical: 2),
      decoration: BoxDecoration(
        color: theme.colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(6),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Text(
        '+${_formatVelocity(starsPerDay)}/day',
        style: AppTheme.monoStyle.copyWith(
          fontSize: 11,
          fontWeight: FontWeight.w500,
          color: theme.colorScheme.onSurfaceVariant,
        ),
      ),
    );
  }
}

class _CardActionButton extends StatelessWidget {
  final IconData icon;
  final String label;
  final bool highlighted;
  final bool destructive;
  final bool loading;
  final VoidCallback onTap;

  const _CardActionButton({
    required this.icon,
    required this.label,
    this.highlighted = false,
    this.destructive = false,
    this.loading = false,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final accent = theme.colorScheme.primary;
    final fg = destructive
        ? theme.colorScheme.error
        : highlighted
            ? accent
            : theme.colorScheme.onSurfaceVariant;
    final bg = highlighted
        ? accent.withValues(alpha: 0.1)
        : Colors.transparent;

    return Material(
      color: bg,
      borderRadius: BorderRadius.circular(8),
      child: InkWell(
        onTap: loading ? null : onTap,
        borderRadius: BorderRadius.circular(8),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
          child: Row(
            mainAxisSize: MainAxisSize.min,
            children: [
              if (loading)
                SizedBox(
                  width: 14,
                  height: 14,
                  child: CircularProgressIndicator(
                    strokeWidth: 1.8,
                    color: fg,
                  ),
                )
              else
                Icon(icon, size: 15, color: fg),
              const SizedBox(width: 5),
              Flexible(
                child: Text(
                  label,
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: TextStyle(
                    fontSize: 12,
                    fontWeight: highlighted ? FontWeight.w600 : FontWeight.w500,
                    color: fg,
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _EmptyDiscoverCard extends StatelessWidget {
  final bool hasLanguageFilter;
  final VoidCallback onClearLanguage;

  const _EmptyDiscoverCard({
    required this.hasLanguageFilter,
    required this.onClearLanguage,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Container(
      padding: const EdgeInsets.all(AppSpacing.xxl),
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: theme.colorScheme.outline),
      ),
      child: Column(
        children: [
          Icon(
            Icons.explore_outlined,
            size: 28,
            color: theme.colorScheme.onSurfaceVariant,
          ),
          const SizedBox(height: AppSpacing.md),
          Text(
            'No repositories match these filters',
            textAlign: TextAlign.center,
            style: theme.textTheme.titleSmall?.copyWith(
              fontWeight: FontWeight.w600,
            ),
          ),
          const SizedBox(height: AppSpacing.xs),
          Text(
            'Try a wider time range or clear the language filter.',
            textAlign: TextAlign.center,
            style: theme.textTheme.bodySmall,
          ),
          if (hasLanguageFilter) ...[
            const SizedBox(height: AppSpacing.md),
            OutlinedButton(
              onPressed: onClearLanguage,
              child: const Text('Clear language filter'),
            ),
          ],
        ],
      ),
    );
  }
}

class _SavedTab extends StatelessWidget {
  final Future<void> Function(String url) onOpenUrl;
  final Future<void> Function(RepoBookmark bookmark) onRemoveBookmark;

  const _SavedTab({
    required this.onOpenUrl,
    required this.onRemoveBookmark,
  });

  @override
  Widget build(BuildContext context) {
    final provider = context.watch<ExploreProvider>();
    final bookmarks = provider.bookmarks;
    final theme = Theme.of(context);

    return RefreshIndicator(
      onRefresh: provider.loadBookmarks,
      color: theme.colorScheme.primary,
      child: _buildBody(context, provider, bookmarks),
    );
  }

  Widget _buildBody(
    BuildContext context,
    ExploreProvider provider,
    List<RepoBookmark> bookmarks,
  ) {
    final theme = Theme.of(context);

    if (provider.isLoadingBookmarks && bookmarks.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        children: const [
          SizedBox(height: 120),
          _LoadingState(label: 'Loading saved repositories'),
        ],
      );
    }

    if (provider.bookmarksError != null && bookmarks.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.lg),
        children: [
          _ErrorBanner(
            message: provider.bookmarksError!,
            onRetry: provider.loadBookmarks,
          ),
        ],
      );
    }

    if (bookmarks.isEmpty) {
      return ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.all(AppSpacing.lg),
        children: [
          const SizedBox(height: 56),
          Container(
            padding: const EdgeInsets.all(AppSpacing.xxl),
            decoration: BoxDecoration(
              color: theme.colorScheme.surface,
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: theme.colorScheme.outline),
            ),
            child: Column(
              children: [
                Icon(
                  Icons.bookmark_outline_rounded,
                  size: 28,
                  color: theme.colorScheme.onSurfaceVariant,
                ),
                const SizedBox(height: AppSpacing.md),
                Text(
                  'No saved repositories yet',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.titleSmall?.copyWith(
                    fontWeight: FontWeight.w600,
                  ),
                ),
                const SizedBox(height: AppSpacing.xs),
                Text(
                  'Save repositories from Discover to build your reading list.',
                  textAlign: TextAlign.center,
                  style: theme.textTheme.bodySmall,
                ),
              ],
            ),
          ),
        ],
      );
    }

    final countLabel =
        '${bookmarks.length} saved ${bookmarks.length == 1 ? 'repository' : 'repositories'}';

    return ListView.separated(
      physics: const AlwaysScrollableScrollPhysics(),
      padding: const EdgeInsets.all(AppSpacing.lg),
      itemCount: bookmarks.length + 1,
      separatorBuilder: (_, _) => const SizedBox(height: AppSpacing.md),
      itemBuilder: (context, index) {
        if (index == 0) {
          return Text(
            countLabel,
            style: AppTheme.monoStyle.copyWith(
              fontSize: 12,
              fontWeight: FontWeight.w500,
              color: theme.colorScheme.onSurfaceVariant,
            ),
          );
        }
        final bookmark = bookmarks[index - 1];
        return _BookmarkCard(
          bookmark: bookmark,
          isRemoving: provider.isRemovingBookmark(bookmark.repoFullName),
          onOpen: () => onOpenUrl(bookmark.repoHtmlUrl),
          onRemove: () => onRemoveBookmark(bookmark),
        );
      },
    );
  }
}

class _BookmarkCard extends StatelessWidget {
  final RepoBookmark bookmark;
  final bool isRemoving;
  final VoidCallback onOpen;
  final VoidCallback onRemove;

  const _BookmarkCard({
    required this.bookmark,
    required this.isRemoving,
    required this.onOpen,
    required this.onRemove,
  });

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);
    final border = theme.colorScheme.outline;
    final savedAgo = DateFormatter.formatRelative(bookmark.dateCreated);

    return Container(
      padding: const EdgeInsets.symmetric(
        horizontal: AppSpacing.lg,
        vertical: AppSpacing.md,
      ),
      decoration: BoxDecoration(
        color: theme.colorScheme.surface,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: border),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              _RepoAvatar(
                avatarUrl: bookmark.ownerAvatarUrl,
                repoFullName: bookmark.repoFullName,
              ),
              const SizedBox(width: AppSpacing.md),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    _RepoNameTitle(fullName: bookmark.repoFullName),
                    if (bookmark.description != null &&
                        bookmark.description!.isNotEmpty) ...[
                      const SizedBox(height: 4),
                      Text(
                        bookmark.description!,
                        maxLines: 3,
                        overflow: TextOverflow.ellipsis,
                        style: theme.textTheme.bodySmall?.copyWith(
                          fontSize: 13,
                          height: 1.4,
                          color: theme.colorScheme.onSurfaceVariant,
                        ),
                      ),
                    ],
                  ],
                ),
              ),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          Wrap(
            spacing: AppSpacing.md,
            runSpacing: AppSpacing.sm,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              if (bookmark.language != null && bookmark.language!.isNotEmpty)
                LanguageBadge(language: bookmark.language!),
              _MetricChip(
                icon: Icons.star_outline_rounded,
                value: _formatNumber(bookmark.stars),
                emphasized: true,
              ),
              if (savedAgo.isNotEmpty)
                Text(
                  'Saved $savedAgo',
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.onSurfaceVariant,
                  ),
                ),
            ],
          ),
          const SizedBox(height: AppSpacing.md),
          Divider(color: border, height: 1, thickness: 1),
          const SizedBox(height: AppSpacing.sm),
          SizedBox(
            width: double.infinity,
            child: Wrap(
              spacing: AppSpacing.sm,
              runSpacing: AppSpacing.xs,
              alignment: WrapAlignment.spaceBetween,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                _CardActionButton(
                  icon: Icons.open_in_new_rounded,
                  label: 'Open',
                  onTap: onOpen,
                ),
                _CardActionButton(
                  icon: Icons.delete_outline_rounded,
                  label: 'Remove',
                  destructive: true,
                  loading: isRemoving,
                  onTap: onRemove,
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _ShareRepoDialog extends StatefulWidget {
  final ExploreRepo repo;
  final Future<void> Function(String? comment) onSubmit;

  const _ShareRepoDialog({
    required this.repo,
    required this.onSubmit,
  });

  @override
  State<_ShareRepoDialog> createState() => _ShareRepoDialogState();
}

class _ShareRepoDialogState extends State<_ShareRepoDialog> {
  late final TextEditingController _commentController;
  bool _submitting = false;
  String? _errorText;

  @override
  void initState() {
    super.initState();
    _commentController = TextEditingController();
  }

  @override
  void dispose() {
    _commentController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_submitting) return;
    setState(() {
      _submitting = true;
      _errorText = null;
    });

    try {
      await widget.onSubmit(_commentController.text);
      if (mounted) {
        Navigator.of(context).pop(true);
      }
    } on ApiException catch (e) {
      if (mounted) {
        setState(() {
          _submitting = false;
          _errorText = e.message;
        });
      }
    } catch (_) {
      if (mounted) {
        setState(() {
          _submitting = false;
          _errorText = 'Could not share repository right now.';
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return AlertDialog(
      backgroundColor: theme.colorScheme.surface,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(14),
        side: BorderSide(color: theme.colorScheme.outline),
      ),
      titlePadding: const EdgeInsets.fromLTRB(20, 20, 20, 4),
      contentPadding: const EdgeInsets.fromLTRB(20, 12, 20, 12),
      actionsPadding: const EdgeInsets.fromLTRB(16, 4, 16, 16),
      title: Text(
        'Share to feed',
        style: theme.textTheme.titleMedium?.copyWith(
          fontWeight: FontWeight.w600,
        ),
      ),
      content: SizedBox(
        width: 400,
        child: SingleChildScrollView(
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Container(
                padding:
                    const EdgeInsets.symmetric(horizontal: 10, vertical: 8),
                decoration: BoxDecoration(
                  color: theme.colorScheme.surfaceContainerHighest,
                  borderRadius: BorderRadius.circular(8),
                  border: Border.all(color: theme.colorScheme.outline),
                ),
                child: Row(
                  children: [
                    Expanded(
                      child: Text(
                        widget.repo.fullName,
                        maxLines: 1,
                        overflow: TextOverflow.ellipsis,
                        style: AppTheme.monoStyle.copyWith(
                          fontSize: 12,
                          fontWeight: FontWeight.w600,
                          color: theme.colorScheme.onSurface,
                        ),
                      ),
                    ),
                    const SizedBox(width: 8),
                    Text(
                      _formatNumber(widget.repo.stars),
                      style: AppTheme.monoStyle.copyWith(
                        fontSize: 11,
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                    ),
                  ],
                ),
              ),
              const SizedBox(height: AppSpacing.md),
              TextField(
                controller: _commentController,
                enabled: !_submitting,
                maxLines: 4,
                minLines: 3,
                maxLength: 2000,
                textCapitalization: TextCapitalization.sentences,
                decoration: const InputDecoration(
                  labelText: 'Comment (optional)',
                  hintText: 'Why is this repository worth a look?',
                  alignLabelWithHint: true,
                  counterText: '',
                ),
              ),
              if (_errorText != null) ...[
                const SizedBox(height: AppSpacing.sm),
                Text(
                  _errorText!,
                  style: theme.textTheme.bodySmall?.copyWith(
                    color: theme.colorScheme.error,
                  ),
                ),
              ],
            ],
          ),
        ),
      ),
      actions: [
        TextButton(
          onPressed: _submitting ? null : () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          onPressed: _submitting ? null : _submit,
          child: _submitting
              ? SizedBox(
                  width: 16,
                  height: 16,
                  child: CircularProgressIndicator(
                    strokeWidth: 2,
                    color: theme.colorScheme.onPrimary,
                  ),
                )
              : const Text('Share'),
        ),
      ],
    );
  }
}

class _LoadingState extends StatelessWidget {
  final String label;

  const _LoadingState({required this.label});

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    return Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        const SizedBox(
          width: 22,
          height: 22,
          child: CircularProgressIndicator(strokeWidth: 2.2),
        ),
        const SizedBox(height: AppSpacing.md),
        Text(
          label,
          style: theme.textTheme.bodySmall?.copyWith(
            color: theme.colorScheme.onSurfaceVariant,
          ),
        ),
      ],
    );
  }
}

String _formatNumber(int value) {
  final negative = value < 0;
  final digits = value.abs().toString();
  final buffer = StringBuffer();
  for (var i = 0; i < digits.length; i++) {
    final remaining = digits.length - i;
    if (i > 0 && remaining % 3 == 0) {
      buffer.write(',');
    }
    buffer.write(digits[i]);
  }
  return negative ? '-$buffer' : buffer.toString();
}

String _formatVelocity(double starsPerDay) {
  final safe = starsPerDay < 0 ? 0.0 : starsPerDay;
  if (safe >= 100) {
    return _formatNumber(safe.round());
  }
  return safe.toStringAsFixed(1);
}

String _formatDateShort(DateTime dt) {
  final d = dt.day.toString().padLeft(2, '0');
  final m = dt.month.toString().padLeft(2, '0');
  final y = dt.year.toString();
  return '$d/$m/$y';
}
