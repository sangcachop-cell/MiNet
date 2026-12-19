# MiNet Mobile (Flutter)

Cross-platform Flutter client (Android, iOS, Web) for **MiNet** — connecting via REST API (`/api/*`), JWT Bearer + Refresh Token rotation, SignalR (`/chatHub`, `/notificationHub`, `/callHub`), and WebRTC 1:1 audio/video calls to the ASP.NET Core `.NET 10 LTS` + Oracle AI Database 26ai Free backend.

## Features

- **Auth & Account Security:** Email/password login & registration, GitHub OAuth2 PKCE (`S256`) deep-link flow (`minet://auth/callback`), forgot/reset password, email confirmation, set password for OAuth accounts, logout all devices, account deletion.
- **Feed & Stories:** Paginated feed, language filter chips, code-block syntax highlighting, interactive multi-story Story Viewer (swipe/arrows/progress per author/author profile tap), CRUD posts with camera/gallery upload, likes, favorites, comments, reports, clickable `#hashtags` & Trending Hashtags.
- **GitHub Explore:** Discover repositories (`Most stars` / `Rising fast` velocity), Repo of the Day, custom date range & language filters, bookmarks, share-to-feed with social proof.
- **Realtime Chat & 1:1 Calls:** DM and Group conversations, SignalR realtime messaging with gap recovery (`beforeId`/`afterId`/`throughId`), message search, edit/delete, authenticated image/file attachments, WebRTC 1:1 audio/video calls with reconnect lease & Call History sheet.
- **Social & Profile:** Realtime notification bell + push token registration (FCM), Friends & stack-based suggestions, public profiles, Light/Dark/System theme switcher.

## Local Development

```powershell
cd MiNet.Mobile
flutter pub get
dart analyze
flutter test
```

### Run Against Local Backend

- **Web / Desktop:** defaults to `http://localhost:5223`
- **Android Emulator:** defaults to `http://10.0.2.2:5223`
- **Override API URL:**

```powershell
flutter run -d chrome --dart-define=MINET_API_URL=http://localhost:5223
flutter build web --release --no-tree-shake-icons --pwa-strategy=none --dart-define=MINET_API_URL=http://localhost:5223
```
