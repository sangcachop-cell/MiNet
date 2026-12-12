import 'dart:convert';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:minet_mobile/app.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/push_notification_service.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/core/theme/app_theme.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/screens/login_screen.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';
import 'package:minet_mobile/features/chat/providers/chat_provider.dart';
import 'package:minet_mobile/features/chat/services/chat_repository.dart';
import 'package:minet_mobile/features/explore/providers/explore_provider.dart';
import 'package:minet_mobile/features/explore/services/explore_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/providers/feed_provider.dart';
import 'package:minet_mobile/features/feed/services/feed_repository.dart';
import 'package:minet_mobile/features/feed/widgets/post_card.dart';
import 'package:minet_mobile/features/shell/main_shell_screen.dart';
import 'package:minet_mobile/features/social/providers/social_provider.dart';
import 'package:minet_mobile/features/social/screens/profile_screen.dart';
import 'package:minet_mobile/features/social/services/social_repository.dart';

class _RecordingStubAdapter implements HttpClientAdapter {
  final Future<ResponseBody> Function(RequestOptions options) handler;

  _RecordingStubAdapter(this.handler);

  @override
  Future<ResponseBody> fetch(
    RequestOptions options,
    Stream<Uint8List>? requestStream,
    Future<void>? cancelFuture,
  ) async {
    if (requestStream != null) {
      await for (final _ in requestStream) {}
    }
    return handler(options);
  }

  @override
  void close({bool force = false}) {}
}

class _NoopSignalRService extends SignalRService {
  _NoopSignalRService({required super.tokenStorage});

  @override
  Future<void> connect() async {}

  @override
  Future<void> disconnect() async {}
}

void main() {
  testWidgets('MiNetApp routes to LoginScreen when no stored token exists',
      (WidgetTester tester) async {
    await tester.pumpWidget(
      MiNetApp(
        tokenStorage: MemoryTokenStorage(),
        enableDeepLinks: false,
        enablePushNotifications: false,
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byType(LoginScreen), findsOneWidget);
    expect(find.text('Continue with GitHub'), findsOneWidget);
  });

  testWidgets('LoginScreen toggles between Sign in and Create account',
      (WidgetTester tester) async {
    final storage = MemoryTokenStorage();
    final apiClient = ApiClient(tokenStorage: storage);
    final signalR = SignalRService(tokenStorage: storage);
    final authRepo = AuthRepository(apiClient: apiClient);
    final authProvider = AuthProvider(
      repository: authRepo,
      tokenStorage: storage,
      apiClient: apiClient,
      signalRService: signalR,
    );

    addTearDown(() async {
      authProvider.dispose();
      await signalR.dispose();
    });

    await tester.pumpWidget(
      ChangeNotifierProvider<AuthProvider>.value(
        value: authProvider,
        child: MaterialApp(
          theme: AppTheme.light(),
          home: const LoginScreen(),
        ),
      ),
    );

    expect(find.text('MiNet'), findsOneWidget);
    expect(find.text('Continue with GitHub'), findsOneWidget);
    expect(find.text('First name'), findsNothing);

    await tester.tap(find.text('Create account'));
    await tester.pumpAndSettle();

    expect(find.text('First name'), findsOneWidget);
    expect(find.text('Last name'), findsOneWidget);

    // Trigger form validation on empty submit
    await tester.tap(find.widgetWithText(FilledButton, 'Create account'));
    await tester.pump();

    expect(find.text('Enter your first name.'), findsOneWidget);
    expect(find.text('Enter your email address.'), findsOneWidget);
  });

  testWidgets('PostCard renders fenced code block, repo card, and like action',
      (WidgetTester tester) async {
    var liked = false;
    final post = PostItem(
      id: 42,
      content: 'Refactored token rotation:\n```csharp\nreturn Ok(tokens);\n```',
      language: 'csharp',
      languageLabel: 'C#',
      isEdited: true,
      dateCreated: DateTime(2026, 11, 30, 10, 0),
      likesCount: 3,
      commentsCount: 1,
      favoritesCount: 2,
      isLikedByMe: false,
      isFavoritedByMe: true,
      isOwner: true,
      author: const PostAuthor(
        id: 1,
        name: 'Sang Nguyen',
        userName: 'sangdev',
      ),
      repoShare: const PostRepoShare(
        repoFullName: 'tuantran2409/MiNet',
        repoHtmlUrl: 'https://github.com/tuantran2409/MiNet',
        description: 'Developer social network on ASP.NET Core',
        language: 'C#',
        stars: 128,
        forks: 14,
      ),
    );

    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.light(),
        home: Scaffold(
          body: SingleChildScrollView(
            child: PostCard(
              post: post,
              currentUserId: 1,
              onLike: () => liked = true,
            ),
          ),
        ),
      ),
    );

    expect(find.text('Sang Nguyen'), findsOneWidget);
    expect(find.text('return Ok(tokens);'), findsOneWidget);
    expect(find.text('tuantran2409/MiNet'), findsOneWidget);
    expect(find.textContaining('Edited'), findsOneWidget);

    await tester.tap(find.byIcon(Icons.favorite_border));
    await tester.pump();
    expect(liked, isTrue);
  });

  testWidgets(
      'MainShellScreen skips User-only API calls and renders calm portal notice for Admin',
      (WidgetTester tester) async {
    final storage = MemoryTokenStorage();
    await storage.saveTokens(
      accessToken: 'admin-access-token',
      refreshToken: 'admin-refresh-token',
    );

    final requestedPaths = <String>[];
    final dio = Dio(BaseOptions(baseUrl: 'http://localhost:5223'));
    dio.httpClientAdapter = _RecordingStubAdapter((options) async {
      requestedPaths.add(options.path);
      if (options.path == '/api/me') {
        return ResponseBody.fromString(
          jsonEncode({
            'id': 99,
            'name': 'Site Admin',
            'email': 'admin@gmail.com',
            'userName': 'admin.admin',
            'roles': ['Admin'],
            'languages': [],
          }),
          200,
          headers: {
            Headers.contentTypeHeader: ['application/json'],
          },
        );
      }
      if (options.path == '/api/conversations/paged') {
        return ResponseBody.fromString(
          jsonEncode({
            'items': [],
            'totalCount': 0,
            'totalUnreadCount': 0,
            'hasMore': false,
          }),
          200,
          headers: {
            Headers.contentTypeHeader: ['application/json'],
          },
        );
      }
      if (options.path == '/api/devices') {
        return ResponseBody.fromString(
          jsonEncode([]),
          200,
          headers: {
            Headers.contentTypeHeader: ['application/json'],
          },
        );
      }

      return ResponseBody.fromString(
        jsonEncode({
          'status': 403,
          'title': 'Forbidden',
          'detail': 'You do not have permission to access this resource.',
        }),
        403,
        headers: {
          Headers.contentTypeHeader: ['application/problem+json'],
        },
      );
    });

    final apiClient = ApiClient(tokenStorage: storage, dio: dio);
    final signalR = _NoopSignalRService(tokenStorage: storage);
    final socialRepo = SocialRepository(
      apiClient: apiClient,
      tokenStorage: storage,
    );
    final pushService = PushNotificationService(
      registerToken: (_, _, _) async {},
      unregisterToken: (_) async {},
      enabled: false,
    );
    final authProvider = AuthProvider(
      repository: AuthRepository(apiClient: apiClient),
      tokenStorage: storage,
      apiClient: apiClient,
      signalRService: signalR,
    );
    final feedProvider = FeedProvider(
      repository: FeedRepository(apiClient: apiClient),
    );
    final exploreProvider = ExploreProvider(
      repository: ExploreRepository(apiClient: apiClient),
    );
    final chatProvider = ChatProvider(
      repository: ChatRepository(apiClient: apiClient),
      signalR: signalR,
    );
    final socialProvider = SocialProvider(
      repository: socialRepo,
      signalR: signalR,
    );

    addTearDown(() async {
      feedProvider.dispose();
      exploreProvider.dispose();
      chatProvider.dispose();
      socialProvider.dispose();
      authProvider.dispose();
      await pushService.dispose();
      await signalR.dispose();
    });

    await tester.runAsync(() => authProvider.initialize());
    expect(authProvider.isAuthenticated, isTrue);
    expect(authProvider.currentUser?.isAdmin, isTrue);
    requestedPaths.clear();

    await tester.pumpWidget(
      MultiProvider(
        providers: [
          Provider<PushNotificationService>.value(value: pushService),
          ChangeNotifierProvider<AuthProvider>.value(value: authProvider),
          ChangeNotifierProvider<FeedProvider>.value(value: feedProvider),
          ChangeNotifierProvider<ExploreProvider>.value(value: exploreProvider),
          ChangeNotifierProvider<ChatProvider>.value(value: chatProvider),
          ChangeNotifierProvider<SocialProvider>.value(value: socialProvider),
        ],
        child: MaterialApp(
          theme: AppTheme.light(),
          home: const MainShellScreen(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Feed tab: renders calm admin notice, hides New post, never shows 403 copy or Retry
    expect(find.textContaining('Web Admin portal'), findsWidgets);
    expect(find.text('You do not have permission'), findsNothing);
    expect(find.textContaining('You do not have permission'), findsNothing);
    expect(find.text('Retry'), findsNothing);
    expect(find.text('New post'), findsNothing);
    expect(find.byTooltip('New post'), findsNothing);

    // Switch through Explore, Chat, Alerts, and Profile tabs
    await tester.tap(find.text('Explore'));
    await tester.pumpAndSettle();
    expect(find.textContaining('You do not have permission'), findsNothing);
    expect(find.text('Retry'), findsNothing);

    await tester.tap(find.text('Chat'));
    await tester.pumpAndSettle();
    expect(find.text('No conversations found'), findsOneWidget);
    expect(find.textContaining('You do not have permission'), findsNothing);

    await tester.tap(find.text('Alerts'));
    await tester.pumpAndSettle();
    expect(find.textContaining('You do not have permission'), findsNothing);
    expect(find.text('Retry'), findsNothing);

    await tester.tap(find.text('Profile'));
    await tester.pumpAndSettle();
    expect(find.text('Site Admin'), findsOneWidget);
    expect(find.text('Devices (0)'), findsOneWidget);
    expect(find.byTooltip('Sign out'), findsOneWidget);
    expect(find.text('Friends'), findsNothing);
    expect(find.byTooltip('Friends'), findsNothing);
    expect(find.textContaining('You do not have permission'), findsNothing);
    expect(find.text('Retry'), findsNothing);
    await tester.scrollUntilVisible(
      find.text('Sign out'),
      200,
      scrollable: find
          .descendant(
            of: find.byType(ProfileScreen),
            matching: find.byType(Scrollable),
          )
          .first,
    );
    expect(find.text('Sign out'), findsOneWidget);

    final forbiddenPaths = requestedPaths.where(
      (path) =>
          path.startsWith('/api/feed') ||
          path.startsWith('/api/explore') ||
          path.startsWith('/api/bookmarks') ||
          path.startsWith('/api/notifications') ||
          path.startsWith('/api/friends') ||
          RegExp(r'^/api/users/\d+/posts').hasMatch(path),
    );
    expect(forbiddenPaths, isEmpty);
    expect(requestedPaths, contains('/api/conversations/paged'));
    expect(requestedPaths, contains('/api/devices'));
  });
}
