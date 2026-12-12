/// Formats timestamps emitted by the MiNet server.
///
/// Per MOBILE-HANDOFF.md §5 #1: MiNet uses server-local DateTime.Now everywhere.
/// Never convert incoming server timestamps with .toLocal()/.toUtc() shifts;
/// parse the local wall-clock components directly as returned by the API.
class DateFormatter {
  static DateTime? parseServerDate(dynamic raw) {
    if (raw == null) return null;
    if (raw is DateTime) return raw;
    final text = raw.toString().trim();
    if (text.isEmpty) return null;

    // Strip any trailing Z or timezone offset so wall-clock components stay exact.
    final stripped = text.replaceFirst(RegExp(r'(Z|[+-]\d{2}:\d{2})$'), '');
    return DateTime.tryParse(stripped);
  }

  static String formatRelative(DateTime? dt, {DateTime? now}) {
    if (dt == null) return '';
    final ref = now ?? DateTime.now();
    final diff = ref.difference(dt);

    if (diff.inSeconds < 60) return 'Just now';
    if (diff.inMinutes < 60) return '${diff.inMinutes}m ago';
    if (diff.inHours < 24) return '${diff.inHours}h ago';
    if (diff.inDays < 7) return '${diff.inDays}d ago';
    return formatExact(dt);
  }

  static String formatExact(DateTime? dt) {
    if (dt == null) return '';
    final d = dt.day.toString().padLeft(2, '0');
    final m = dt.month.toString().padLeft(2, '0');
    final y = dt.year.toString();
    final h = dt.hour.toString().padLeft(2, '0');
    final min = dt.minute.toString().padLeft(2, '0');
    return '$d/$m/$y $h:$min';
  }

  static String formatTimeOnly(DateTime? dt) {
    if (dt == null) return '';
    final h = dt.hour.toString().padLeft(2, '0');
    final min = dt.minute.toString().padLeft(2, '0');
    return '$h:$min';
  }
}
