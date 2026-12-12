import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/core/theme/theme_controller.dart';

class _FailingThemeStorage extends MemoryTokenStorage {
  @override
  Future<String?> readThemeMode() async => throw Exception('read error');

  @override
  Future<void> saveThemeMode(String? mode) async => throw Exception('write error');
}

void main() {
  test('ThemeModeController loads, cycles, and persists mode', () async {
    final storage = MemoryTokenStorage();
    await storage.saveThemeMode('dark');

    final controller = ThemeModeController(storage: storage);
    await controller.initialize();
    expect(controller.themeMode, ThemeMode.dark);

    await controller.cycle();
    expect(controller.themeMode, ThemeMode.system);
    expect(await storage.readThemeMode(), 'system');

    await controller.cycle();
    expect(controller.themeMode, ThemeMode.light);
    expect(await storage.readThemeMode(), 'light');

    await controller.setThemeMode(ThemeMode.dark);
    expect(controller.themeMode, ThemeMode.dark);
    expect(await storage.readThemeMode(), 'dark');
  });

  test('ThemeModeController gracefully tolerates storage errors', () async {
    final controller = ThemeModeController(storage: _FailingThemeStorage());
    await controller.initialize();
    expect(controller.themeMode, ThemeMode.system);

    await controller.setThemeMode(ThemeMode.light);
    expect(controller.themeMode, ThemeMode.light);
  });
}
