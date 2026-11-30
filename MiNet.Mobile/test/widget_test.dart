import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:provider/provider.dart';

import 'package:minet_mobile/app.dart';
import 'package:minet_mobile/core/network/api_client.dart';
import 'package:minet_mobile/core/realtime/signalr_service.dart';
import 'package:minet_mobile/core/storage/token_storage.dart';
import 'package:minet_mobile/core/theme/app_theme.dart';
import 'package:minet_mobile/features/auth/providers/auth_provider.dart';
import 'package:minet_mobile/features/auth/screens/login_screen.dart';
import 'package:minet_mobile/features/auth/services/auth_repository.dart';
import 'package:minet_mobile/features/feed/models/post_models.dart';
import 'package:minet_mobile/features/feed/widgets/post_card.dart';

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
}
