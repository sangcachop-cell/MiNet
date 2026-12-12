import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import '../storage/token_storage.dart';

/// Persists and exposes the user's selected theme mode (System, Light, or Dark).
class ThemeModeController extends ChangeNotifier {
  final TokenStorage _storage;
  ThemeMode _themeMode = ThemeMode.system;

  ThemeModeController({required TokenStorage storage}) : _storage = storage;

  ThemeMode get themeMode => _themeMode;

  String get label => switch (_themeMode) {
        ThemeMode.light => 'Light',
        ThemeMode.dark => 'Dark',
        ThemeMode.system => 'System',
      };

  IconData get icon => switch (_themeMode) {
        ThemeMode.light => Icons.light_mode_outlined,
        ThemeMode.dark => Icons.dark_mode_outlined,
        ThemeMode.system => Icons.brightness_auto_outlined,
      };

  Future<void> initialize() async {
    try {
      final raw = await _storage.readThemeMode();
      final parsed = parse(raw);
      if (parsed != _themeMode) {
        _themeMode = parsed;
        notifyListeners();
      }
    } catch (_) {
      // Fall back to system theme when secure storage is unavailable.
    }
  }

  Future<void> setThemeMode(ThemeMode mode) async {
    if (_themeMode == mode) return;
    _themeMode = mode;
    notifyListeners();
    try {
      await _storage.saveThemeMode(serialize(mode));
    } catch (_) {
      // Ignore storage failures so runtime theme toggling keeps working.
    }
  }

  Future<void> cycle() => setThemeMode(switch (_themeMode) {
        ThemeMode.system => ThemeMode.light,
        ThemeMode.light => ThemeMode.dark,
        ThemeMode.dark => ThemeMode.system,
      });

  static ThemeMode parse(String? raw) => switch (raw?.trim().toLowerCase()) {
        'light' => ThemeMode.light,
        'dark' => ThemeMode.dark,
        _ => ThemeMode.system,
      };

  static String serialize(ThemeMode mode) => switch (mode) {
        ThemeMode.light => 'light',
        ThemeMode.dark => 'dark',
        ThemeMode.system => 'system',
      };

  static ThemeModeController? maybeOf(
    BuildContext context, {
    bool listen = false,
  }) {
    try {
      return Provider.of<ThemeModeController>(context, listen: listen);
    } on ProviderNotFoundException {
      return null;
    }
  }
}
