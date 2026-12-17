import 'package:flutter/material.dart';

/// 4px spacing scale tokens.
class AppSpacing {
  static const double xs = 4;
  static const double sm = 8;
  static const double md = 12;
  static const double lg = 16;
  static const double xl = 20;
  static const double xxl = 24;
}

/// Calm, technical graphite-neutral palette with one cobalt developer accent.
class AppPalette {
  // Light neutral ramp
  static const Color lightBg = Color(0xFFF6F8FA);
  static const Color lightSurface = Color(0xFFFFFFFF);
  static const Color lightSurfaceMuted = Color(0xFFF0F3F6);
  static const Color lightInkPrimary = Color(0xFF0F172A);
  static const Color lightInkSecondary = Color(0xFF475569);
  static const Color lightInkMuted = Color(0xFF64748B);
  static const Color lightBorder = Color(0x140F172A); // ~8% ink
  static const Color lightAccent = Color(0xFF2563EB);

  // Dark neutral ramp (GitHub/editor graphite)
  static const Color darkBg = Color(0xFF0D1117);
  static const Color darkSurface = Color(0xFF161B22);
  static const Color darkSurfaceRaised = Color(0xFF1F2630);
  static const Color darkInkPrimary = Color(0xFFE6EDF3);
  static const Color darkInkSecondary = Color(0xFF9DA7B3);
  static const Color darkInkMuted = Color(0xFF7D8590);
  static const Color darkBorder = Color(0x1AE6EDF3); // ~10% ink
  static const Color darkAccent = Color(0xFF58A6FF);

  // Code block surface (always dark technical editor frame)
  static const Color codeBg = Color(0xFF0D1117);
  static const Color codeHeaderBg = Color(0xFF161B22);
  static const Color codeInk = Color(0xFFE6EDF3);
  static const Color codeMuted = Color(0xFF8B949E);

  // Semantic colors (toned down to sit inside the palette)
  static const Color success = Color(0xFF16A34A);
  static const Color warning = Color(0xFFD97706);
  static const Color danger = Color(0xFFDC2626);
}

class AppTheme {
  static const TextStyle monoStyle = TextStyle(
    fontFamily: 'monospace',
    fontFeatures: [FontFeature.tabularFigures()],
  );

  static const TextStyle tabularStyle = TextStyle(
    fontFeatures: [FontFeature.tabularFigures()],
  );

  static Color languageDotColor(String? language) {
    final key = (language ?? '').trim().toLowerCase();
    return switch (key) {
      'csharp' || 'c#' || 'cs' => const Color(0xFF178600),
      'python' || 'py' => const Color(0xFF3572A5),
      'typescript' || 'ts' => const Color(0xFF3178C6),
      'javascript' || 'js' => const Color(0xFFD9A514),
      'rust' || 'rs' => const Color(0xFFDEA584),
      'go' || 'golang' => const Color(0xFF00ADD8),
      'dart' => const Color(0xFF00B4AB),
      'java' => const Color(0xFFB07219),
      'kotlin' || 'kt' => const Color(0xFFA97BFF),
      'swift' => const Color(0xFFF05138),
      'cpp' || 'c++' => const Color(0xFFF34B7D),
      'c' => const Color(0xFF555555),
      'ruby' || 'rb' => const Color(0xFF701516),
      'php' => const Color(0xFF4F5D95),
      'sql' => const Color(0xFFE38C00),
      'bash' || 'shell' || 'sh' => const Color(0xFF89E051),
      _ => const Color(0xFF64748B),
    };
  }

  static ThemeData light() {
    const scheme = ColorScheme(
      brightness: Brightness.light,
      primary: AppPalette.lightAccent,
      onPrimary: Colors.white,
      primaryContainer: Color(0xFFDBEAFE),
      onPrimaryContainer: Color(0xFF1E3A8A),
      secondary: AppPalette.lightInkPrimary,
      onSecondary: Colors.white,
      error: AppPalette.danger,
      onError: Colors.white,
      surface: AppPalette.lightSurface,
      onSurface: AppPalette.lightInkPrimary,
      outline: AppPalette.lightBorder,
      surfaceContainerHighest: AppPalette.lightSurfaceMuted,
      onSurfaceVariant: AppPalette.lightInkSecondary,
    );

    return _buildTheme(
      scheme: scheme,
      scaffoldBg: AppPalette.lightBg,
      surface: AppPalette.lightSurface,
      border: AppPalette.lightBorder,
      inkPrimary: AppPalette.lightInkPrimary,
      inkSecondary: AppPalette.lightInkSecondary,
      inkMuted: AppPalette.lightInkMuted,
    );
  }

  static ThemeData dark() {
    const scheme = ColorScheme(
      brightness: Brightness.dark,
      primary: AppPalette.darkAccent,
      onPrimary: AppPalette.darkBg,
      primaryContainer: Color(0xFF1E3A5F),
      onPrimaryContainer: Color(0xFFE6EDF3),
      secondary: AppPalette.darkInkPrimary,
      onSecondary: AppPalette.darkBg,
      error: Color(0xFFF87171),
      onError: AppPalette.darkBg,
      surface: AppPalette.darkSurface,
      onSurface: AppPalette.darkInkPrimary,
      outline: AppPalette.darkBorder,
      surfaceContainerHighest: AppPalette.darkSurfaceRaised,
      onSurfaceVariant: AppPalette.darkInkSecondary,
    );

    return _buildTheme(
      scheme: scheme,
      scaffoldBg: AppPalette.darkBg,
      surface: AppPalette.darkSurface,
      border: AppPalette.darkBorder,
      inkPrimary: AppPalette.darkInkPrimary,
      inkSecondary: AppPalette.darkInkSecondary,
      inkMuted: AppPalette.darkInkMuted,
    );
  }

  static ThemeData _buildTheme({
    required ColorScheme scheme,
    required Color scaffoldBg,
    required Color surface,
    required Color border,
    required Color inkPrimary,
    required Color inkSecondary,
    required Color inkMuted,
  }) {
    return ThemeData(
      useMaterial3: true,
      colorScheme: scheme,
      scaffoldBackgroundColor: scaffoldBg,
      appBarTheme: AppBarTheme(
        backgroundColor: surface,
        foregroundColor: inkPrimary,
        elevation: 0,
        scrolledUnderElevation: 0,
        centerTitle: false,
        titleTextStyle: TextStyle(
          color: inkPrimary,
          fontSize: 18,
          fontWeight: FontWeight.w600,
          letterSpacing: -0.2,
        ),
        shape: Border(bottom: BorderSide(color: border, width: 1)),
      ),
      cardTheme: CardThemeData(
        color: surface,
        elevation: 0,
        margin: EdgeInsets.zero,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(12),
          side: BorderSide(color: border, width: 1),
        ),
      ),
      dividerTheme: DividerThemeData(color: border, thickness: 1, space: 1),
      tooltipTheme: TooltipThemeData(
        decoration: BoxDecoration(
          color: scheme.brightness == Brightness.dark
              ? const Color(0xFF30363D)
              : AppPalette.lightInkPrimary,
          borderRadius: BorderRadius.circular(8),
          border: scheme.brightness == Brightness.dark
              ? Border.all(color: const Color(0xFF484F58))
              : null,
        ),
        textStyle: TextStyle(
          color: scheme.brightness == Brightness.dark
              ? AppPalette.darkInkPrimary
              : AppPalette.lightSurface,
          fontSize: 12,
          fontWeight: FontWeight.w500,
        ),
      ),
      inputDecorationTheme: InputDecorationTheme(
        filled: true,
        fillColor: scheme.surfaceContainerHighest,
        contentPadding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
        hintStyle: TextStyle(color: inkMuted, fontSize: 14),
        border: OutlineInputBorder(
          borderRadius: BorderRadius.circular(10),
          borderSide: BorderSide(color: border),
        ),
        enabledBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(10),
          borderSide: BorderSide(color: border),
        ),
        focusedBorder: OutlineInputBorder(
          borderRadius: BorderRadius.circular(10),
          borderSide: BorderSide(color: scheme.primary, width: 1.5),
        ),
      ),
      filledButtonTheme: FilledButtonThemeData(
        style: FilledButton.styleFrom(
          elevation: 0,
          minimumSize: const Size(0, 44),
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(10)),
          textStyle: const TextStyle(fontSize: 14, fontWeight: FontWeight.w500),
        ),
      ),
      outlinedButtonTheme: OutlinedButtonThemeData(
        style: OutlinedButton.styleFrom(
          minimumSize: const Size(0, 44),
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
          side: BorderSide(color: border),
          shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(10)),
          textStyle: const TextStyle(fontSize: 14, fontWeight: FontWeight.w500),
        ),
      ),
      navigationBarTheme: NavigationBarThemeData(
        backgroundColor: surface,
        elevation: 0,
        height: 64,
        indicatorColor: scheme.primary.withValues(alpha: 0.12),
        labelTextStyle: WidgetStateProperty.resolveWith((states) {
          final selected = states.contains(WidgetState.selected);
          return TextStyle(
            fontSize: 12,
            fontWeight: selected ? FontWeight.w600 : FontWeight.w400,
            color: selected ? scheme.primary : inkMuted,
          );
        }),
        iconTheme: WidgetStateProperty.resolveWith((states) {
          final selected = states.contains(WidgetState.selected);
          return IconThemeData(
            size: 20,
            color: selected ? scheme.primary : inkSecondary,
          );
        }),
      ),
      textTheme: TextTheme(
        titleLarge: TextStyle(fontSize: 20, fontWeight: FontWeight.w600, color: inkPrimary),
        titleMedium: TextStyle(fontSize: 16, fontWeight: FontWeight.w500, color: inkPrimary),
        titleSmall: TextStyle(fontSize: 14, fontWeight: FontWeight.w500, color: inkPrimary),
        bodyLarge: TextStyle(fontSize: 15, fontWeight: FontWeight.w400, color: inkPrimary, height: 1.45),
        bodyMedium: TextStyle(fontSize: 14, fontWeight: FontWeight.w400, color: inkPrimary, height: 1.45),
        bodySmall: TextStyle(fontSize: 12, fontWeight: FontWeight.w400, color: inkSecondary),
        labelMedium: TextStyle(fontSize: 12, fontWeight: FontWeight.w500, color: inkSecondary),
        labelSmall: TextStyle(fontSize: 11, fontWeight: FontWeight.w500, color: inkMuted),
      ),
    );
  }
}
