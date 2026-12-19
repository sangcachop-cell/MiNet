using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Models;

namespace MiNet.Data.Helpers
{
    /// <summary>
    /// Idempotent Development-only bulk dataset seeder that provisions user1@gmail.com..user400@gmail.com
    /// plus enriches user@gmail.com and moderation states (locked/deleted accounts) with natural Vietnamese IT
    /// community content, 401 unique real GitHub developer avatars, 180 unique post photos, 135 fresh active
    /// story photos, 178 real GitHub repos with real owner avatars, chat attachments, and organic power-law
    /// engagement distributions.
    /// </summary>
    public static class BulkDatasetSeeder
    {
        public const string BulkSeedPassword = DbInitializer.DemoSeedPassword;
        public const int BulkUserCount = 400;
        private const string BulkMarkerGroupTitle = "Hội Backend .NET & Oracle 26ai";

        // 50 distinct code snippet templates across 14+ languages (Oracle 26ai aligned, zero SQL Server leftovers)
        private static readonly (string LangTag, string Lead, string Code, string Tags)[] CodePostTemplates =
        {
            ("csharp", "API feed từng vọt lên {0}ms sau khi thêm 4 lệnh `.Include()` lồng nhau. Đổi sang `AsNoTracking().AsSplitQuery()` phát p95 tụt xuống còn {1}ms luôn.", "var feed = await db.Posts\n    .AsNoTracking()\n    .AsSplitQuery()\n    .Where(p => !p.IsDeleted && !p.IsPrivate)\n    .OrderByDescending(p => p.DateCreated)\n    .Take(20)\n    .ToListAsync(ct);", "#dotnet #csharp #toiuu #oracle"),
            ("csharp", "Mẹo nhỏ cho anh em làm .NET 10: đừng bao giờ nuốt mất `CancellationToken` ở tầng Service. Truyền `ct` xuống tận EF Core giúp giải phóng connection ngay khi user hủy request giữa chừng.", "public Task<List<Post>> SearchAsync(string q, CancellationToken ct) =>\n    _db.Posts.AsNoTracking().Where(p => p.Content.ToLower().Contains(q)).Take(30).ToListAsync(ct);", "#dotnet #cleancode #laptrinh"),
            ("csharp", "Mới xử lý xong race condition lúc logout toàn bộ thiết bị bằng cách khóa `DBMS_LOCK.REQUEST` trong Oracle 26ai trước khi xoay vòng SecurityStamp. Token cũ hết cửa lọt.", "await db.Database.ExecuteSqlInterpolatedAsync(\n    $\"BEGIN v_res := DBMS_LOCK.REQUEST(id => {lockId}, lockmode => DBMS_LOCK.X_MODE, timeout => 5, release_on_commit => TRUE); END;\");", "#dotnet #security #baomat #oracle"),
            ("csharp", "Kinh nghiệm tránh lỗi `ORA-01795` trên Oracle khi lọc danh sách ID lớn hơn 1.000 phần tử: chia `Chunk(500)` ngay ở tầng Service cho an toàn tuyệt đối.", "foreach (var chunk in recipientIds.Chunk(500))\n{\n    var batch = chunk.ToList();\n    rows.AddRange(await db.UserLanguages.AsNoTracking().Where(l => batch.Contains(l.UserId)).ToListAsync(ct));\n}", "#oracle #csharp #fixbug #backend"),
            ("csharp", "Tách rạch ròi Cookie và JWT Bearer trên SignalR hub bằng PolicyScheme: tránh cảnh trình duyệt chạy Web MVC + Flutter Web chung localhost gửi lẫn Cookie làm rớt WebSocket.", "options.ForwardDefaultSelector = ctx =>\n    ctx.Request.Headers.Authorization.ToString().StartsWith(\"Bearer \")\n    || !string.IsNullOrEmpty(ctx.Request.Query[\"access_token\"])\n        ? JwtBearerDefaults.AuthenticationScheme\n        : IdentityConstants.ApplicationScheme;", "#security #baomat #dotnet #jwt"),
            ("csharp", "Đừng bao giờ tin mỗi `Content-Type` từ client gửi lên khi upload ảnh. Kiểm tra trực tiếp magic bytes (PNG/JPEG/GIF/WEBP) chặn đứng trò đổi đuôi file SVG/HTML giả làm ảnh.", "static bool IsPng(ReadOnlySpan<byte> header) =>\n    header.Length >= 8 && header[..8].SequenceEqual(\"\\x89PNG\\r\\n\\x1a\\n\"u8);", "#security #baomat #csharp"),
            ("csharp", "Mẹo viết integration test với Oracle 26ai Free trong xUnit: mỗi class test tự tạo một schema riêng rồi `DROP USER ... CASCADE` lúc dọn dẹp để chạy song song không đụng nhau.", "var schema = $\"MINET_TEST_{Guid.NewGuid():N}\"[..27].ToUpperInvariant();\n// Migrate, chay test tren Oracle that, roi DROP USER ... CASCADE trong DisposeAsync", "#testing #dotnet #oracle"),
            ("csharp", "Cẩn thận bẫy truyền `string[]` vào `UseMiddleware<T>(...)` trong ASP.NET Core: nhớ ép kiểu `(object)allowedOrigins` để framework không bung mảng thành nhiều tham số rời.", "app.UseMiddleware<PrivateMediaAccessMiddleware>((object)allowedCorsOrigins);", "#dotnet #fixbug #kinhnghiem"),
            ("csharp", "Dùng `ExecuteUpdateAsync` đánh dấu đã đọc toàn bộ thông báo theo mốc `cutoffId` giúp tốc độ xử lý nhanh gấp {1} lần vì không phải load hàng trăm entity lên RAM.", "await _db.Notifications\n    .Where(n => n.UserId == userId && n.Id <= cutoffId && !n.IsRead)\n    .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));", "#dotnet #efcore #toiuu"),
            ("csharp", "Chuẩn hóa cột `NCLOB` trên Oracle để nhận chuỗi rỗng an toàn: vì Oracle coi `\"\"` là `NULL`, giữ setter tự đổi `null -> string.Empty` sẽ tránh `ORA-01400` triệt để.", "private string _content = string.Empty;\npublic string Content { get => _content; set => _content = value ?? string.Empty; }", "#oracle #dotnet #fixbug"),

            ("dart", "Anh em làm Flutter hay dính lỗi `BuildContext` khi user đóng modal Story lúc đang upload ảnh: nhớ kiểm tra `if (!mounted) return;` sau mọi lệnh `await` gọi mạng nhé.", "Future<void> _submitStory(XFile file) async {\n  await context.read<StoriesProvider>().upload(file);\n  if (!mounted) return;\n  Navigator.of(context).pop(true);\n}", "#flutter #dart #fixbug #laptrinh"),
            ("dart", "SignalR bên Flutter hồi trước hay bị lặp 2 tin nhắn cuối mỗi khi rớt mạng rồi nối lại. Lưu mốc `afterId` và gộp theo map ID là dứt điểm hoàn toàn.", "Future<void> syncMissedMessages(int roomId, int lastKnownId) async {\n  final gap = await _chatRepo.getMessages(roomId, afterId: lastKnownId);\n  for (final m in gap) { _byId[m.id] = m; }\n  notifyListeners();\n}", "#flutter #dart #fixbug #systemdesign"),
            ("dart", "Đo hiệu năng trên Flutter Web: bọc `RepaintBoundary` quanh từng card bài viết có code block giúp thời gian dựng frame giảm từ {0}ms xuống còn {1}ms khi cuộn nhanh.", "ListView.separated(\n  itemCount: posts.length,\n  itemBuilder: (_, i) => RepaintBoundary(child: PostCard(post: posts[i])),\n  separatorBuilder: (_, __) => const SizedBox(height: 12),\n);", "#flutter #toiuu #performance"),
            ("dart", "Widget test mà mock hết HTTP đôi khi bỏ sót lỗi đổi tên field JSON từ backend. Thêm bài test parse file fixture thật giúp bắt được lỗi đổi `totalCount` trước khi lên prod.", "test('PagedPosts parse dung du lieu server', () {\n  final page = PagedPosts.fromJson(fixtureMap);\n  expect(page.totalCount, greaterThan(0));\n  expect(page.hasMore, isTrue);\n});", "#flutter #testing #dart"),
            ("dart", "Single-flight refresh token trong Dio interceptor: dù 5 API trả 401 cùng lúc cũng chỉ gọi `/api/auth/refresh` đúng 1 lần rồi phát lại các request đang chờ.", "Future<String?> refreshOnce() {\n  return _inFlightRefresh ??= _performRefresh().whenComplete(() => _inFlightRefresh = null);\n}", "#flutter #security #dart #jwt"),
            ("dart", "Xây Story Viewer hỗ trợ phím mũi tên và thanh progress theo từng tác giả bằng `PageView.builder` + `CallbackShortcuts` trên Flutter Web cực kỳ mượt.", "CallbackShortcuts(\n  bindings: {\n    const SingleActivator(LogicalKeyboardKey.arrowRight): _nextStory,\n    const SingleActivator(LogicalKeyboardKey.arrowLeft): _prevStory,\n  },\n  child: PageView.builder(controller: _pageController, itemCount: stories.length, itemBuilder: _buildSlide),\n)", "#flutter #dart #uiux #chiase"),

            ("typescript", "Bên dự án NestJS mình đổi phân trang từ `OFFSET` sang keyset `(createdAt, id)`, kết quả lướt tới trang {0} vẫn nhanh y hệt trang đầu dù bảng có hàng triệu dòng.", "const rows = await prisma.message.findMany({\n  where: { conversationId, id: { lt: beforeId } },\n  orderBy: { id: 'desc' },\n  take: 30,\n});", "#typescript #sql #toiuu #performance"),
            ("typescript", "Thay sạch mấy hộp thoại `window.confirm()` mặc định bằng thẻ `<dialog>` thuần của HTML, vừa hỗ trợ phím tắt vừa ăn theo Dark Mode cực đẹp.", "function openConfirmDialog(dialog: HTMLDialogElement): Promise<boolean> {\n  dialog.showModal();\n  return new Promise((resolve) => {\n    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'confirm'), { once: true });\n  });\n}", "#typescript #react #a11y #chiase"),
            ("typescript", "Lúc làm search gợi ý thì team mình vẫn ưu tiên `AbortController` thuần trong `useEffect` cho nhẹ, hủy ngay request cũ khi người dùng gõ tiếp.", "useEffect(() => {\n  const ac = new AbortController();\n  fetch(`/api/search?q=${encodeURIComponent(q)}`, { signal: ac.signal })\n    .then(r => r.json()).then(setData).catch(() => {});\n  return () => ac.abort();\n}, [q]);", "#react #typescript #javascript #hoctap"),
            ("typescript", "Mẹo Next.js App Router: tách các widget thống kê nặng vào `<Suspense>` riêng để trang chính hiện ra dưới {1}ms cho người dùng đỡ phải chờ.", "<Suspense fallback={<AnalyticsSkeleton />}>\n  <TrendingReposPanel />\n</Suspense>", "#nextjs #react #toiuu"),
            ("typescript", "Nhắc nhẹ anh em làm OAuth2 PKCE cho app mobile: mỗi lần đăng nhập phải sinh `code_verifier` ngẫu nhiên mới hoàn toàn và gắn `state` tối thiểu 22 ký tự chống CSRF.", "const verifier = base64Url(crypto.getRandomValues(new Uint8Array(32)));\nconst challenge = base64Url(await crypto.subtle.digest('SHA-256', encode(verifier)));", "#oauth #baomat #typescript"),
            ("typescript", "Dẹp được 90% ca Playwright test chập chờn trên CI sau khi bỏ hết `waitForTimeout(1000)` và chuyển sang chờ đúng API response trả về.", "await Promise.all([\n  page.waitForResponse(r => r.url().includes('/api/posts') && r.status() === 200),\n  page.getByRole('button', { name: 'Publish' }).click(),\n]);", "#playwright #testing #typescript"),
            ("typescript", "Bật `noUncheckedIndexedAccess` trong `tsconfig.json` phát hiện ngay hơn chục chỗ truy cập mảng có nguy cơ `undefined` ở runtime.", "{\n  \"compilerOptions\": {\n    \"strict\": true,\n    \"noUncheckedIndexedAccess\": true\n  }\n}", "#typescript #cleancode #fixbug"),

            ("javascript", "Lý do nút bật Dark Mode tự dưng tịt khi bấm trúng icon SVG bên trong: `event.target` dính vào `<path>` chứ không phải `<button>`. Đổi qua `closest('#themeToggleBtn')` là ăn cả chuột lẫn cảm ứng.", "document.addEventListener('click', (e) => {\n  const btn = e.target.closest('#themeToggleBtn');\n  if (!btn) return;\n  document.documentElement.classList.toggle('dark');\n});", "#javascript #fixbug #kinhnghiem"),
            ("javascript", "Kinh nghiệm làm WebRTC: lúc tắt cuộc gọi mà chỉ `.close()` `RTCPeerConnection` quên `.stop()` từng `MediaStreamTrack` là đèn camera trên laptop vẫn sáng trưng.", "localStream?.getTracks().forEach(track => track.stop());\npeerConnection?.close();\npeerConnection = null;", "#webrtc #javascript #fixbug"),
            ("javascript", "Gắn sự kiện `pagehide` giúp giải phóng kết nối cuộc gọi và tắt micro sạch sẽ ngay khi người dùng đóng tab hoặc bấm nút Back trình duyệt.", "window.addEventListener('pagehide', () => {\n  if (activeCallId) navigator.sendBeacon('/api/calls/cleanup', JSON.stringify({ callId: activeCallId }));\n  releaseMediaTracks();\n});", "#javascript #webrtc #hethong"),

            ("css", "Soi giao diện 390px trên điện thoại mới phát hiện lỗi tràn ngang do đoạn code block dài nằm trong CSS Grid. Đặt `minmax(0, 1fr)` là hết bệnh ngay.", ".minet-feed-layout {\n  display: grid;\n  grid-template-columns: minmax(0, 640px) 300px;\n  gap: 1.5rem;\n}", "#css #a11y #fixbug"),
            ("css", "Khóa tỉ lệ ảnh avatar 1:1 và co giãn khung tìm kiếm phòng chat bằng `clamp()` giúp header không bao giờ bị vỡ hay cắt nút Clear.", ".chat-room-search input {\n  width: clamp(95px, 12vw, 140px);\n}\n.avatar-square { aspect-ratio: 1 / 1; object-fit: cover; }", "#css #uiux #chiase"),

            ("sql", "Tối ưu Oracle 26ai thành công: thêm composite index cho `(\"UserId\", \"IsRead\", \"DateCreated\")` trên bảng `Notifications` giúp độ trễ load chuông tụt từ {0}ms xuống còn {1}ms.", "CREATE INDEX IX_NOTIF_USER_UNREAD\nON \"Notifications\" (\"UserId\", \"IsRead\", \"DateCreated\" DESC);", "#oracle #sql #toiuu #hethong"),
            ("sql", "Mẹo kiểm tra execution plan thực tế trên Oracle AI Database 26ai Free trước khi duyệt PR migration bảng lớn:", "EXPLAIN PLAN FOR\nSELECT * FROM \"Posts\" WHERE \"IsDeleted\" = 0 AND \"IsPrivate\" = 0 ORDER BY \"DateCreated\" DESC FETCH FIRST 20 ROWS ONLY;\nSELECT * FROM TABLE(DBMS_XPLAN.DISPLAY);", "#oracle #sql #performance"),
            ("sql", "Dùng `MERGE INTO ... USING DUAL` trên Oracle thay cho câu lệnh kiểm tra tồn tại rồi mới insert, kết hợp `DBMS_LOCK` giúp chống xung đột ghi đa thiết bị cực chuẩn.", "MERGE INTO \"DeviceTokenRegistrationFences\" t\nUSING (SELECT :p0 AS \"TokenHash\" FROM DUAL) s\nON (t.\"TokenHash\" = s.\"TokenHash\")\nWHEN NOT MATCHED THEN INSERT (\"TokenHash\", \"RegistrationSequence\") VALUES (s.\"TokenHash\", 1);", "#oracle #sql #backend"),
            ("sql", "Mẹo đánh partial index trên PostgreSQL cho bảng hay dùng soft-delete: chỉ index các dòng đang hoạt động giúp giảm {1}% dung lượng index.", "CREATE INDEX idx_posts_active_feed\nON posts (date_created DESC, id DESC)\nWHERE is_deleted = false AND is_private = false;", "#postgres #sql #toiuu"),

            ("python", "Chống cache stampede cho Redis khi nhiều người bấm Explore cùng lúc: dùng single-flight lock để chỉ 1 request đi lấy dữ liệu mới, các request còn lại chờ ké.", "def get_trending_cached(key: str, ttl: int = 900):\n    val = redis_client.get(key)\n    if val: return json.loads(val)\n    with redis_client.lock(f'lock:{key}', timeout=5):\n        return redis_client.get(key) or refresh_and_store(key, ttl)", "#redis #python #systemdesign"),
            ("python", "Chống lỗ hổng SSRF khi server đi fetch webhook từ URL người dùng nhập: phân giải DNS trước rồi chặn toàn bộ dải IP nội bộ (`127.0.0.0/8`, `169.254.169.254`).", "ip = ipaddress.ip_address(socket.gethostbyname(parsed.hostname))\nif ip.is_private or ip.is_loopback or ip.is_link_local:\n    raise ValueError('Blocked internal network address')", "#security #baomat #python"),
            ("python", "Thử nghiệm RAG trên kho tài liệu nội bộ: kết hợp tìm kiếm từ khóa BM25 với vector search qua công thức Reciprocal Rank Fusion kéo Recall@5 lên {1}%.", "def rrf_score(ranks: list[int], k: int = 60) -> float:\n    return sum(1.0 / (k + r) for r in ranks)", "#ai #rag #llm #python"),
            ("python", "Chạy thử `qwen2.5-coder:7b` local qua Ollama để tóm tắt diff PR tự động — trả JSON có cấu trúc mất chưa tới 1.8 giây trên GPU 12GB VRAM.", "resp = requests.post('http://localhost:11434/api/generate', json={\n    'model': 'qwen2.5-coder:7b', 'prompt': diff_prompt, 'format': 'json', 'stream': False\n})", "#ai #llm #python #congnghe"),
            ("python", "Fix lỗi loss vọt lên NaN khi fine-tune PyTorch mixed-precision bằng cách bật gradient clipping (`max_norm=1.0`) và chuyển qua BF16.", "torch.nn.utils.clip_grad_norm_(model.parameters(), max_norm=1.0)\noptimizer.step()\noptimizer.zero_grad(set_to_none=True)", "#ai #python #fixbug"),
            ("python", "Script nhỏ tụi mình hay chạy để đo p50, p95, p99 trước mỗi đợt release — xem trung bình cộng dễ bị đánh lừa bởi mấy request trúng cache lắm.", "samples.sort()\np50 = samples[int(len(samples) * 0.50)]\np95 = samples[int(len(samples) * 0.95)]\np99 = samples[int(len(samples) * 0.99)]", "#python #performance #testing"),

            ("go", "Service Go bị tăng RAM liên tục khi traffic giật cục, hóa ra do chưa giới hạn worker pool và quên `GOMEMLIMIT`. Share lại đoạn graceful shutdown chuẩn tụi mình đang dùng:", "ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)\ndefer stop()\n<-ctx.Done()\nshutdownCtx, cancel := context.WithTimeout(context.Background(), 10*time.Second)\ndefer cancel()\n_ = srv.Shutdown(shutdownCtx)", "#golang #devops #toiuu"),
            ("go", "Giới hạn số goroutine đồng thời bằng `errgroup.SetLimit` giúp tải vài trăm ảnh kiểm chứng mà không bao giờ làm ngạt socket hay tràn bộ nhớ.", "g, ctx := errgroup.WithContext(parentCtx)\ng.SetLimit(12)\nfor _, url := range urls {\n    g.Go(func() error { return fetchAsset(ctx, url) })\n}\nreturn g.Wait()", "#golang #cleancode #performance"),

            ("rust", "Tránh giữ `std::sync::Mutex` qua điểm `.await` trong Tokio nhé mọi người — mình vừa đổi sang channel `mpsc` có giới hạn là hết hẳn lỗi khựng executor.", "tokio::select! {\n    _ = heartbeat.tick() => { tx.send(Frame::Ping).await?; }\n    Some(cmd) = rx.recv() => { handle_command(cmd).await?; }\n}", "#rust #systemdesign #fixbug"),
            ("rust", "So sánh parse JSON kiểu zero-copy với deserialize toàn bộ trong Rust: chỉ đọc đúng trường `event_type` giúp giảm tới {1}% lượt cấp phát bộ nhớ.", "#[derive(serde::Deserialize)]\nstruct Envelope<'a> { event_type: &'a str, #[serde(borrow)] payload: &'a serde_json::value::RawValue }", "#rust #toiuu #cleancode"),

            ("java", "Bài học sau sự cố sập pool HikariCP lúc nửa đêm: gọi webhook thanh toán chậm ngay trong `@Transactional` làm nghẽn sạch connection DB. Luôn đẩy HTTP call ra ngoài transaction nhé anh em.", "@Service\npublic class BillingFacade {\n    public Receipt charge(OrderCmd cmd) {\n        var gateway = paymentClient.authorize(cmd); // outside TX\n        return billingTxService.persistReceipt(cmd, gateway);\n    }\n}", "#java #kinhnghiem #hethong #systemdesign"),
            ("kotlin", "Mẫu Kotlin `Flow` gọn nhẹ cho thanh tìm kiếm realtime, gõ tới đâu lọc tới đó mà không spam request lên server:", "val results = queryFlow\n    .debounce(300)\n    .map { it.trim() }\n    .distinctUntilChanged()\n    .flatMapLatest { q -> searchRepo.search(q) }", "#kotlin #laptrinh #cleancode"),
            ("swift", "Debug lỗi giật màn hình trên SwiftUI: hóa ra decode cục JSON feed 4MB ngay trên `@MainActor` làm đứng thanh cuộn. Đẩy sang `Task.detached` phát mượt 120Hz lại ngay.", "func loadFeed() async throws -> [PostDTO] {\n    let (data, _) = try await URLSession.shared.data(from: feedURL)\n    return try await Task.detached(priority: .userInitiated) {\n        try JSONDecoder().decode([PostDTO].self, from: data)\n    }.value\n}", "#swift #toiuu #debugging"),
            ("cpp", "Lỗi kinh điển trong C++20 hay gặp lúc review code: trả về `std::string_view` trỏ vào biến tạm `std::string`, biên dịch `-O2` vẫn chạy mà bật ASan lên là báo lỗi ngay.", "// Return std::string when constructing new text\nstd::string build_cache_key(std::string_view prefix, int id) {\n    return std::format(\"{}:{}\", prefix, id);\n}", "#cpp #debugging #kinhnghiem"),

            ("bash", "Ép cân Docker image .NET 10 từ {0}MB xuống còn {1}MB bằng multi-stage build kết hợp `aspnet:10.0-alpine`. Pull image khi deploy nhanh hơn hẳn.", "docker build --target runtime -t minet-api:10-alpine .\ndocker images minet-api:10-alpine --format '{{.Repository}}:{{.Tag}} -> {{.Size}}'", "#docker #devops #dotnet"),
            ("bash", "Lưu ý khi cấu hình Nginx làm reverse proxy cho SignalR / WebSocket: quên 2 dòng `proxy_http_version 1.1` và `Upgrade` là client tự tụt xuống Long Polling lúc nào không hay.", "proxy_http_version 1.1;\nproxy_set_header Upgrade $http_upgrade;\nproxy_set_header Connection \"upgrade\";\nproxy_read_timeout 3600s;", "#devops #fixbug #hethong"),
            ("bash", "Thói quen nhỏ giúp tốc độ review PR của team tăng gấp đôi: luôn kèm 2-3 dòng lệnh kiểm chứng và kết quả test vào phần mô tả PR.", "git diff --stat origin/main...HEAD\ndotnet test --configuration Release", "#codereview #kinhnghiem #cleancode"),
            ("yaml", "Từ ngày cấu hình `readinessProbe` trỏ vào `/health/ready` trên Kubernetes, team mình không còn cảnh pod vừa lên chưa kết nối xong Oracle mà đã nhận traffic gây lỗi 502 nữa.", "readinessProbe:\n  httpGet:\n    path: /health/ready\n    port: 8080\n  initialDelaySeconds: 5\n  periodSeconds: 10", "#kubernetes #devops #hethong"),
            ("yaml", "Mẹo tăng tốc GitHub Actions: cache thư mục NuGet và Flutter pub theo hash của file lock giúp thời gian chạy CI mỗi PR giảm hơn một nửa.", "- uses: actions/cache@v4\n  with:\n    path: ~/.nuget/packages\n    key: ${{ runner.os }}-nuget-${{ hashFiles('**/packages.lock.json') }}", "#devops #testing #toiuu")
        };

        // 48 distinct Vietnamese IT discussion / Q&A / devlog / postmortem templates
        private static readonly (string Content, string Tags, bool CanAttachImage)[] PublicDiscussionTemplates =
        {
            ("Quan điểm cá nhân: nhiều team nhảy sang microservices hơi sớm khi nghiệp vụ chưa đủ lớn. Một Modular Monolith chia module rõ ràng với 1 database đánh index chuẩn vẫn dễ bảo trì hơn 10 service rời rạc.", "#systemdesign #hethong #cleancode", false),
            ("Hỏi đáp anh em làm API cho app mobile: khi mạng 4G chập chờn thì mọi người chọn phân trang kiểu cursor (`afterId`/`beforeId`) hay dùng ETag + delta sync? Mình đang làm màn chat cần thật ổn định.", "#hethong #flutter #dotnet #chiase", false),
            ("Rút kinh nghiệm sau sự cố chiều nay: một job dọn dữ liệu thiếu điều kiện `WHERE` không phải lỗi của cá nhân nào — đó là lỗi thiếu integration test và thiếu chốt chặn số dòng xóa tối đa.", "#kinhnghiem #devops #testing #tamsu", true),
            ("Vừa rà soát lại độ tương phản màu (WCAG AA) cho cả Light Mode và Dark Mode trên màn hình 390px. Mấy dòng timestamp màu xám trên nền tin nhắn xanh rất dễ bị chìm nếu không chỉnh kỹ.", "#a11y #css #congnghe", true),
            ("So sánh nhanh sau 6 tháng dùng cả Playwright và Cypress: khả năng mở nhiều tab test WebSocket/WebRTC cùng trace viewer của Playwright khiến cả team QA chuyển hẳn sang dùng luôn.", "#playwright #testing #typescript", false),
            ("Mẹo review code giúp team bớt căng thẳng hẳn: mấy lỗi format nhỏ thì gắn nhãn `nit:`, còn góp ý sửa kiến trúc thì giải thích rõ *tại sao* thay vì chỉ bảo sửa đi.", "#codereview #tamsu #cleancode", false),
            ("Đừng copy `DateTime.UtcNow` theo thói quen mà không kiểm tra schema DB đang lưu giờ gì nhé anh em. Nhất quán một chuẩn thời gian xuyên suốt cả dự án quan trọng hơn nhiều.", "#dotnet #oracle #fixbug", false),
            ("Nhật ký dev: vừa xử lý xong vụ gọi audio/video WebRTC 1:1 tự nối lại mượt mà khi rớt Wi-Fi vài giây bằng cách giữ lease tạm thời thay vì ngắt cuộc gọi ngay lập tức.", "#webrtc #flutter #dotnet #laptrinh", true),
            ("Nhắc nhẹ mấy bạn mới làm backend: tuyệt đối không cache response lỗi 403 hoặc 429 rate-limit từ API bên thứ 3 (như GitHub)! Dính 1 phát là cả hệ thống bị khóa theo 15 phút luôn.", "#laptrinh #fixbug #kinhnghiem", false),
            ("So sánh Redis với `IMemoryCache` tích hợp sẵn: dự án chạy 1 node cứ bắt đầu với `IMemoryCache` qua interface rõ ràng, khi nào scale nhiều server hẵng thêm Redis đỡ tốn công vận hành.", "#redis #systemdesign #dotnet", false),
            ("Hỏi anh em làm AI: mọi người đánh giá độ ảo giác (hallucination) của RAG trong CI bằng cách nào cho đỡ tốn tiền API? Mình đang tính dựng bộ test chấm điểm bằng Ollama local.", "#ai #rag #llm #testing", false),
            ("Nhắc trước khi chạy migration lớn: thêm cột `NOT NULL` có giá trị mặc định trên bảng vài chục triệu dòng vẫn cần kiểm tra khóa ghi tùy phiên bản DB. Nhớ test trên bản sao staging trước!", "#oracle #sql #devops", false),
            ("Thay hết mấy chỗ load toàn bộ bảng trong trang thống kê Admin bằng truy vấn `CountAsync()` và `GroupBy`. Thời gian tải trang tụt từ 620ms xuống dưới 75ms.", "#oracle #toiuu #dotnet", true),
            ("Mọi người tổ chức state trong Flutter thế nào khi một màn hình vừa có phân trang REST, vừa có nút like phản hồi tức thì, vừa nhận tin nhắn SignalR realtime? Chia sẻ góc nhìn với mình nhé.", "#flutter #dart #hoctap", false),
            ("Checklist bảo mật tụi mình luôn kiểm tra trước khi deploy: CSP header, `X-Content-Type-Options: nosniff`, kiểm tra magic bytes file upload, rate limit đăng nhập và tuyệt đối không lộ secret trong git.", "#security #baomat #devops", false),
            ("Tối ưu cache khi build Docker: luôn `COPY *.csproj` / `package-lock.json` để restore gói trước rồi mới copy toàn bộ source code. Team mình tiết kiệm được cả tiếng chờ CI mỗi ngày.", "#docker #devops #toiuu", false),
            ("3 năm code Rust tay ngang, điều giá trị nhất mình học được để áp dụng ngược lại cho C# và TypeScript không phải tốc độ — mà là tư duy rõ ràng về vòng đời dữ liệu và xử lý lỗi.", "#rust #tamsu #cleancode", false),
            ("Góc nhìn tuyển dụng IT: một buổi ngồi debug chung 45 phút trên một PR đang lỗi cho thấy thực lực ứng viên rõ gấp 10 lần mấy bài đảo cây nhị phân trên bảng trắng.", "#phongvan #tamsu #kinhnghiem", false),
            ("Mới đo lại độ trễ local cho 5 API chính sau khi tăng dữ liệu gấp 4 lần trên Oracle 26ai Free — p95 vẫn giữ mượt dưới 120ms. Có baseline đo thật yên tâm hẳn.", "#performance #testing #oracle", true),
            ("Nếu endpoint hủy đăng ký push notification trên mobile không kiểm tra số thứ tự tăng dần, một request mạng chậm từ phiên đăng nhập cũ có thể vô tình xóa nhầm token của máy mới.", "#security #hethong #fixbug", false),
            ("Kinh nghiệm làm Frontend: thay vì đồng bộ giá trị qua 3 cái `useEffect` chồng chéo, hãy tính toán trực tiếp lúc render. Nửa số lỗi nháy giao diện của team biến mất nhờ xóa bớt state thừa.", "#react #typescript #cleancode", false),
            ("Vừa hoàn thiện điều hướng bàn phím, nhãn ARIA và modal `<dialog>` đồng bộ cho toàn bộ trang quản trị Admin. Không còn hộp thoại alert mặc định nào của trình duyệt nữa.", "#a11y #javascript #congnghe", true),
            ("Bài học Kubernetes: đừng bao giờ bỏ trống `resources.requests` và `limits`, và nhớ cấu hình `PodDisruptionBudget` trước khi bật tự động scale node.", "#kubernetes #devops #kinhnghiem", false),
            ("Hỏi đáp: team quy mô vừa và nhỏ thì mọi người chọn bộ giám sát nào? Đang cân nhắc giữa Prometheus + Grafana + Loki với giải pháp OpenTelemetry trọn gói.", "#devops #hethong #congnghe", false),
            ("Chiến thắng nhỏ hôm nay: xử lý triệt để lỗi N+1 query trong worker gửi Weekly Digest bằng cách gộp toàn bộ ngôn ngữ lập trình của user theo từng batch 500 user.", "#oracle #dotnet #toiuu", false),
            ("Lý do không nên lấy mỗi ID tự tăng làm cursor phân trang nếu sort theo ngày: các bản ghi seed cùng lúc trùng timestamp rất dễ bị nhảy dòng nếu không kèm `(DateCreated DESC, Id DESC)`.", "#sql #systemdesign #fixbug", false),
            ("Thử nghiệm chạy bộ test Web JS bằng Bun so với Node LTS — thời gian khởi động nhanh thấy rõ, nhưng trên CI vẫn giữ Node LTS để đảm bảo đồng nhất môi trường.", "#javascript #typescript #testing", false),
            ("Debug CORS trên máy cá nhân: nhớ là `http://localhost:8080` và `http://127.0.0.1:8080` bị trình duyệt tính là 2 origin khác nhau nhé! Và đừng bao giờ bật `AllowAnyOrigin()` chung với `AllowCredentials()`.", "#baomat #fixbug #kinhnghiem", false),
            ("Nguyên tắc kiến trúc giữ team sống khỏe: không bao giờ trả trực tiếp Entity của EF Core ra ngoài API, luôn map sang DTO riêng để tránh vòng lặp serialize và lộ cột nhạy cảm.", "#dotnet #cleancode #systemdesign", true),
            ("Ai đang chuyển từ REST polling sang SignalR / WebSocket lưu ý: hãy coi sự kiện realtime là tín hiệu báo mới, luôn giữ API HTTP lấy dữ liệu bù mỗi khi rớt mạng nối lại.", "#systemdesign #flutter #dotnet", false),
            ("Chuyện nghề QA: có con bug chỉ rụng sau 17h chiều giờ Việt Nam vì test dùng `DateTime.Today` còn DB lưu UTC. Đổi sang thống nhất giờ máy chủ và inject thời gian là test xanh 100%.", "#testing #fixbug #dotnet", false),
            ("Hệ sinh thái Python dạo này làm nhanh thật sự — bộ `uv` + `ruff` + FastAPI + Pydantic v2 dựng xong một microservice có type check rõ ràng trong chớp mắt.", "#python #devops #congnghe", false),
            ("Thay vì tranh luận tabs hay spaces trong bình luận PR, cứ gắn Biome hoặc Prettier vào pre-commit hook để dành thời gian bàn về logic và bảo mật.", "#codereview #cleancode #typescript", false),
            ("Hoàn thiện tính năng chạm để zoom ảnh toàn màn hình, thanh progress Story theo từng tác giả và xem bình luận trực tiếp trên Flutter. Chăm chút tiểu tiết UX làm app mượt hẳn.", "#flutter #congnghe #dart", true),
            ("Nhắc nhở thiết kế DB: unique index ghép cặp như `(UserId, RepoFullName)` hay `(ConversationId, UserId)` là chốt chặn cuối cùng chống lỗi user bấm đúp gửi 2 request cùng lúc.", "#oracle #sql #hethong", false),
            ("Tâm sự nghề dev: cách giúp mình lên level nhanh nhất hồi còn junior là xung phong nhận những con bug chập chờn khó chịu nhất, viết báo cáo rõ nguyên nhân rồi sửa dứt điểm.", "#tamsu #kinhnghiem #devviet", false),
            ("Vừa chặn truy cập trực tiếp vào tệp đính kèm chat `/attachments/chat/*` và ảnh bài viết riêng tư bằng middleware xác thực trước `UseStaticFiles`. Ai ngoài phòng chat gọi link trực tiếp ăn ngay 401/403!", "#security #baomat #dotnet", true),
            ("Trải nghiệm chuyển cả dự án từ SQL Server sang Oracle AI Database 26ai Free: phần hay nhất là thiết kế lại lock tranh chấp bằng `DBMS_LOCK` và kiểm thử song song bằng schema tạm cực nhanh.", "#oracle #dotnet #kinhnghiem", true),
            ("Góc hỏi kinh nghiệm đồ án: lúc demo trực tiếp trước hội đồng, mọi người thích mở song song 2 trình duyệt (Web MVC + Flutter App) chat realtime cho giám khảo thấy luôn không?", "#doan #devviet #flutter", true),
            ("Chia sẻ nhỏ về cách đặt tên commit theo chuẩn Conventional Commits (`feat:`, `fix:`, `refactor:`, `chore:`): cuối kỳ tổng hợp lịch sử thay đổi cho báo cáo nhàn hơn hẳn.", "#git #cleancode #doan", false),
            ("Mẹo giảm dung lượng repo và tăng tốc tìm kiếm: nhớ dọn sạch thư mục build tạm, ảnh upload mồ côi không còn tham chiếu trong DB và file test rác trước khi bàn giao dự án.", "#cleancode #devops #kinhnghiem", true),
            ("Hôm nay test thử màn hình Dark Mode cho toàn bộ trang Admin (Dashboard, Analytics, Users, Reported Posts): chỉnh lại màu badge pastel và tooltip giúp mắt dễ chịu hơn hẳn lúc làm đêm.", "#uiux #css #a11y", true),
            ("Một điểm tinh tế khi làm nút đổi mật khẩu: nhớ đếm số lần nhập sai mật khẩu hiện tại và kích hoạt lockout giống màn đăng nhập để chống kẻ xấu dò mật khẩu trên phiên bị bỏ quên.", "#security #baomat #backend", false),
            ("Kinh nghiệm tối ưu TopBar: giới hạn số thông báo tải trong dropdown chuông (ví dụ 50 mục mới nhất) và phân trang đầy đủ ở trang `/Notifications` giúp trang luôn nhẹ dù dùng cả năm.", "#performance #dotnet #uiux", false),
            ("Đọc lại log truy cập sau khi bật `Vary: Origin` cho toàn bộ ảnh tĩnh `/images/*`: hết hẳn lỗi Chrome dùng nhầm cache cross-origin giữa Web MVC và Flutter Web!", "#fixbug #flutter #baomat", false),
            ("Chia sẻ góc làm việc cuối tuần: một ly cà phê đen đá, tai nghe chống ồn và danh sách 10 test case E2E xanh mướt — cảm giác cực kỳ thư thái của dân kỹ thuật.", "#tamsu #devviet #testing", true),
            ("Mẹo khi xây dựng bảng Xếp hạng Bài viết phổ biến: nếu dữ liệu mẫu phân bố đều đều ai cũng 5-10 like thì nhìn rất giả; phân bố tự nhiên kiểu power-law (có vài bài viral 70-110 like) nhìn chân thực hơn hẳn.", "#data #doan #chiase", true),
            ("Tổng kết cuối tuần: 0 compiler warnings ở .NET 10, 0 analyzer issues ở Flutter, 0 console errors trên trình duyệt và 100% test xanh trên Oracle thật. Đáng công ngồi rà kỹ từng dòng!", "#testing #dotnet #flutter #devviet", true)
        };

        private static readonly string[] PrivateNoteTemplates =
        {
            "Ghi chú kiến trúc riêng (Sprint {0}): chỉ cân nhắc thêm Redis backplane cho SignalR khi chuyển từ 1 server lên nhiều node. Cần đo RAM trước khi chốt. #systemdesign #redis",
            "Checklist phát hành mobile (Sprint {0}): kiểm tra notification channel trên Android thật, deep link `minet://auth/callback` và ký keystore release. #flutter #hoctap",
            "Rút kinh nghiệm sprint {0}: tách PR lớn thành PR migration Oracle + PR service + PR giao diện để đồng đội review kỹ và nhanh hơn. #codereview #kinhnghiem",
            "Tự kiểm tra bảo mật (Sprint {0}): rà lại `dotnet user-secrets` trước khi lên staging và kiểm tra giới hạn tần suất gọi `/api/auth/forgot-password`. #baomat #security",
            "Ghi chú tối ưu query Oracle (Sprint {0}): chạy `EXPLAIN PLAN` cho `/api/search` khi dữ liệu vượt 1.200 bài viết để đánh giá độ phủ index. #oracle #toiuu",
            "Tài liệu ôn phỏng vấn hệ thống (Tuần {0}): consistent hashing, Raft, các mức cô lập giao dịch Oracle (MVCC) và kiểm soát nghẽn TCP. #phongvan #hethong",
            "Checklist dựng TURN server cho WebRTC (Tuần {0}): gia hạn chứng chỉ TLS cho coturn, cấu hình HMAC tạm thời và test gọi qua mạng 4G thực tế. #webrtc #devops",
            "Nhật ký thử nghiệm RAG với Ollama (Tuần {0}): so sánh chunk size 512 và 1024 với 15% overlap trên kho tài liệu kỹ thuật tiếng Việt. #ai #rag",
            "Danh sách dọn nợ kỹ thuật (Sprint {0}): kiểm tra lại toàn bộ hộp thoại xác nhận `<dialog>` và độ tương phản nút trên Dark Mode. #javascript #cleancode",
            "Bản nháp quy trình trực sự cố (Sprint {0}): bổ sung câu lệnh `sqlplus` kiểm tra session lock Oracle và cách lấy dump thread pool Kestrel khi gặp 503. #devops #oracle",
            "Ghi chú hiệu năng Flutter Web (Sprint {0}): đo dung lượng CanvasKit khi khởi động và theo dõi FPS khi cuộn danh sách dài. #flutter #toiuu",
            "Ghi chú học tập (Tuần {0}): so sánh cơ chế cân bằng lại consumer group của Kafka với quorum queue của RabbitMQ. #systemdesign #java",
            "Kế hoạch demo bảo vệ đồ án (Bản {0}): chuẩn bị sẵn kịch bản đăng nhập User + Admin, tạo post code, xem Story nhiều trang, chat 2 chiều Web <-> Flutter. #doan #kinhnghiem",
            "Theo dõi bảo mật media (Bản {0}): kiểm chứng lại 401/403 khi truy cập ẩn danh hoặc sai phòng chat vào `/attachments/chat/*` và `/images/posts/*`. #security #baomat",
            "Ghi chú database backup (Tuần {0}): thiết lập lịch export Data Pump định kỳ cho schema `MINET` trên Oracle 26ai Free. #oracle #devops",
            "Ý tưởng nâng cấp v2 (Nháp {0}): thêm bộ lọc bài viết theo khoảng thời gian và tìm kiếm nâng cao theo tác giả + ngôn ngữ. #product #chiase"
        };

        // 24 distinct Vietnamese IT DM scenarios (Oracle 26ai aligned)
        private static readonly (string T1, string T2, string T3, string T4)[] DmChatScenarios =
        {
            ("Ê bạn ơi, trên staging tự dưng thấy báo HTTP 500 ở `/api/feed` sau đợt merge vừa rồi, rảnh 5 phút ngó phụ mình với?",
             "Mình đang kéo log stack trace về xem đây. Hình như thiếu `.Include(p => p.RepoShare)` ở một chỗ map DTO rồi.",
             "Chuẩn luôn! Vào gọi nhanh một cuộc nói chi tiết chỗ `PostApiMapper` rồi đẩy hotfix nhé.",
             "Đã vá xong và thêm test hồi quy rồi, load lại feed mượt không còn 500 nữa. Cảm ơn nhiều nha!"),
            ("App Flutter Web của mình cứ bị lỗi 401 WebSocket khi trình duyệt đang đăng nhập sẵn bản Web MVC cùng cổng localhost.",
             "Đụng chuẩn Cookie với Bearer rồi! Kiểm tra lại xem `HubCookieOrBearer` có đang ưu tiên đọc `?access_token=` trước không.",
             "À quên đọc query token ở `/callHub`. Để mình gọi thử một cuộc qua SignalR kiểm tra kết nối lại luôn nhé.",
             "Kết nối lại xanh lè rồi, rớt mạng bật lại tự kéo đủ tin nhắn bị lỡ không sót dòng nào."),
            ("API `/api/notifications` vừa đo thử với bộ dữ liệu hơn 400 user mất gần 320ms, bạn rảnh không mình xem chung execution plan Oracle?",
             "Mình vừa chạy `DBMS_XPLAN.DISPLAY` — nó đang quét rộng bảng `Notifications` vì chưa tận dụng index `(UserId, IsRead, DateCreated)`.",
             "Vậy để tối ưu lại câu truy vấn kèm giới hạn Top 50 cho dropdown rồi benchmark lại xem p95 tụt còn bao nhiêu.",
             "Ngon rồi! p95 từ 320ms tụt thẳng xuống dưới 40ms luôn. Mình đẩy PR ngay đây."),
            ("Hệ thống vừa báo lỗi cạnh tranh khi 2 máy gọi `/api/devices/register` trùng đúng 1 mili-giây trên Oracle.",
             "Kiểm tra lại xem luồng đó có khóa `DBMS_LOCK.REQUEST` theo hash token trước khi chạy `MERGE INTO` bảng fence chưa.",
             "Gọi nhanh 5 phút để thống nhất dùng `ReadCommitted` kèm khóa tường minh tránh `ORA-08177` nhé.",
             "Vừa bắn thử 50 luồng đăng ký đồng thời, 0 lỗi tranh chấp và các request cũ bị chặn 409 chuẩn chỉnh."),
            ("Theo bạn `/api/conversations/{id}/messages` nên giữ phân trang `skip/take` hay dùng cursor `beforeId`/`afterId`?",
             "Chắc chắn dùng cursor `beforeId`/`afterId` chứ, dùng `skip/take` đang lướt mà có tin nhắn mới tới là bị nhảy trùng dòng ngay.",
             "Hợp lý! Gọi âm thanh nhanh chốt hợp đồng `throughId` để bên Flutter đồng bộ lúc mất kết nối nhé.",
             "Chốt xong xuôi, mình đã cập nhật `ChatRepository` và chạy pass hết bộ test rồi."),
            ("Trang Explore bị GitHub chặn rate-limit nữa rồi, hay `GitHubService` đang cache nhầm cả response 429?",
             "Mình kiểm tra rồi, nó chỉ cache HTTP 200 thôi, lỗi do lúc cache vừa hết hạn có nhiều người bấm cùng lúc nên bắn nhiều request ra ngoài.",
             "Để mình thêm cơ chế chống gọi trùng theo từng bộ lọc để chỉ cho 1 request đi gọi GitHub thôi.",
             "Test bắn 20 request song song mà chỉ có đúng 1 lượt gọi ra GitHub API. Ngon lành!"),
            ("Build bản Flutter Web release bị cảnh báo `BuildContext` across async gaps ở màn hình `CreateStorySheet`.",
             "Thêm dòng `if (!mounted) return;` ngay sau lệnh `await` upload ảnh, rồi chạy `dart analyze` kiểm tra lại nhé.",
             "Hết cảnh báo rồi! Tiện gọi video nhanh mình demo luôn Story Viewer vuốt ngang mới làm.",
             "Story Viewer mượt thật sự, bộ `flutter test` 309 bài cũng xanh toàn bộ rồi!"),
            ("Báo lỗi nhẹ: màn hình Settings trên điện thoại 390px bị tràn ngang tầm 24px với cái số đếm chuông thông báo đè lên icon.",
             "Mình đang soi CSS đây — file `tailwind.css` biên dịch sẵn không có mấy class như `min-w-[18px]` nên badge bị lệch.",
             "Gọi nhanh xem qua bản sửa trong `site.css` cả Light Mode lẫn Dark Mode trước khi mình commit nhé.",
             "Cả giao diện sáng, tối và màn hình 390px đều gọn gàng, hết sạch tràn ngang rồi."),
            ("Docker build trên staging tốn gần 8 phút vì mỗi lần sửa 1 dòng code là `dotnet restore` chạy lại từ đầu.",
             "Tách bước copy `MiNet.sln` và các file `.csproj` lên trước để `dotnet restore`, rồi mới `COPY . .` ở dưới.",
             "À với trên Kubernetes mình trỏ readiness probe vào `/health/ready` thay vì `/health/live` đúng không?",
             "Đúng rồi! Readiness kiểm tra kết nối Oracle còn liveness giữ thật nhẹ. Giờ build còn chưa tới 2 phút."),
            ("Test E2E Playwright trên CI thỉnh thoảng rụng, có vẻ nó bấm nút Gửi trước khi SignalR kịp join vào phòng chat.",
             "Bỏ mấy chỗ `sleep` cứng đi, đổi sang chờ đúng trạng thái kết nối xanh hoặc response `/chatHub/negotiate` 200.",
             "Chuẩn bài. Vào gọi nhanh mình chia sẻ màn hình xem file trace zip của lần chạy lỗi hôm qua nhé.",
             "Chạy lặp lại 10 lần liên tiếp không rụng phát nào nữa. Merge PR ổn định test thôi!"),
            ("Bạn review giúp mình PR bổ sung `PrivateMediaAccessMiddleware` và kiểm tra magic bytes lúc upload ảnh nhé.",
             "Đã xem qua middleware — ổn áp rồi, nhớ xử lý cả `OPTIONS 204` CORS và `?access_token=` cho Flutter Web nữa nhé.",
             "May bạn nhắc! Gọi nhanh trao đổi thêm mấy case bài viết riêng tư và tệp chat chưa gắn tin nhắn cho chắc ăn.",
             "Đã approve và merge! Bộ test bảo mật với upload ảnh giả và truy cập trái phép đều pass sạch."),
            ("Sẵn sàng test gọi audio/video WebRTC 1:1 giữa trình duyệt Web MVC với Flutter Web chưa bạn?",
             "Sẵn sàng rồi! Hai bên đã đăng nhập và lấy cấu hình STUN từ `/api/calls/ice-servers` xong hết.",
             "Mình bấm gọi sang đây — nhớ kiểm tra tắt mic, tắt cam với xem đèn camera có tắt hẳn lúc cúp máy không nhé.",
             "Âm thanh với hình ảnh thông suốt, tắt máy xong thấy hiện ngay thẻ `CallLog` trong khung chat luôn!"),
            ("Mình vừa gắn thử Ollama `qwen2.5-coder` local để đánh giá tìm kiếm tài liệu — Recall@5 mới đạt khoảng 69%.",
             "Thử tìm kiếm kết hợp đi: trộn điểm từ khóa BM25 với điểm vector bằng Reciprocal Rank Fusion.",
             "Rảnh 10 phút gọi trao đổi chỉnh thử kích thước cắt đoạn văn bản (chunk) và đo lại p95 nhé?",
             "Kết hợp RRF kéo Recall@5 vọt lên 88% mà chạy máy cá nhân p95 có 1.4 giây. Quá đỉnh!"),
            ("Service relay webhook viết bằng Rust bị khựng lúc lên 5.000 req/s, nghi do giữ khóa `Mutex` qua đoạn `.await`.",
             "Đổi registry dùng chung sang channel `tokio::sync::mpsc` có giới hạn kích thước rồi xử lý tuần tự ở task riêng đi.",
             "Gọi nhanh cặp đôi debug phần dung lượng channel và áp lực ngược (backpressure) nhé.",
             "Thông lượng tăng gấp đôi mà RAM đứng im luôn, trình biên dịch Rust cũng 0 cảnh báo!"),
            ("Mình viết xong báo cáo postmortem sự cố khóa bảng migration hôm qua rồi, bạn đọc qua phần hành động khắc phục giúp mình.",
             "Đọc kỹ rồi, phân tích nguyên nhân gốc rất rõ ràng. Nên thêm bước kiểm tra trên CI cảnh báo câu lệnh `ALTER TABLE` gây khóa ghi.",
             "Nhất trí! Gọi nhanh chốt người phụ trách 3 ticket khắc phục trước giờ họp standup nhé.",
             "Đã gắn hết ticket lên bảng sprint và cập nhật tài liệu vận hành. Phối hợp quá ăn ý!"),
            ("Bạn ơi, mình vừa chạy thử `DigestService` với 400 user trên Oracle, sợ sau này vượt 1.000 user bị dính `ORA-01795` ở `IN (...)`.",
             "Chuẩn lo xa đấy! Chia `recipients.Chunk(500)` cho câu query `UserLanguages` là an toàn dù tăng lên 50.000 user.",
             "Để mình kiểm tra luôn cả `PostsService.GetRepoShareCountsAsync` và `AdminService.DeleteUserAsync` nhé.",
             "Sửa gọn cả 3 chỗ rồi, bộ 223 Oracle tests chạy xanh lè trong hơn 1 phút!"),
            ("Sao ảnh bài viết cũ mở trên Flutter Web bị lỗi CORS dù Web MVC vẫn hiện bình thường vậy nhỉ?",
             "Bệnh kinh điển của thiếu `Vary: Origin`! Trình duyệt cache phản hồi từ Web MVC không có header CORS rồi dùng lại cho Flutter Web.",
             "À hiểu rồi! Thêm `Vary: Origin` luôn luôn cho `/images/*` kể cả khi request không gửi `Origin`.",
             "Sửa 2 dòng xong Hard Reload lại phát toàn bộ ảnh bài viết lẫn avatar hiện sắc nét không một lỗi 404 hay CORS nào!"),
            ("Hôm nay test luồng Admin khóa tài khoản user đang đăng nhập trên Flutter, thấy mất tầm vài giây mới bị đá ra hay sao?",
             "Không đâu, JWT `OnTokenValidated` kiểm tra `IsLockedOutAsync` và `SecurityStamp` ngay lập tức, đồng thời `AdminService` ngắt luôn kết nối SignalR.",
             "Nghe chắc chắn quá! Để mình gọi nhanh test thử kịch bản Admin lock xong bên Flutter bấm gửi tin xem có bị chặn 401 ngay không.",
             "Bị chặn ngay lập tức ở request kế tiếp và tự chuyển về màn hình đăng nhập sạch sẽ. Tuyệt vời!"),
            ("Mình thấy bảng Top 10 Popular Posts ở trang Admin Analytics bị hơi chật cột Likes khi bài viết dài nhiều chữ.",
             "Đặt `max-width: 240px` + `truncate` cho cột Content và `shrink-0` cho avatar là các cột số liệu phía sau thẳng tắp ngay.",
             "Tiện sửa luôn độ tương phản của các badge màu pastel trên trang Admin khi bật Dark Mode nhé.",
             "Nhìn giao diện Admin sáng tối giờ đều chuyên nghiệp như sản phẩm thật luôn!"),
            ("Có cách nào kiểm tra toàn bộ file ảnh trong `wwwroot` xem có file upload test rác nào không còn nằm trong DB không?",
             "Quá dễ, query danh sách `ImageUrl`/`ProfilePictureUrl`/`FileUrl` từ Oracle rồi đối chiếu với thư mục đĩa, file nào mồ côi thì dọn sạch.",
             "Mình mới quét thử thấy dư gần 20 file GUID test cũ với gần 5GB thư mục tạm, dọn xong ổ đĩa nhẹ hẳn.",
             "Gọn gàng sạch sẽ hẳn, nhìn cấu trúc dự án giờ ưng con mắt ghê!"),
            ("Mình định tạo thêm dữ liệu mẫu gấp 4 lần mà sợ các bài post với bình luận nhìn bị lặp y chang nhau quá.",
             "Đừng lặp y nguyên template — kết hợp kho repo GitHub thật (avatar org thật), ảnh chụp riêng biệt không trùng SHA-256 và phân bố like kiểu power-law đi.",
             "Ý hay đó! Cho thêm cả bài đã sửa (`Edited`), story nhiều ảnh cùng tác giả và ảnh/tài liệu đính kèm trong chat nữa.",
             "Nhìn trang Feed, Stories, Chat và Admin Analytics giờ tự nhiên như một cộng đồng IT hoạt động thật sự luôn!"),
            ("Bạn có dùng `dotnet user-secrets` để lưu chuỗi kết nối Oracle và `Jwt:Key` không, hay để trong `appsettings.Development.json`?",
             "Mình lưu toàn bộ secret trong `dotnet user-secrets` và tuyệt đối không commit mật khẩu thật vào `appsettings.json`.",
             "Mình còn thêm chốt chặn lúc khởi động ở `Program.cs`: nếu phát hiện chuỗi `(localdb)` cũ sẽ báo lỗi rõ ràng hướng dẫn cấu hình Oracle ngay.",
             "Quá chuẩn chỉnh, người mới kéo repo về chạy là biết ngay cần cấu hình gì, không bị lỗi khó hiểu!"),
            ("Tối nay bạn có rảnh chạy tổng duyệt demo Web + Flutter App trước buổi chấm đồ án không?",
             "Rảnh luôn! Tụi mình đi qua đủ hết: Đăng nhập, Feed, Filter ngôn ngữ, Stories, Explore GitHub, Chat 2 chiều, Gọi Call, Settings và Admin.",
             "Nhớ kiểm tra cả tài khoản mặc định `user@gmail.com` xem có đủ bạn bè, tin nhắn, thông báo và story sẵn chưa nhé.",
             "Đầy đủ hết từ A tới Z rồi, test trên cả desktop 1280px lẫn mobile 390px đều 0 lỗi console!"),
            ("Nghe nói bản Flutter Web có tính năng zoom ảnh bài viết toàn màn hình và tô màu cú pháp code block đúng không?",
             "Đúng rồi, dùng `CodeSyntaxHighlighter` tự viết siêu nhẹ cho hơn 12 ngôn ngữ lập trình và `InteractiveViewer` để phóng to ảnh.",
             "Để mình mở Flutter Web bấm thử bài có đoạn code C# và Rust xem hiển thị ở Dark Mode có rõ nét không.",
             "Tô màu cú pháp sắc nét, bấm vào `#hashtag` chuyển thẳng qua màn Search lọc đúng bài viết luôn. Quá mượt!")
        };

        private static readonly string[] ExtraDmFollowUps =
        {
            "À tiện thể bạn check giúp mình xem log Oracle có cảnh báo query chậm nào không nhé.",
            "Mình vừa đẩy thêm 2 bài test tự động để khóa chặt case này khỏi bị tái phát.",
            "Cảm ơn bạn nhiều nha, lát xong việc mình mời cà phê sữa đá!",
            "Oke bạn, để mình cập nhật luôn vào tài liệu kiến trúc cho cả nhóm nắm chung.",
            "Xong bước này là coi như tiến độ sprint tuần này vượt kế hoạch luôn rồi!",
            "Có gì phát sinh thêm cứ ping thẳng trên MiNet Chat nhé, mình bật thông báo suốt."
        };

        public static async Task SeedBulkUsersDatasetAsync(
            AppDbContext db,
            UserManager<User> userManager,
            RoleManager<IdentityRole<int>> roleManager)
        {
            await DbInitializer.SeedUsersAndRolesAsync(userManager, roleManager, includeDemoUsers: true);

            var rng = new Random(20261220);
            var now = DateTime.Now;

            // 0. Enrich primary default demo account (user@gmail.com) so examiners logging in immediately see a rich profile
            var primaryUser = await userManager.FindByEmailAsync("user@gmail.com");
            if (primaryUser != null)
            {
                bool changed = false;
                if (primaryUser.Name == "User" || string.IsNullOrWhiteSpace(primaryUser.Name))
                {
                    primaryUser.Name = "Minh Tuan Tran";
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(primaryUser.Bio))
                {
                    primaryUser.Bio = "Full-Stack .NET 10, Oracle 26ai & Flutter Engineer — xây dựng MiNet cộng đồng lập trình viên Việt Nam.";
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(primaryUser.ProfilePictureUrl) ||
                    primaryUser.ProfilePictureUrl == "/images/avatar/user.png")
                {
                    primaryUser.ProfilePictureUrl = "/images/profilePictures/dev-avatar-000.jpg";
                    changed = true;
                }
                if (string.IsNullOrWhiteSpace(primaryUser.GitHubLogin))
                {
                    primaryUser.GitHubLogin = "tuan-tran-dev";
                    primaryUser.GitHubId = 199001;
                    primaryUser.GitHubSyncedAt = now.AddHours(-2);
                    changed = true;
                }
                if (!primaryUser.DateCreated.HasValue || primaryUser.DateCreated.Value > now.AddDays(-140))
                {
                    primaryUser.DateCreated = now.AddDays(-155);
                    changed = true;
                }
                if (changed)
                    await userManager.UpdateAsync(primaryUser);

                await SyncFullNameClaimAsync(userManager, primaryUser);
            }

            // 1. Ensure user1@gmail.com .. user400@gmail.com exist, active, unique names/bios/avatars, 6-month growth curve
            var bulkUsers = new List<User>(BulkUserCount);
            var usedDisplayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (primaryUser != null && !string.IsNullOrWhiteSpace(primaryUser.Name))
                usedDisplayNames.Add(primaryUser.Name);

            for (int i = 1; i <= BulkUserCount; i++)
            {
                var email = $"user{i}@gmail.com";
                var user = await userManager.FindByEmailAsync(email);
                var displayName = BuildUniqueDeveloperName(i, usedDisplayNames);
                var bio = BuildUniqueDeveloperBio(i);
                var uniqueAvatar = $"/images/profilePictures/dev-avatar-{i:D3}.jpg";
                var gitHubLogin = $"minet-dev-{i:D3}";
                var registeredAt = SampleRegistrationDate(i, BulkUserCount, now, rng);

                if (user == null)
                {
                    user = new User
                    {
                        UserName = $"user{i}",
                        Email = email,
                        Name = displayName,
                        Bio = bio,
                        ProfilePictureUrl = uniqueAvatar,
                        GitHubLogin = gitHubLogin,
                        GitHubId = 200000 + i,
                        GitHubSyncedAt = now.AddHours(-rng.Next(1, 240)),
                        EmailConfirmed = true,
                        IsDeleted = false,
                        DateCreated = registeredAt
                    };

                    var created = await userManager.CreateAsync(user, BulkSeedPassword);
                    if (!created.Succeeded)
                    {
                        var errors = string.Join("; ", created.Errors.Select(e => e.Description));
                        throw new InvalidOperationException($"Failed to create {email}: {errors}");
                    }
                }
                else
                {
                    bool changed = false;
                    if (user.IsDeleted) { user.IsDeleted = false; changed = true; }
                    if (!user.EmailConfirmed) { user.EmailConfirmed = true; changed = true; }
                    if (user.LockoutEnd != null) { user.LockoutEnd = null; user.AccessFailedCount = 0; changed = true; }

                    if (string.IsNullOrWhiteSpace(user.Name) || user.Name.Contains('@') || user.Name.Contains(" #"))
                    {
                        user.Name = displayName;
                        changed = true;
                    }
                    if (string.IsNullOrWhiteSpace(user.Bio) || user.Bio.Contains("SQL Server", StringComparison.OrdinalIgnoreCase))
                    {
                        user.Bio = bio;
                        changed = true;
                    }
                    if (string.IsNullOrWhiteSpace(user.ProfilePictureUrl) ||
                        user.ProfilePictureUrl == "/images/avatar/user.png" ||
                        user.ProfilePictureUrl.Contains("dev-avatar-", StringComparison.Ordinal))
                    {
                        if (!string.Equals(user.ProfilePictureUrl, uniqueAvatar, StringComparison.Ordinal))
                        {
                            user.ProfilePictureUrl = uniqueAvatar;
                            changed = true;
                        }
                    }
                    if (string.IsNullOrWhiteSpace(user.GitHubLogin))
                    {
                        user.GitHubLogin = gitHubLogin;
                        user.GitHubId = 200000 + i;
                        user.GitHubSyncedAt = now.AddHours(-rng.Next(1, 240));
                        changed = true;
                    }
                    if (!user.DateCreated.HasValue)
                    {
                        user.DateCreated = registeredAt;
                        changed = true;
                    }

                    if (changed)
                    {
                        var updated = await userManager.UpdateAsync(user);
                        if (!updated.Succeeded)
                            throw new InvalidOperationException($"Failed to update {email}.");
                    }

                    if (!await userManager.CheckPasswordAsync(user, BulkSeedPassword))
                    {
                        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
                        var resetResult = await userManager.ResetPasswordAsync(user, resetToken, BulkSeedPassword);
                        if (!resetResult.Succeeded)
                            throw new InvalidOperationException($"Failed to sync password for {email}.");
                    }
                }

                if (!await userManager.IsInRoleAsync(user, AppRoles.User))
                    await userManager.AddToRoleAsync(user, AppRoles.User);

                await SyncFullNameClaimAsync(userManager, user);
                bulkUsers.Add(user);
            }

            // 1b. Seed 2 realistic locked moderation accounts + 2 soft-deleted accounts so Admin Users filters (Active/Locked/Deleted) all have real data
            await EnsureModerationSampleUsersAsync(userManager, now);

            // Include primaryUser + bulkUsers as active community members
            var allCommunityUsers = new List<User>(BulkUserCount + 1);
            if (primaryUser != null)
                allCommunityUsers.Add(primaryUser);
            allCommunityUsers.AddRange(bulkUsers);
            var communityUserCount = allCommunityUsers.Count;

            // 2. Ensure UserLanguages (2 to 4 languages per user)
            var allUserIds = allCommunityUsers.Select(u => u.Id).ToList();
            var existingLangPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var chunk in allUserIds.Chunk(500))
            {
                var batch = chunk.ToList();
                var rows = await db.UserLanguages.AsNoTracking()
                    .Where(ul => batch.Contains(ul.UserId))
                    .Select(ul => new { ul.UserId, ul.Language })
                    .ToListAsync();
                foreach (var r in rows)
                    existingLangPairs.Add($"{r.UserId}:{r.Language}");
            }

            for (int idx = 0; idx < communityUserCount; idx++)
            {
                var u = allCommunityUsers[idx];
                var langs = idx == 0 && primaryUser != null
                    ? new[] { "C#", "Dart", "TypeScript", "SQL" }
                    : BulkDatasetCatalog.LanguageSets[idx % BulkDatasetCatalog.LanguageSets.Length];
                for (int l = 0; l < langs.Length; l++)
                {
                    if (existingLangPairs.Add($"{u.Id}:{langs[l]}"))
                    {
                        db.UserLanguages.Add(new UserLanguage
                        {
                            UserId = u.Id,
                            Language = langs[l],
                            RepoCount = Math.Max(1, 14 - l * 3 + rng.Next(0, 7))
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // Idempotency guard for bulk social/chat/call content
            if (await db.Conversations.AnyAsync(c => c.IsGroup && c.Title == BulkMarkerGroupTitle))
                return;

            // 3. Seed ~1,220+ natural, non-repetitive Posts (Code, RepoShare, Discussion/Photo, Private, Edited, Soft-Deleted)
            var publicPostsByUser = new List<Post>[communityUserCount];
            var allPublicPosts = new List<Post>(1250);
            var pendingRepoShares = new List<(Post Post, BulkDatasetCatalog.RealRepoSeed Repo)>(360);
            var usedPostBodies = new HashSet<string>(StringComparer.Ordinal);

            int nextPostImageIdx = 1;
            const int maxUniquePostImages = 180;
            var repos = BulkDatasetCatalog.RealGitHubRepos;

            for (int idx = 0; idx < communityUserCount; idx++)
            {
                var user = allCommunityUsers[idx];
                var isPrimary = primaryUser != null && user.Id == primaryUser.Id;
                publicPostsByUser[idx] = new List<Post>(6);

                // Post A: Code snippet / engineering deep-dive (every user gets 1; primaryUser gets 2)
                int codeCount = isPrimary ? 2 : 1;
                for (int cIdx = 0; cIdx < codeCount; cIdx++)
                {
                    var tpl = CodePostTemplates[(idx * 7 + cIdx * 13 + rng.Next(0, 5)) % CodePostTemplates.Length];
                    var prefix = BulkDatasetCatalog.PostContextPrefixes[(idx + cIdx * 3 + rng.Next(0, 4)) % BulkDatasetCatalog.PostContextPrefixes.Length];
                    var closer = BulkDatasetCatalog.PostNaturalClosers[(idx * 5 + cIdx + rng.Next(0, 5)) % BulkDatasetCatalog.PostNaturalClosers.Length];
                    int hiMetric = rng.Next(260, 980);
                    int loMetric = rng.Next(28, 125);
                    var lead = string.Format(tpl.Lead, hiMetric, loMetric);
                    var content = EnsureUniqueContent($"{prefix}{lead} {tpl.Tags}\n```{tpl.LangTag}\n{tpl.Code}\n```{closer}", usedPostBodies, idx, cIdx, rng);

                    var createdA = SamplePostDate(isPrimary ? 2 : idx, communityUserCount, now, rng);
                    bool isEdited = isPrimary ? cIdx == 1 : rng.Next(0, 100) < 18;
                    var updatedA = isEdited ? createdA.AddMinutes(rng.Next(6, 130)) : createdA;
                    if (updatedA > now) updatedA = now.AddMinutes(-rng.Next(1, 10));

                    string? imgA = null;
                    if (nextPostImageIdx <= maxUniquePostImages && (isPrimary && cIdx == 0 || (!isPrimary && idx % 6 == 0)))
                        imgA = $"/images/posts/dev-post-{nextPostImageIdx++:D3}.jpg";

                    var postA = new Post
                    {
                        UserId = user.Id,
                        Content = content,
                        ImageUrl = imgA,
                        Language = PostLanguage.Normalize(tpl.LangTag),
                        IsPrivate = false,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdA,
                        DateUpdate = updatedA
                    };
                    db.Posts.Add(postA);
                    publicPostsByUser[idx].Add(postA);
                    allPublicPosts.Add(postA);
                }

                // Post B: GitHub RepoShare (~78% of users -> ~320+ real RepoShares across 178 real repos with real owner avatars)
                if (isPrimary || idx % 5 != 4 || rng.Next(0, 5) == 0)
                {
                    var repo = repos[(idx * 11 + rng.Next(0, 7)) % repos.Length];
                    var shareTpl = BulkDatasetCatalog.RepoShareAngles[(idx * 3 + rng.Next(0, BulkDatasetCatalog.RepoShareAngles.Length)) % BulkDatasetCatalog.RepoShareAngles.Length];
                    var normalizedRepoLang = PostLanguage.Normalize(repo.Language) ?? "laptrinh";
                    var closer = BulkDatasetCatalog.PostNaturalClosers[rng.Next(0, BulkDatasetCatalog.PostNaturalClosers.Length)];
                    var rawShare = $"{string.Format(shareTpl.Angle, repo.FullName)} ({repo.Stars:N0}★ · {repo.Language}) {shareTpl.ExtraTags} #{normalizedRepoLang}{closer}";
                    var contentB = EnsureUniqueContent(rawShare, usedPostBodies, idx, 20, rng);

                    var createdB = SamplePostDate(isPrimary ? 5 : idx, communityUserCount, now, rng);
                    bool isEditedB = rng.Next(0, 100) < 14;
                    var updatedB = isEditedB ? createdB.AddMinutes(rng.Next(8, 95)) : createdB;
                    if (updatedB > now) updatedB = now.AddMinutes(-rng.Next(2, 15));

                    var postB = new Post
                    {
                        UserId = user.Id,
                        Content = contentB,
                        Language = PostLanguage.Normalize(repo.Language),
                        IsPrivate = false,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdB,
                        DateUpdate = updatedB
                    };
                    db.Posts.Add(postB);
                    publicPostsByUser[idx].Add(postB);
                    allPublicPosts.Add(postB);
                    pendingRepoShares.Add((postB, repo));
                }

                // Post C: Vietnamese IT discussion / Q&A / devlog / photo post (~86% of users -> ~355+ posts)
                if (isPrimary || idx % 7 != 6)
                {
                    var disc = PublicDiscussionTemplates[(idx * 5 + rng.Next(0, 9)) % PublicDiscussionTemplates.Length];
                    var prefix = BulkDatasetCatalog.PostContextPrefixes[(idx * 3 + rng.Next(0, 5)) % BulkDatasetCatalog.PostContextPrefixes.Length];
                    var closer = BulkDatasetCatalog.PostNaturalClosers[(idx + rng.Next(0, 6)) % BulkDatasetCatalog.PostNaturalClosers.Length];
                    var contentC = EnsureUniqueContent($"{prefix}{disc.Content} {disc.Tags}{closer}", usedPostBodies, idx, 40, rng);

                    var createdC = SamplePostDate(isPrimary ? 10 : idx, communityUserCount, now, rng);
                    bool isEditedC = rng.Next(0, 100) < 16;
                    var updatedC = isEditedC ? createdC.AddMinutes(rng.Next(5, 110)) : createdC;
                    if (updatedC > now) updatedC = now.AddMinutes(-rng.Next(1, 20));

                    string? imgC = null;
                    if (nextPostImageIdx <= maxUniquePostImages && (isPrimary || disc.CanAttachImage || idx % 3 == 1))
                        imgC = $"/images/posts/dev-post-{nextPostImageIdx++:D3}.jpg";

                    var postC = new Post
                    {
                        UserId = user.Id,
                        Content = contentC,
                        ImageUrl = imgC,
                        Language = null,
                        IsPrivate = false,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdC,
                        DateUpdate = updatedC
                    };
                    db.Posts.Add(postC);
                    publicPostsByUser[idx].Add(postC);
                    allPublicPosts.Add(postC);
                }

                // Post D: Private engineering notes (~28% of users -> ~115 private posts)
                if (isPrimary || idx % 4 == 1 || rng.Next(0, 10) == 0)
                {
                    var noteTpl = PrivateNoteTemplates[(idx + rng.Next(0, PrivateNoteTemplates.Length)) % PrivateNoteTemplates.Length];
                    var sprintNo = rng.Next(12, 48);
                    var createdD = SamplePostDate(idx, communityUserCount, now, rng);
                    db.Posts.Add(new Post
                    {
                        UserId = user.Id,
                        Content = string.Format(noteTpl, sprintNo),
                        ImageUrl = null,
                        Language = null,
                        IsPrivate = true,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdD,
                        DateUpdate = createdD
                    });
                }

                // Soft-deleted legacy posts (~12 across community to exercise soft-delete filtering)
                if (!isPrimary && idx % 33 == 15)
                {
                    var createdDel = now.AddDays(-rng.Next(15, 90));
                    db.Posts.Add(new Post
                    {
                        UserId = user.Id,
                        Content = $"Bản nháp bài viết cũ đã gỡ bỏ (phiên bản #{idx}). #draft",
                        ImageUrl = null,
                        Language = null,
                        IsPrivate = false,
                        IsDeleted = true,
                        NrOfReports = 0,
                        DateCreated = createdDel,
                        DateUpdate = createdDel
                    });
                }
            }
            await db.SaveChangesAsync();

            // 4. Attach PostRepoShares with REAL GitHub owner avatars
            foreach (var (post, repo) in pendingRepoShares)
            {
                db.PostRepoShares.Add(new PostRepoShare
                {
                    PostId = post.Id,
                    RepoFullName = repo.FullName,
                    RepoHtmlUrl = $"https://github.com/{repo.FullName}",
                    OwnerAvatarUrl = repo.OwnerAvatarUrl,
                    Description = repo.Description,
                    Language = repo.Language,
                    Stars = repo.Stars,
                    Forks = repo.Forks,
                    DateCreated = post.DateCreated
                });
            }
            await db.SaveChangesAsync();

            // 5. Controlled Reports (22 posts with 1..4 reports visible across 3 Admin pages + 4 posts with 5 reports auto-hidden -> ~72 reports)
            var reportedPostIds = new HashSet<int>();
            var reportCandidates = allPublicPosts
                .Where(p => primaryUser == null || p.UserId != primaryUser.Id)
                .ToList();

            int reportsSeededPosts = 0;
            for (int r = 0; r < reportCandidates.Count && reportsSeededPosts < 26; r++)
            {
                var candidate = reportCandidates[(r * 37 + 11) % reportCandidates.Count];
                if (!reportedPostIds.Add(candidate.Id))
                    continue;
                // Avoid reporting anyone's very first post
                if (publicPostsByUser.Any(list => list.Count > 0 && list[0].Id == candidate.Id))
                    continue;

                int reportCount = reportsSeededPosts < 22
                    ? (reportsSeededPosts % 4 == 0 ? 4 : (reportsSeededPosts % 3) + 1)
                    : 5;

                var reportersUsed = new HashSet<int> { candidate.UserId };
                int added = 0;
                for (int attempt = 0; attempt < 30 && added < reportCount; attempt++)
                {
                    var reporter = bulkUsers[(reportsSeededPosts * 13 + attempt * 7 + 5) % BulkUserCount];
                    if (reportersUsed.Add(reporter.Id))
                    {
                        db.Reports.Add(new Report
                        {
                            PostId = candidate.Id,
                            UserId = reporter.Id,
                            DateCreated = now.AddMinutes(-(reportsSeededPosts * 23 + added * 9 + 15))
                        });
                        added++;
                    }
                }
                candidate.NrOfReports = added;
                reportsSeededPosts++;
            }
            await db.SaveChangesAsync();

            // 6. Recompute exact Hashtag counts from all visible public posts (!IsDeleted && !IsPrivate && NrOfReports < 5)
            var hashtagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var post in allPublicPosts)
            {
                if (!post.IsDeleted && !post.IsPrivate && post.NrOfReports < 5)
                    AccumulateHashtags(post.Content, hashtagCounts);
            }
            var existingHashtags = await db.Hashtags.ToDictionaryAsync(h => h.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in hashtagCounts)
            {
                if (existingHashtags.TryGetValue(kv.Key, out var existing))
                {
                    existing.Count = kv.Value;
                    existing.DateUpdate = now;
                }
                else
                {
                    db.Hashtags.Add(new Hashtag
                    {
                        Name = kv.Key,
                        Count = kv.Value,
                        DateCreated = now,
                        DateUpdate = now
                    });
                }
            }
            await db.SaveChangesAsync();

            // 7. Natural Power-Law Likes (~6,400+), Correlated Varied Comments (~2,200+), Favorites (~920+), RepoBookmarks (~1,150+)
            var visiblePublicPosts = allPublicPosts.Where(p => p.NrOfReports < 5).ToList();
            var likeKeys = new HashSet<long>();
            var favKeys = new HashSet<long>();

            // Assign a realistic popularity tier to each post (Zipf / power-law)
            var prevAutoDetect = db.ChangeTracker.AutoDetectChangesEnabled;
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            try
            {
                int postOrdinal = 0;
                foreach (var post in visiblePublicPosts)
                {
                    postOrdinal++;
                    int roll = rng.Next(0, 1000);
                    int likeTarget;
                    int commentTarget;

                    if (roll < 26) // ~2.6% viral posts (top 25-30 posts -> realistic Top 10 Analytics!)
                    {
                        likeTarget = rng.Next(42, 114);
                        commentTarget = rng.Next(7, 16);
                    }
                    else if (roll < 120) // ~9.4% popular posts
                    {
                        likeTarget = rng.Next(18, 39);
                        commentTarget = rng.Next(3, 8);
                    }
                    else if (roll < 365) // ~24.5% solid engagement
                    {
                        likeTarget = rng.Next(8, 17);
                        commentTarget = rng.Next(2, 5);
                    }
                    else if (roll < 810) // ~44.5% typical posts
                    {
                        likeTarget = rng.Next(2, 8);
                        commentTarget = rng.Next(1, 3);
                    }
                    else // ~19% quiet posts
                    {
                        likeTarget = rng.Next(0, 3);
                        commentTarget = rng.Next(0, 2);
                    }

                    // Ensure primaryUser's own posts look lively
                    if (primaryUser != null && post.UserId == primaryUser.Id)
                    {
                        likeTarget = Math.Max(likeTarget, rng.Next(16, 48));
                        commentTarget = Math.Max(commentTarget, rng.Next(3, 8));
                    }

                    int addedLikes = 0;
                    int maxAttempts = likeTarget * 3 + 5;
                    for (int attempt = 0; attempt < maxAttempts && addedLikes < likeTarget; attempt++)
                    {
                        var liker = allCommunityUsers[rng.Next(0, communityUserCount)];
                        long lk = ((long)post.Id << 24) | (uint)liker.Id;
                        if (liker.Id != post.UserId && likeKeys.Add(lk))
                        {
                            db.Likes.Add(new Like { PostId = post.Id, UserId = liker.Id });
                            addedLikes++;
                        }
                    }

                    var usedCommentIndices = new HashSet<int>();
                    for (int c = 0; c < commentTarget; c++)
                    {
                        var commenter = allCommunityUsers[rng.Next(0, communityUserCount)];
                        if (commenter.Id == post.UserId) continue;

                        int cmIdx = rng.Next(0, BulkDatasetCatalog.TechnicalComments.Length);
                        if (!usedCommentIndices.Add(cmIdx))
                            cmIdx = (cmIdx + c + 1) % BulkDatasetCatalog.TechnicalComments.Length;

                        var leadIn = (c % 2 == 0)
                            ? BulkDatasetCatalog.CommentLeadIns[rng.Next(0, BulkDatasetCatalog.CommentLeadIns.Length)]
                            : string.Empty;
                        var commentTime = post.DateCreated.AddMinutes(rng.Next(6, 720));
                        if (commentTime > now) commentTime = now.AddMinutes(-rng.Next(1, 45));

                        db.Comments.Add(new Comment
                        {
                            PostId = post.Id,
                            UserId = commenter.Id,
                            Content = $"{leadIn}{BulkDatasetCatalog.TechnicalComments[cmIdx]}",
                            DateCreated = commentTime,
                            DateUpdated = commentTime
                        });
                    }
                }
            }
            finally
            {
                db.ChangeTracker.AutoDetectChangesEnabled = prevAutoDetect;
            }
            await db.SaveChangesAsync();

            // Favorites (~920+) & RepoBookmarks (~1,150+ with REAL GitHub owner avatars)
            var existingBookmarks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var chunk in allUserIds.Chunk(500))
            {
                var batch = chunk.ToList();
                var bms = await db.RepoBookmarks.AsNoTracking()
                    .Where(b => batch.Contains(b.UserId))
                    .Select(b => new { b.UserId, b.RepoFullName })
                    .ToListAsync();
                foreach (var b in bms)
                    existingBookmarks.Add($"{b.UserId}:{b.RepoFullName}");
            }

            // Prefer code/repo posts for favorites
            var bookmarkablePosts = visiblePublicPosts
                .Where(p => p.Language != null || p.ImageUrl != null)
                .ToList();
            if (bookmarkablePosts.Count == 0)
                bookmarkablePosts = visiblePublicPosts;

            for (int idx = 0; idx < communityUserCount; idx++)
            {
                var actor = allCommunityUsers[idx];
                bool isPrimary = primaryUser != null && actor.Id == primaryUser.Id;

                int favCount = isPrimary ? 7 : rng.Next(1, 5);
                for (int f = 0; f < favCount; f++)
                {
                    var targetPost = bookmarkablePosts[rng.Next(0, bookmarkablePosts.Count)];
                    long fk = ((long)targetPost.Id << 24) | (uint)actor.Id;
                    if (favKeys.Add(fk))
                    {
                        var favTime = targetPost.DateCreated.AddHours(rng.Next(1, 48));
                        if (favTime > now) favTime = now.AddMinutes(-rng.Next(5, 120));
                        db.Favorites.Add(new Favorite
                        {
                            PostId = targetPost.Id,
                            UserId = actor.Id,
                            DateCreated = favTime
                        });
                    }
                }

                int bmCount = isPrimary ? 9 : rng.Next(1, 6);
                for (int b = 0; b < bmCount; b++)
                {
                    var repo = repos[rng.Next(0, repos.Length)];
                    if (existingBookmarks.Add($"{actor.Id}:{repo.FullName}"))
                    {
                        db.RepoBookmarks.Add(new RepoBookmark
                        {
                            UserId = actor.Id,
                            RepoFullName = repo.FullName,
                            RepoHtmlUrl = $"https://github.com/{repo.FullName}",
                            OwnerAvatarUrl = repo.OwnerAvatarUrl,
                            Description = repo.Description,
                            Language = repo.Language,
                            Stars = repo.Stars,
                            DateCreated = now.AddHours(-rng.Next(1, 360))
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // 8. Fresh Active Stories: 135 unique portrait photos across ~95 authors (including multi-story authors & primaryUser!)
            const int totalUniqueStories = 135;
            int storySlot = 1;
            if (primaryUser != null)
            {
                // Primary user gets 2 fresh active stories -> showcases multi-story progress bar & owner Delete immediately
                db.Stories.Add(new Story
                {
                    UserId = primaryUser.Id,
                    ImageUrl = $"/images/stories/dev-story-{storySlot++:D3}.jpg",
                    DateCreated = now.AddMinutes(-38),
                    IsDeleted = false
                });
                db.Stories.Add(new Story
                {
                    UserId = primaryUser.Id,
                    ImageUrl = $"/images/stories/dev-story-{storySlot++:D3}.jpg",
                    DateCreated = now.AddMinutes(-145),
                    IsDeleted = false
                });
            }

            var storyAuthorIndices = Enumerable.Range(0, BulkUserCount)
                .OrderBy(_ => rng.Next())
                .Take(96)
                .ToList();

            int authorCursor = 0;
            while (storySlot <= totalUniqueStories && authorCursor < storyAuthorIndices.Count)
            {
                var storyAuthor = bulkUsers[storyAuthorIndices[authorCursor]];
                // First 26 authors get 2-3 stories so Story Viewer multi-story progress bar is rich and realistic
                int storiesForAuthor = authorCursor < 8 ? 3 : (authorCursor < 26 ? 2 : 1);
                int baseMinutesAgo = rng.Next(25, 1180);
                for (int k = 0; k < storiesForAuthor && storySlot <= totalUniqueStories; k++)
                {
                    db.Stories.Add(new Story
                    {
                        UserId = storyAuthor.Id,
                        ImageUrl = $"/images/stories/dev-story-{storySlot++:D3}.jpg",
                        DateCreated = now.AddMinutes(-(baseMinutesAgo + k * rng.Next(18, 75))),
                        IsDeleted = false
                    });
                }
                authorCursor++;
            }
            await db.SaveChangesAsync();

            // 9. Friendships (~1,380+ with organic power-law degree) & FriendRequests (~940+ across Pending/Accepted/Rejected/Canceled)
            var existingFriendPairs = (await db.Friendships.AsNoTracking()
                .Select(f => new { f.SenderId, f.ReceiverId }).ToListAsync())
                .Select(f => PairKey(f.SenderId, f.ReceiverId)).ToHashSet();

            var existingRequestPairs = (await db.FriendRequests.AsNoTracking()
                .Select(fr => new { fr.SenderId, fr.ReceiverId }).ToListAsync())
                .Select(fr => PairKey(fr.SenderId, fr.ReceiverId)).ToHashSet();

            var friendsOfPrimary = new List<User>();
            if (primaryUser != null)
            {
                // 14 friends for user@gmail.com
                for (int f = 0; f < 14; f++)
                {
                    var peer = bulkUsers[(f * 19 + 2) % BulkUserCount];
                    var pk = PairKey(primaryUser.Id, peer.Id);
                    if (existingFriendPairs.Add(pk))
                    {
                        var friendedAt = now.AddDays(-rng.Next(2, 65));
                        db.Friendships.Add(new Friendship
                        {
                            SenderId = f % 2 == 0 ? primaryUser.Id : peer.Id,
                            ReceiverId = f % 2 == 0 ? peer.Id : primaryUser.Id,
                            DateCreated = friendedAt
                        });
                        friendsOfPrimary.Add(peer);
                        if (existingRequestPairs.Add(pk))
                        {
                            db.FriendRequests.Add(new FriendRequest
                            {
                                SenderId = f % 2 == 0 ? primaryUser.Id : peer.Id,
                                ReceiverId = f % 2 == 0 ? peer.Id : primaryUser.Id,
                                Status = FriendshipStatus.Accepted,
                                DateCreated = friendedAt.AddHours(-3),
                                DateUpdated = friendedAt
                            });
                        }
                    }
                }
                // 3 incoming + 2 outgoing Pending requests for user@gmail.com
                for (int p = 0; p < 5; p++)
                {
                    var peer = bulkUsers[(p * 23 + 31) % BulkUserCount];
                    var pk = PairKey(primaryUser.Id, peer.Id);
                    if (!existingFriendPairs.Contains(pk) && existingRequestPairs.Add(pk))
                    {
                        var reqTime = now.AddHours(-rng.Next(1, 20));
                        db.FriendRequests.Add(new FriendRequest
                        {
                            SenderId = p < 3 ? peer.Id : primaryUser.Id,
                            ReceiverId = p < 3 ? primaryUser.Id : peer.Id,
                            Status = FriendshipStatus.Pending,
                            DateCreated = reqTime,
                            DateUpdated = reqTime
                        });
                    }
                }
            }

            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var u = bulkUsers[idx];
                // Varied natural degree: hubs have 7-12 links, most have 2-5
                int friendLinks = idx % 17 == 0 ? rng.Next(7, 12) : rng.Next(2, 6);
                for (int step = 1; step <= friendLinks; step++)
                {
                    // Mix stack neighbors (close indices) and wider network peers
                    int offset = step % 2 == 0 ? step * 5 + rng.Next(0, 7) : rng.Next(1, BulkUserCount);
                    var peer = bulkUsers[(idx + offset) % BulkUserCount];
                    if (peer.Id == u.Id) continue;
                    var pk = PairKey(u.Id, peer.Id);
                    if (existingFriendPairs.Add(pk))
                    {
                        var friendedAt = now.AddDays(-rng.Next(1, 95));
                        db.Friendships.Add(new Friendship
                        {
                            SenderId = u.Id,
                            ReceiverId = peer.Id,
                            DateCreated = friendedAt
                        });
                        if (step == 1 && existingRequestPairs.Add(pk))
                        {
                            db.FriendRequests.Add(new FriendRequest
                            {
                                SenderId = u.Id,
                                ReceiverId = peer.Id,
                                Status = FriendshipStatus.Accepted,
                                DateCreated = friendedAt.AddHours(-rng.Next(1, 10)),
                                DateUpdated = friendedAt
                            });
                        }
                    }
                }

                // 1 Pending request per user
                for (int offset = 19; offset < BulkUserCount; offset += 3)
                {
                    var pendingTarget = bulkUsers[(idx + offset) % BulkUserCount];
                    var pk = PairKey(u.Id, pendingTarget.Id);
                    if (!existingFriendPairs.Contains(pk) && existingRequestPairs.Add(pk))
                    {
                        var reqTime = now.AddHours(-rng.Next(1, 48));
                        db.FriendRequests.Add(new FriendRequest
                        {
                            SenderId = u.Id,
                            ReceiverId = pendingTarget.Id,
                            Status = FriendshipStatus.Pending,
                            DateCreated = reqTime,
                            DateUpdated = reqTime
                        });
                        break;
                    }
                }

                // Some Rejected & Canceled requests for realistic history
                if (idx % 4 == 0)
                {
                    var target = bulkUsers[(idx + 47) % BulkUserCount];
                    var rk = PairKey(u.Id, target.Id);
                    if (!existingFriendPairs.Contains(rk) && existingRequestPairs.Add(rk))
                    {
                        var reqTime = now.AddDays(-rng.Next(4, 30));
                        db.FriendRequests.Add(new FriendRequest
                        {
                            SenderId = u.Id,
                            ReceiverId = target.Id,
                            Status = idx % 8 == 0 ? FriendshipStatus.Canceled : FriendshipStatus.Rejected,
                            DateCreated = reqTime,
                            DateUpdated = reqTime.AddHours(rng.Next(2, 24))
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // 10. Conversations: ~550 DMs (including 8 DMs for primaryUser) + 36 specialized IT Group Chats
            var existingPrivateConversations = await db.Conversations
                .Where(c => !c.IsGroup)
                .Include(c => c.Members)
                .ToListAsync();

            var dmByPair = new Dictionary<string, Conversation>();
            foreach (var conv in existingPrivateConversations)
            {
                if (conv.Members.Count == 2)
                {
                    var ids = conv.Members.Select(m => m.UserId).ToArray();
                    dmByPair[PairKey(ids[0], ids[1])] = conv;
                }
            }

            var dmList = new List<(Conversation Conv, User UserA, User UserB)>(580);
            var newlyCreatedDms = new List<(Conversation Conv, User UserA, User UserB)>(580);

            void EnsureDm(User userA, User userB, int maxDaysAgo)
            {
                if (userA.Id == userB.Id) return;
                var key = PairKey(userA.Id, userB.Id);
                if (dmByPair.TryGetValue(key, out var existingDm))
                {
                    dmList.Add((existingDm, userA, userB));
                    return;
                }
                var dm = new Conversation
                {
                    IsGroup = false,
                    DateCreated = now.AddDays(-rng.Next(2, maxDaysAgo)),
                    UpdatedAt = now.AddMinutes(-rng.Next(5, 600))
                };
                db.Conversations.Add(dm);
                dmByPair[key] = dm;
                dmList.Add((dm, userA, userB));
                newlyCreatedDms.Add((dm, userA, userB));
            }

            if (primaryUser != null)
            {
                foreach (var friend in friendsOfPrimary.Take(8))
                    EnsureDm(primaryUser, friend, 28);
            }

            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var userA = bulkUsers[idx];
                var userB = bulkUsers[(idx + 1) % BulkUserCount];
                EnsureDm(userA, userB, 45);

                if (idx % 3 == 1)
                {
                    var userC = bulkUsers[(idx + 11) % BulkUserCount];
                    EnsureDm(userA, userC, 35);
                }
            }

            var groupScripts = BulkDatasetCatalog.GroupChatScripts;
            var groupCount = groupScripts.Length; // 36 groups!
            var groupMemberSets = Enumerable.Range(0, groupCount).Select(_ => new HashSet<int>()).ToArray();
            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                groupMemberSets[idx % groupCount].Add(idx);
                if (idx % 3 == 0)
                    groupMemberSets[(idx + 5) % groupCount].Add(idx);
                if (idx % 7 == 0)
                    groupMemberSets[(idx + 13) % groupCount].Add(idx);
            }

            var groupConversations = new List<(Conversation Conv, List<User> Members, int ScriptIdx)>(groupCount);
            for (int g = 0; g < groupCount; g++)
            {
                var members = groupMemberSets[g].OrderBy(i => i).Select(i => bulkUsers[i]).ToList();
                if (primaryUser != null && g < 4)
                {
                    // primaryUser owns group 0 ("Hội Backend .NET & Oracle 26ai") and joins groups 1, 2, 3
                    if (g == 0)
                        members.Insert(0, primaryUser);
                    else
                        members.Add(primaryUser);
                }

                var group = new Conversation
                {
                    IsGroup = true,
                    Title = groupScripts[g].Title,
                    DateCreated = now.AddDays(-(10 + (g * 3) % 75)),
                    UpdatedAt = now.AddMinutes(-(g * 13 + rng.Next(3, 40)))
                };
                db.Conversations.Add(group);
                groupConversations.Add((group, members, g));
            }
            await db.SaveChangesAsync();

            var dmMemberMap = new Dictionary<(int ConvId, int UserId), ConversationMember>();
            foreach (var (dm, userA, userB) in newlyCreatedDms)
            {
                var mA = new ConversationMember { ConversationId = dm.Id, UserId = userA.Id, Role = "Member", JoinedDate = dm.DateCreated };
                var mB = new ConversationMember { ConversationId = dm.Id, UserId = userB.Id, Role = "Member", JoinedDate = dm.DateCreated };
                db.ConversationMembers.AddRange(mA, mB);
                dmMemberMap[(dm.Id, userA.Id)] = mA;
                dmMemberMap[(dm.Id, userB.Id)] = mB;
            }

            foreach (var (group, members, _) in groupConversations)
            {
                var addedIds = new HashSet<int>();
                for (int m = 0; m < members.Count; m++)
                {
                    if (!addedIds.Add(members[m].Id)) continue;
                    db.ConversationMembers.Add(new ConversationMember
                    {
                        ConversationId = group.Id,
                        UserId = members[m].Id,
                        Role = m == 0 ? "Owner" : "Member",
                        IsMuted = m == members.Count - 1 && members.Count > 5,
                        JoinedDate = group.DateCreated
                    });
                }
            }
            await db.SaveChangesAsync();

            // 11. Messages (~3,600+): Varied DM turn lengths + real image/file attachments + edited/deleted + Group threads
            var dmLastMessages = new List<(Conversation Conv, User UserA, User UserB, Message FirstMsg, Message LastMsg)>(dmList.Count);
            var attachments = BulkDatasetCatalog.SeedChatAttachments;

            for (int idx = 0; idx < dmList.Count; idx++)
            {
                var (dm, userA, userB) = dmList[idx];
                bool involvesPrimary = primaryUser != null && (userA.Id == primaryUser.Id || userB.Id == primaryUser.Id);
                var script = DmChatScenarios[(idx * 3 + rng.Next(0, 5)) % DmChatScenarios.Length];
                var baseTime = now.AddHours(-rng.Next(involvesPrimary ? 1 : 2, involvesPrimary ? 24 : 180));

                var m1 = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userA.Id,
                    Content = script.T1,
                    Type = MessageType.Text,
                    DateSent = baseTime
                };
                var m2 = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userB.Id,
                    Content = script.T2,
                    Type = MessageType.Text,
                    DateSent = baseTime.AddMinutes(rng.Next(2, 9)),
                    DateEdited = idx % 5 == 0 ? baseTime.AddMinutes(11) : null
                };
                var m3 = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userA.Id,
                    Content = script.T3,
                    Type = MessageType.Text,
                    DateSent = baseTime.AddMinutes(rng.Next(12, 24))
                };
                var lastMsg = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userB.Id,
                    Content = script.T4,
                    Type = MessageType.Text,
                    DateSent = baseTime.AddMinutes(rng.Next(26, 48))
                };
                db.Messages.AddRange(m1, m2, m3, lastMsg);

                // ~12% of DMs + first 6 primaryUser DMs include a real image or file attachment!
                if ((involvesPrimary && idx < 6) || idx % 9 == 2)
                {
                    var att = attachments[(idx + rng.Next(0, attachments.Length)) % attachments.Length];
                    var attTime = lastMsg.DateSent.AddMinutes(rng.Next(2, 12));
                    if (attTime > now) attTime = now.AddMinutes(-rng.Next(1, 5));
                    var attMsg = new Message
                    {
                        ConversationId = dm.Id,
                        SenderId = idx % 2 == 0 ? userA.Id : userB.Id,
                        Content = att.Caption,
                        FileUrl = att.FileUrl,
                        Type = att.IsImage ? MessageType.Image : MessageType.File,
                        DateSent = attTime
                    };
                    db.Messages.Add(attMsg);
                    lastMsg = attMsg;
                }

                // Some DMs have an extra follow-up turn for natural conversation length variance
                if (idx % 3 == 0)
                {
                    var extraTime = lastMsg.DateSent.AddMinutes(rng.Next(3, 18));
                    if (extraTime > now) extraTime = now.AddMinutes(-1);
                    var extraMsg = new Message
                    {
                        ConversationId = dm.Id,
                        SenderId = userA.Id,
                        Content = ExtraDmFollowUps[(idx + rng.Next(0, ExtraDmFollowUps.Length)) % ExtraDmFollowUps.Length],
                        Type = MessageType.Text,
                        DateSent = extraTime
                    };
                    db.Messages.Add(extraMsg);
                    lastMsg = extraMsg;
                }

                // Occasional soft-deleted message tombstone (~3% of DMs)
                if (idx % 31 == 7)
                {
                    db.Messages.Add(new Message
                    {
                        ConversationId = dm.Id,
                        SenderId = userB.Id,
                        Content = string.Empty,
                        Type = MessageType.Text,
                        IsDeleted = true,
                        DateSent = lastMsg.DateSent.AddMinutes(-1)
                    });
                }

                dmLastMessages.Add((dm, userA, userB, m1, lastMsg));
            }

            foreach (var (group, members, scriptIdx) in groupConversations)
            {
                var script = groupScripts[scriptIdx];
                var baseTime = now.AddHours(-rng.Next(4, 72));
                db.Messages.Add(new Message
                {
                    ConversationId = group.Id,
                    SenderId = members[0].Id,
                    Content = script.Welcome,
                    Type = MessageType.System,
                    DateSent = baseTime
                });
                DateTime lastGroupTime = baseTime;
                for (int k = 0; k < script.Messages.Length; k++)
                {
                    var sender = members[(k + 1) % members.Count];
                    lastGroupTime = baseTime.AddMinutes((k + 1) * rng.Next(9, 26));
                    if (lastGroupTime > now) lastGroupTime = now.AddMinutes(-rng.Next(2, 30));
                    db.Messages.Add(new Message
                    {
                        ConversationId = group.Id,
                        SenderId = sender.Id,
                        Content = script.Messages[k],
                        Type = MessageType.Text,
                        DateSent = lastGroupTime,
                        DateEdited = k == 2 && scriptIdx % 3 == 0 ? lastGroupTime.AddMinutes(2) : null
                    });
                }

                // Attach a real image or technical doc to every 3rd group (including group 0 for primaryUser)
                if (scriptIdx % 3 == 0)
                {
                    var att = attachments[scriptIdx % attachments.Length];
                    var attTime = lastGroupTime.AddMinutes(4);
                    if (attTime > now) attTime = now.AddMinutes(-1);
                    db.Messages.Add(new Message
                    {
                        ConversationId = group.Id,
                        SenderId = members[Math.Min(1, members.Count - 1)].Id,
                        Content = att.Caption,
                        FileUrl = att.FileUrl,
                        Type = att.IsImage ? MessageType.Image : MessageType.File,
                        DateSent = attTime
                    });
                    lastGroupTime = attTime;
                }
                group.UpdatedAt = lastGroupTime;
            }
            await db.SaveChangesAsync();

            foreach (var (dm, userA, userB, firstMsg, lastMsg) in dmLastMessages)
            {
                if (dmMemberMap.TryGetValue((dm.Id, userA.Id), out var memA))
                {
                    memA.LastReadMessageId = lastMsg.Id;
                    memA.LastReadAt = lastMsg.DateSent.AddMinutes(1);
                }
                if (dmMemberMap.TryGetValue((dm.Id, userB.Id), out var memB))
                {
                    memB.LastReadMessageId = firstMsg.Id;
                    memB.LastReadAt = firstMsg.DateSent.AddMinutes(1);
                }
                if (!dm.UpdatedAt.HasValue || lastMsg.DateSent > dm.UpdatedAt.Value)
                    dm.UpdatedAt = lastMsg.DateSent;
            }

            // 12. CallSessions (~940+ across Audio/Video and Ended/Missed/Declined/Cancelled) + CallParticipants + CallLog messages
            var createdCalls = new List<(CallSession Call, Conversation Dm)>(dmList.Count * 2);
            for (int idx = 0; idx < dmList.Count; idx++)
            {
                var (dm, userA, userB) = dmList[idx];

                var c1Start = now.AddHours(-rng.Next(2, 120)).AddMinutes(rng.Next(1, 55));
                var c1Connected = c1Start.AddSeconds(rng.Next(3, 12));
                // Log-normal-like natural duration: mostly 1–8 min, occasionally 10–28 min
                int c1DurationSec = rng.Next(0, 10) == 0 ? rng.Next(600, 1740) : rng.Next(35, 480);
                var c1Ended = c1Connected.AddSeconds(c1DurationSec);
                if (c1Ended > now) c1Ended = now.AddMinutes(-2);

                var call1 = new CallSession
                {
                    ConversationId = dm.Id,
                    InitiatedByUserId = userA.Id,
                    Kind = rng.Next(0, 100) < 58 ? CallKind.Audio : CallKind.Video,
                    Status = CallSessionStatus.Ended,
                    DateCreated = c1Start,
                    ExpiresAt = c1Start.AddSeconds(40),
                    ConnectedAt = c1Connected,
                    EndedAt = c1Ended,
                    EndReason = "ended",
                    Participants = new List<CallParticipant>
                    {
                        new() { UserId = userA.Id, Status = CallParticipantStatus.Left, DateCreated = c1Start, JoinedAt = c1Start, LeftAt = c1Ended },
                        new() { UserId = userB.Id, Status = CallParticipantStatus.Left, DateCreated = c1Start, JoinedAt = c1Connected, LeftAt = c1Ended }
                    }
                };
                db.CallSessions.Add(call1);
                createdCalls.Add((call1, dm));

                if (idx % 4 != 3 || rng.Next(0, 3) == 0)
                {
                    var c2Start = now.AddMinutes(-rng.Next(25, 2400));
                    var outcomeRoll = rng.Next(0, 100);
                    CallSessionStatus c2Status;
                    string c2Reason;
                    DateTime? c2Connected = null;
                    DateTime c2Ended;
                    CallParticipantStatus calleeStatus;

                    if (outcomeRoll < 42)
                    {
                        c2Status = CallSessionStatus.Ended;
                        c2Reason = "ended";
                        c2Connected = c2Start.AddSeconds(rng.Next(3, 9));
                        c2Ended = c2Connected.Value.AddSeconds(rng.Next(38, 390));
                        calleeStatus = CallParticipantStatus.Left;
                    }
                    else if (outcomeRoll < 68)
                    {
                        c2Status = CallSessionStatus.Missed;
                        c2Reason = "missed";
                        c2Ended = c2Start.AddSeconds(40);
                        calleeStatus = CallParticipantStatus.TimedOut;
                    }
                    else if (outcomeRoll < 85)
                    {
                        c2Status = CallSessionStatus.Declined;
                        c2Reason = "declined";
                        c2Ended = c2Start.AddSeconds(rng.Next(4, 15));
                        calleeStatus = CallParticipantStatus.Declined;
                    }
                    else
                    {
                        c2Status = CallSessionStatus.Cancelled;
                        c2Reason = "cancelled";
                        c2Ended = c2Start.AddSeconds(rng.Next(5, 18));
                        calleeStatus = CallParticipantStatus.Invited;
                    }

                    if (c2Ended > now) c2Ended = now.AddMinutes(-1);

                    var call2 = new CallSession
                    {
                        ConversationId = dm.Id,
                        InitiatedByUserId = userB.Id,
                        Kind = call1.Kind == CallKind.Audio ? CallKind.Video : CallKind.Audio,
                        Status = c2Status,
                        DateCreated = c2Start,
                        ExpiresAt = c2Start.AddSeconds(40),
                        ConnectedAt = c2Connected,
                        EndedAt = c2Ended,
                        EndReason = c2Reason,
                        Participants = new List<CallParticipant>
                        {
                            new() { UserId = userB.Id, Status = CallParticipantStatus.Left, DateCreated = c2Start, JoinedAt = c2Start, LeftAt = c2Ended },
                            new() { UserId = userA.Id, Status = calleeStatus, DateCreated = c2Start, JoinedAt = c2Connected, LeftAt = c2Connected.HasValue ? c2Ended : null }
                        }
                    };
                    db.CallSessions.Add(call2);
                    createdCalls.Add((call2, dm));
                }
            }
            await db.SaveChangesAsync();

            foreach (var (call, dm) in createdCalls)
            {
                db.Messages.Add(new Message
                {
                    ConversationId = dm.Id,
                    SenderId = call.InitiatedByUserId,
                    CallSessionId = call.Id,
                    Content = $"{call.Kind} call {call.Status.ToString().ToLowerInvariant()}",
                    Type = MessageType.CallLog,
                    DateSent = call.EndedAt!.Value
                });
                if (!dm.UpdatedAt.HasValue || call.EndedAt.Value > dm.UpdatedAt.Value)
                    dm.UpdatedAt = call.EndedAt.Value;
            }

            // 13. Notifications (~2,100+ across all 6 types with realistic unread ratios)
            for (int idx = 0; idx < communityUserCount; idx++)
            {
                var recipient = allCommunityUsers[idx];
                bool isPrimary = primaryUser != null && recipient.Id == primaryUser.Id;
                var ownPost = publicPostsByUser[idx].FirstOrDefault();

                int notifCount = isPrimary ? 12 : rng.Next(4, 7);
                for (int n = 0; n < notifCount; n++)
                {
                    var actor = allCommunityUsers[(idx + n * 17 + rng.Next(1, 9)) % communityUserCount];
                    if (actor.Id == recipient.Id) actor = bulkUsers[(idx + 3) % BulkUserCount];

                    var nCreated = now.AddMinutes(-rng.Next(8, 2800));
                    string nType;
                    string nMsg;
                    int? nPostId = null;

                    switch (n % 6)
                    {
                        case 0:
                            nType = NotificationType.Like;
                            nPostId = ownPost?.Id;
                            nMsg = $"{actor.Name} liked your post";
                            break;
                        case 1:
                            nType = NotificationType.Comment;
                            nPostId = ownPost?.Id;
                            nMsg = $"{actor.Name} added a comment to your post";
                            break;
                        case 2:
                            nType = NotificationType.Favorite;
                            nPostId = ownPost?.Id;
                            nMsg = $"{actor.Name} favorited your post";
                            break;
                        case 3:
                            nType = NotificationType.FriendRequest;
                            nMsg = $"{actor.Name} added you as friend";
                            break;
                        case 4:
                            nType = NotificationType.FriendRequestApproved;
                            nMsg = $"{actor.Name} approved your friendship request";
                            break;
                        default:
                            var digestRepo = repos[rng.Next(0, repos.Length)];
                            nType = NotificationType.WeeklyDigest;
                            nMsg = $"Your weekly digest — {digestRepo.Language}: {digestRepo.FullName} ({digestRepo.Stars:N0}★)";
                            break;
                    }

                    db.Notifications.Add(new Notification
                    {
                        UserId = recipient.Id,
                        Type = nType,
                        PostId = nPostId,
                        Message = nMsg,
                        IsRead = n >= (isPrimary ? 5 : 2) || rng.Next(0, 3) == 0,
                        DateCreated = nCreated,
                        DateUpdated = nCreated.AddMinutes(rng.Next(1, 20))
                    });
                }
            }

            // 14. DeviceTokens & DeviceTokenRegistrationFences (~480+)
            var existingTokens = (await db.DeviceTokens.AsNoTracking().Select(d => d.Token).ToListAsync()).ToHashSet(StringComparer.Ordinal);
            var existingFences = (await db.DeviceTokenRegistrationFences.AsNoTracking().Select(f => f.TokenHash).ToListAsync()).ToHashSet(StringComparer.Ordinal);

            for (int idx = 0; idx < communityUserCount; idx++)
            {
                var u = allCommunityUsers[idx];
                int tokenCount = idx % 5 == 0 ? 2 : 1;
                for (int t = 0; t < tokenCount; t++)
                {
                    var token = $"minet-bulk-device-token-u{u.Id:D4}-d{t + 1}";
                    var tokenHash = HashDeviceToken(token);
                    if (existingFences.Add(tokenHash))
                    {
                        db.DeviceTokenRegistrationFences.Add(new DeviceTokenRegistrationFence
                        {
                            TokenHash = tokenHash,
                            RegistrationSequence = 1L
                        });
                    }
                    if (existingTokens.Add(token))
                    {
                        bool isAndroid = (idx + t) % 2 == 0;
                        var model = isAndroid
                            ? BulkDatasetCatalog.DeviceModelsAndroid[(idx + t) % BulkDatasetCatalog.DeviceModelsAndroid.Length]
                            : BulkDatasetCatalog.DeviceModelsIos[(idx + t) % BulkDatasetCatalog.DeviceModelsIos.Length];
                        db.DeviceTokens.Add(new DeviceToken
                        {
                            UserId = u.Id,
                            Token = token,
                            Platform = isAndroid ? "android" : "ios",
                            DeviceName = $"{model} ({u.Name})",
                            DateCreated = now.AddDays(-rng.Next(2, 45)),
                            LastUsedAt = now.AddMinutes(-rng.Next(5, 600)),
                            RegistrationSequence = 1L
                        });
                    }
                }
            }

            // 15. Realistic RefreshTokens (~76 active & revoked tokens for retention/security realism)
            var existingRefreshHashes = (await db.RefreshTokens.AsNoTracking().Select(rt => rt.TokenHash).ToListAsync()).ToHashSet(StringComparer.Ordinal);
            for (int r = 0; r < 76; r++)
            {
                var u = allCommunityUsers[(r * 5) % communityUserCount];
                var rawToken = $"minet-seed-refresh-token-{r + 1:D3}-{u.Id}";
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
                if (existingRefreshHashes.Add(hash))
                {
                    var created = now.AddDays(-rng.Next(1, 20));
                    bool revoked = r % 3 == 0;
                    db.RefreshTokens.Add(new RefreshToken
                    {
                        UserId = u.Id,
                        TokenHash = hash,
                        DateCreated = created,
                        ExpiresAt = created.AddDays(30),
                        RevokedAt = revoked ? created.AddDays(rng.Next(1, 4)) : null
                    });
                }
            }

            await db.SaveChangesAsync();
        }

        private static async Task SyncFullNameClaimAsync(UserManager<User> userManager, User user)
        {
            var claims = await userManager.GetClaimsAsync(user);
            var fullNameClaim = claims.FirstOrDefault(c => c.Type == CustomClaim.FullName);
            if (fullNameClaim == null)
                await userManager.AddClaimAsync(user, new Claim(CustomClaim.FullName, user.Name));
            else if (!string.Equals(fullNameClaim.Value, user.Name, StringComparison.Ordinal))
                await userManager.ReplaceClaimAsync(user, fullNameClaim, new Claim(CustomClaim.FullName, user.Name));
        }

        private static async Task EnsureModerationSampleUsersAsync(UserManager<User> userManager, DateTime now)
        {
            var lockedSamples = new[]
            {
                ("locked.spam1@minet.dev", "spam_bot_01", "Locked Spam Account 1"),
                ("locked.spam2@minet.dev", "spam_bot_02", "Locked Spam Account 2")
            };
            foreach (var (email, userName, name) in lockedSamples)
            {
                var existing = await userManager.FindByEmailAsync(email);
                if (existing == null)
                {
                    var u = new User
                    {
                        UserName = userName,
                        Email = email,
                        Name = name,
                        Bio = "Temporarily locked for automated spam behavior.",
                        ProfilePictureUrl = "/images/avatar/user.png",
                        EmailConfirmed = true,
                        IsDeleted = false,
                        LockoutEnabled = true,
                        LockoutEnd = DateTimeOffset.UtcNow.AddYears(10),
                        DateCreated = now.AddDays(-40)
                    };
                    var res = await userManager.CreateAsync(u, BulkSeedPassword);
                    if (res.Succeeded)
                        await userManager.AddToRoleAsync(u, AppRoles.User);
                }
            }

            var deletedSamples = new[]
            {
                ("deleted.legacy1@minet.dev", "former_dev_01"),
                ("deleted.legacy2@minet.dev", "former_dev_02")
            };
            foreach (var (email, userName) in deletedSamples)
            {
                var existing = await userManager.FindByEmailAsync(email);
                if (existing == null)
                {
                    var u = new User
                    {
                        UserName = userName,
                        Email = email,
                        Name = "User unavailable",
                        Bio = "This account has been deleted.",
                        ProfilePictureUrl = null,
                        EmailConfirmed = true,
                        IsDeleted = true,
                        DateCreated = now.AddDays(-85)
                    };
                    var res = await userManager.CreateAsync(u, BulkSeedPassword);
                    if (res.Succeeded)
                        await userManager.AddToRoleAsync(u, AppRoles.User);
                }
            }
        }

        private static string BuildUniqueDeveloperName(int index, HashSet<string> usedNames)
        {
            var firsts = BulkDatasetCatalog.FirstNames;
            var middles = BulkDatasetCatalog.MiddleNames;
            var lasts = BulkDatasetCatalog.LastNames;

            int zero = index - 1;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var first = firsts[(zero + attempt * 7) % firsts.Length];
                var last = lasts[(zero * 3 + (zero / firsts.Length) * 5 + attempt * 11) % lasts.Length];
                string candidate;
                if (zero < 45 && attempt == 0)
                {
                    candidate = $"{first} {last}";
                }
                else
                {
                    var middle = middles[(zero + (zero / firsts.Length) * 3 + attempt * 5) % middles.Length];
                    candidate = $"{first} {middle} {last}";
                }
                if (usedNames.Add(candidate))
                    return candidate;
            }
            var fallback = $"Dev {firsts[zero % firsts.Length]} {lasts[zero % lasts.Length]} {index}";
            usedNames.Add(fallback);
            return fallback;
        }

        private static string BuildUniqueDeveloperBio(int index)
        {
            var roles = BulkDatasetCatalog.RoleTracks;
            var focus = BulkDatasetCatalog.BioFocusAreas;
            var quirks = BulkDatasetCatalog.BioQuirks;

            int z = index - 1;
            var r = roles[z % roles.Length];
            var f = focus[(z * 3 + z / roles.Length) % focus.Length];
            var q = quirks[(z * 5 + z / focus.Length) % quirks.Length];
            return $"{r}, tập trung {f}. {q}";
        }

        /// <summary>
        /// Spreads user registration dates across the past 6 months with a realistic upward growth curve.
        /// </summary>
        private static DateTime SampleRegistrationDate(int index, int total, DateTime now, Random rng)
        {
            // Map index monotonically across 6 months (heavier density in recent months)
            double t = (double)(index - 1) / Math.Max(1, total - 1);
            // Skew so more users joined recently (power 0.68 -> realistic SaaS growth curve)
            double daysAgo = Math.Pow(1.0 - t, 1.45) * 168.0;
            int wholeDays = Math.Clamp((int)Math.Round(daysAgo), 0, 170);
            var dt = now.AddDays(-wholeDays).AddHours(-rng.Next(0, 23)).AddMinutes(-rng.Next(0, 59));
            return dt > now ? now.AddMinutes(-rng.Next(5, 60)) : dt;
        }

        /// <summary>
        /// Spreads post dates organically across the past 6 months with heavier activity in the last 30 days.
        /// </summary>
        private static DateTime SamplePostDate(int index, int total, DateTime now, Random rng)
        {
            int bucket = rng.Next(0, 100);
            int daysAgo = bucket switch
            {
                < 45 => rng.Next(0, 18),
                < 70 => rng.Next(18, 45),
                < 85 => rng.Next(45, 90),
                _ => rng.Next(90, 165)
            };
            // Keep first few posts very fresh so feed top looks active right now
            if (index < 12)
                daysAgo = rng.Next(0, 4);

            var dt = now.AddDays(-daysAgo).AddHours(-rng.Next(0, 22)).AddMinutes(-rng.Next(1, 59));
            return dt > now ? now.AddMinutes(-rng.Next(2, 45)) : dt;
        }

        private static string EnsureUniqueContent(string candidate, HashSet<string> usedBodies, int userIdx, int slot, Random rng)
        {
            if (usedBodies.Add(candidate))
                return candidate;

            // Append a natural engineering note/metric so no two posts are ever verbatim clones
            var suffixes = new[]
            {
                $" (đo lại lúc {rng.Next(8, 23):D2}:{rng.Next(10, 59):D2} trên nhánh thử nghiệm)",
                $" — tiết kiệm thêm ~{rng.Next(14, 48)}% thời gian xử lý so với bản cũ.",
                $" (áp dụng thực tế cho sprint #{rng.Next(14, 52)} của team mình).",
                $" — độ trễ p95 giữ ổn định khoảng {rng.Next(32, 118)}ms.",
                $" (ghi chú nhanh sau buổi review cùng {rng.Next(3, 8)} thành viên trong nhóm)."
            };
            for (int attempt = 0; attempt < 20; attempt++)
            {
                var variant = candidate + suffixes[(userIdx + slot + attempt) % suffixes.Length];
                if (usedBodies.Add(variant))
                    return variant;
            }
            var unique = $"{candidate} (ref #{userIdx + 1}-{slot + 1})";
            usedBodies.Add(unique);
            return unique;
        }

        private static string PairKey(int a, int b) => a < b ? $"{a}:{b}" : $"{b}:{a}";

        private static string HashDeviceToken(string token) =>
            Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(token)));

        private static void AccumulateHashtags(string content, Dictionary<string, int> counts)
        {
            foreach (var tag in HashtagHelper.GetHashtags(content))
            {
                counts[tag] = counts.TryGetValue(tag, out var current) ? current + 1 : 1;
            }
        }
    }
}
