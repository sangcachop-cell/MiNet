import 'dart:async';

import 'package:app_links/app_links.dart';
import 'package:flutter/material.dart';
import 'package:provider/provider.dart';

import 'core/network/api_client.dart';
import 'core/realtime/signalr_service.dart';
import 'core/storage/token_storage.dart';
import 'core/theme/app_theme.dart';
import 'features/auth/providers/auth_provider.dart';
import 'features/auth/screens/login_screen.dart';
import 'features/auth/services/auth_repository.dart';
import 'features/chat/providers/chat_provider.dart';
import 'features/chat/services/chat_repository.dart';
import 'features/explore/providers/explore_provider.dart';
import 'features/explore/services/explore_repository.dart';
import 'features/feed/providers/feed_provider.dart';
import 'features/feed/services/feed_repository.dart';
import 'features/shell/main_shell_screen.dart';
import 'features/social/providers/social_provider.dart';
import 'features/social/services/social_repository.dart';

class MiNetApp extends StatefulWidget {
  final TokenStorage? tokenStorage;
  final bool enableDeepLinks;

  const MiNetApp({
    super.key,
    this.tokenStorage,
    this.enableDeepLinks = true,
  });

  @override
  State<MiNetApp> createState() => _MiNetAppState();
}

class _MiNetAppState extends State<MiNetApp> {
  final GlobalKey<NavigatorState> _navigatorKey = GlobalKey<NavigatorState>();

  late final TokenStorage _tokenStorage;
  late final ApiClient _apiClient;
  late final SignalRService _signalRService;

  late final AuthProvider _authProvider;
  late final FeedProvider _feedProvider;
  late final ExploreProvider _exploreProvider;
  late final ChatProvider _chatProvider;
  late final SocialProvider _socialProvider;

  StreamSubscription<Uri>? _deepLinkSub;
  String? _lastHandledLink;
  DateTime? _lastHandledLinkAt;
  AuthStatus _lastAuthStatus = AuthStatus.initializing;

  @override
  void initState() {
    super.initState();
    _tokenStorage = widget.tokenStorage ?? SecureTokenStorage();
    _apiClient = ApiClient(tokenStorage: _tokenStorage);
    _signalRService = SignalRService(
      tokenStorage: _tokenStorage,
      onTokenRefresh: _apiClient.refreshSessionIfNeeded,
    );

    _authProvider = AuthProvider(
      repository: AuthRepository(apiClient: _apiClient),
      tokenStorage: _tokenStorage,
      apiClient: _apiClient,
      signalRService: _signalRService,
    );
    _feedProvider = FeedProvider(
      repository: FeedRepository(apiClient: _apiClient),
    );
    _exploreProvider = ExploreProvider(
      repository: ExploreRepository(apiClient: _apiClient),
    );
    _chatProvider = ChatProvider(
      repository: ChatRepository(apiClient: _apiClient),
      signalR: _signalRService,
    );
    _socialProvider = SocialProvider(
      repository: SocialRepository(apiClient: _apiClient),
      signalR: _signalRService,
    );

    _authProvider.addListener(_onAuthStateChanged);
    unawaited(_authProvider.initialize());

    if (widget.enableDeepLinks) {
      _initDeepLinks();
    }
  }

  void _onAuthStateChanged() {
    final current = _authProvider.status;
    if (_lastAuthStatus == AuthStatus.authenticated &&
        current == AuthStatus.unauthenticated) {
      _feedProvider.reset();
      _exploreProvider.reset();
      _chatProvider.reset();
      _socialProvider.reset();
      _navigatorKey.currentState?.popUntil((route) => route.isFirst);
    }
    _lastAuthStatus = current;
  }

  void _initDeepLinks() {
    if (!mounted) return;
    try {
      final appLinks = AppLinks();
      // app_links 7.x replays the initial launch URI onto uriLinkStream upon
      // subscription, so a single stream listener handles both cold and warm starts.
      _deepLinkSub = appLinks.uriLinkStream.listen(
        _handleIncomingUri,
        onError: (Object error) {
          debugPrint('Deep link stream error: $error');
        },
      );
    } catch (e) {
      debugPrint('Deep link listener unavailable: $e');
    }
  }

  void _handleIncomingUri(Uri uri) {
    if (!mounted) return;
    final raw = uri.toString();
    final now = DateTime.now();
    if (_lastHandledLink == raw &&
        _lastHandledLinkAt != null &&
        now.difference(_lastHandledLinkAt!) < const Duration(seconds: 3)) {
      return;
    }
    _lastHandledLink = raw;
    _lastHandledLinkAt = now;
    unawaited(_authProvider.handleOAuthCallbackUri(uri));
  }

  @override
  void dispose() {
    _authProvider.removeListener(_onAuthStateChanged);
    unawaited(_deepLinkSub?.cancel());
    _feedProvider.dispose();
    _exploreProvider.dispose();
    _chatProvider.dispose();
    _socialProvider.dispose();
    _authProvider.dispose();
    unawaited(_signalRService.dispose());
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return MultiProvider(
      providers: [
        ChangeNotifierProvider<AuthProvider>.value(value: _authProvider),
        ChangeNotifierProvider<FeedProvider>.value(value: _feedProvider),
        ChangeNotifierProvider<ExploreProvider>.value(value: _exploreProvider),
        ChangeNotifierProvider<ChatProvider>.value(value: _chatProvider),
        ChangeNotifierProvider<SocialProvider>.value(value: _socialProvider),
      ],
      child: MaterialApp(
        navigatorKey: _navigatorKey,
        title: 'MiNet',
        debugShowCheckedModeBanner: false,
        theme: AppTheme.light(),
        darkTheme: AppTheme.dark(),
        themeMode: ThemeMode.system,
        home: const _AuthGate(),
      ),
    );
  }
}

class _AuthGate extends StatelessWidget {
  const _AuthGate();

  @override
  Widget build(BuildContext context) {
    final status = context.select<AuthProvider, AuthStatus>((a) => a.status);

    switch (status) {
      case AuthStatus.initializing:
        final theme = Theme.of(context);
        return Scaffold(
          body: Center(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Container(
                  width: 44,
                  height: 44,
                  decoration: BoxDecoration(
                    color: theme.colorScheme.primary.withValues(alpha: 0.10),
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(
                      color: theme.colorScheme.primary.withValues(alpha: 0.24),
                    ),
                  ),
                  alignment: Alignment.center,
                  child: Icon(
                    Icons.terminal_outlined,
                    size: 22,
                    color: theme.colorScheme.primary,
                  ),
                ),
                const SizedBox(height: AppSpacing.md),
                Text('MiNet', style: theme.textTheme.titleMedium),
                const SizedBox(height: AppSpacing.md),
                const SizedBox(
                  width: 18,
                  height: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                ),
              ],
            ),
          ),
        );
      case AuthStatus.unauthenticated:
        return const LoginScreen();
      case AuthStatus.authenticated:
        return const MainShellScreen();
    }
  }
}
