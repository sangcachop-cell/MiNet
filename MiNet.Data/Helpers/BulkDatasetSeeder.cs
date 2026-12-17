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
    /// Idempotent Development-only bulk dataset seeder that provisions user1@gmail.com..user100@gmail.com
    /// (all sharing DemoSeedPassword) with natural Vietnamese IT community content, unique per-user
    /// avatars, unique story/post photos, English + unaccented Vietnamese hashtags, and organic non-round counts.
    /// </summary>
    public static class BulkDatasetSeeder
    {
        public const string BulkSeedPassword = DbInitializer.DemoSeedPassword;
        public const int BulkUserCount = 100;
        private const string BulkMarkerGroupTitle = "Hội Backend .NET & SQL";

        private static readonly string[] FirstNames =
        {
            "Minh", "Duc", "Gia", "Khanh", "Hoang", "Anh", "Bao", "Chau", "Dat", "Duy",
            "Giang", "Hai", "Hanh", "Hieu", "Huy", "Khoa", "Lan", "Linh", "Long", "Mai",
            "Nam", "Nga", "Ngoc", "Nhan", "Nhi", "Phuc", "Phuong", "Quan", "Quang", "Quynh",
            "Son", "Tam", "Tan", "Thao", "Thinh", "Thu", "Thuy", "Tien", "Toan", "Trang",
            "Tri", "Trung", "Tuan", "Tung", "Uyen", "Van", "Viet", "Vinh", "Vy", "Yen"
        };

        private static readonly string[] MiddleNames =
        {
            "Quoc", "Minh", "Thanh", "Ngoc", "Hoai", "Gia", "Duy", "Phuong", "Tuan", "Khanh"
        };

        private static readonly string[] LastNames =
        {
            "Nguyen", "Tran", "Le", "Pham", "Hoang", "Huynh", "Phan", "Vu", "Vo", "Dang",
            "Bui", "Do", "Ho", "Ngo", "Duong", "Ly", "Truong", "Dinh", "Trinh", "Mai"
        };

        private static readonly string[] RolesAndBios =
        {
            "Backend .NET, chuyên tối ưu EF Core, SignalR và SQL Server cho hệ thống nhiều người dùng.",
            "Lập trình viên Flutter & Dart, thích làm app mượt, hỗ trợ offline và đồng bộ realtime.",
            "Frontend Engineer tập trung vào React, TypeScript, CSS hệ thống và chuẩn accessibility.",
            "Kỹ sư dữ liệu & SQL, hay ngồi soi execution plan, đánh index và xử lý deadlock.",
            "DevOps & SRE, tự động hóa Docker, Kubernetes, CI/CD và giám sát hệ thống.",
            "Kỹ sư bảo mật ứng dụng, làm nhiều về OAuth2/PKCE, JWT và rà soát lỗ hổng OWASP.",
            "Làm AI/ML & RAG pipeline với Python, đánh giá model local bằng Ollama và vector search.",
            "Đam mê lập trình hệ thống với Rust, Tokio async và tối ưu kết nối WebRTC.",
            "QA Automation Lead, viết E2E Playwright, integration test và test API tự động.",
            "Tech Lead thích viết tài liệu thiết kế hệ thống, review code và chia sẻ kinh nghiệm fix bug.",
            "Java & Spring Boot developer xây dựng microservices hướng sự kiện với Kafka.",
            "Android & Kotlin developer tập trung vào Coroutines, Jetpack Compose và hiệu năng app.",
            "iOS & Swift developer tìm hiểu Swift Concurrency, animation mượt và tối ưu bộ nhớ.",
            "Node.js & NestJS developer làm GraphQL gateway, Redis cache và rate limiter.",
            "Cloud SRE theo dõi SLO/SLI bằng Prometheus, Grafana và OpenTelemetry.",
            "C++20 developer chuyên xử lý dữ liệu độ trễ thấp và hàng đợi hiệu năng cao.",
            "Data Engineer xây pipeline ETL bằng Python, DuckDB và tối ưu kho dữ liệu.",
            "Full-stack TypeScript làm Next.js, Prisma và PostgreSQL cho sản phẩm SaaS.",
            "Thích đóng góp mã nguồn mở, viết CLI tool và tối ưu quy trình build cho team.",
            "Tìm hiểu hệ thống phân tán, caching, message queue và kiến trúc chịu tải cao."
        };

        private static readonly string[][] LanguageSets =
        {
            new[] { "C#", "SQL", "TypeScript" },
            new[] { "Dart", "Kotlin", "Swift" },
            new[] { "TypeScript", "JavaScript", "CSS" },
            new[] { "Python", "SQL", "Go" },
            new[] { "Rust", "C++", "Go" },
            new[] { "Go", "Shell", "YAML" },
            new[] { "Java", "Kotlin", "SQL" },
            new[] { "C#", "Dart", "SQL" },
            new[] { "Python", "TypeScript", "Rust" },
            new[] { "Swift", "Kotlin", "Dart" },
            new[] { "Java", "TypeScript", "Go" },
            new[] { "C++", "Rust", "Python" }
        };

        // 40 mẫu bài đăng có code snippet thực tế bằng tiếng Việt + hashtag Anh/Việt không dấu
        private static readonly (string LangTag, string Lead, string Code, string Tags)[] CodePostTemplates =
        {
            ("csharp", "Kinh nghiệm xương máu hôm nay: API feed vọt lên 900ms sau khi thêm 4 cái `.Include()` lồng nhau. Đổi sang `AsNoTracking().AsSplitQuery()` phát p95 tụt xuống còn 92ms luôn.", "var feed = await db.Posts\n    .AsNoTracking()\n    .AsSplitQuery()\n    .Where(p => !p.IsDeleted && !p.IsPrivate)\n    .OrderByDescending(p => p.DateCreated)\n    .Take(20)\n    .ToListAsync(ct);", "#dotnet #csharp #toiuu #sql"),
            ("csharp", "Mẹo nhỏ cho anh em làm .NET 10: đừng bao giờ nuốt mất `CancellationToken` ở tầng Service. Truyền `ct` xuống tận EF Core giúp giải phóng thread ngay khi user hủy request giữa chừng.", "public Task<List<Post>> SearchAsync(string q, CancellationToken ct) =>\n    _db.Posts.AsNoTracking().Where(p => p.Content.Contains(q)).Take(30).ToListAsync(ct);", "#dotnet #cleancode #laptrinh"),
            ("csharp", "Mới fix xong lỗi race condition lúc logout trên mọi thiết bị bằng cách khóa `DBMS_LOCK.REQUEST` trong Oracle 26ai trước khi xoay vòng SecurityStamp. Token cũ hết cửa lọt.", "await db.Database.ExecuteSqlInterpolatedAsync(\n    $\"BEGIN v_res := DBMS_LOCK.REQUEST(id => {lockId}, lockmode => DBMS_LOCK.X_MODE, timeout => 5, release_on_commit => TRUE); END;\");", "#dotnet #security #baomat #oracle"),
            ("java", "Bài học sau sự cố sập pool HikariCP lúc nửa đêm: gọi webhook thanh toán chậm ngay trong `@Transactional` làm nghẽn sạch connection DB. Luôn đẩy HTTP call ra ngoài transaction nhé anh em.", "@Service\npublic class BillingFacade {\n    public Receipt charge(OrderCmd cmd) {\n        var gateway = paymentClient.authorize(cmd); // ngoai TX\n        return billingTxService.persistReceipt(cmd, gateway);\n    }\n}", "#java #kinhnghiem #hethong #systemdesign"),
            ("typescript", "Bên dự án NestJS mình đổi phân trang từ `OFFSET` sang keyset `(createdAt, id)`, kết quả lướt tới trang 500 vẫn nhanh y hệt trang đầu dù bảng có hơn 2 triệu dòng.", "const rows = await prisma.message.findMany({\n  where: { conversationId, id: { lt: beforeId } },\n  orderBy: { id: 'desc' },\n  take: 30,\n});", "#typescript #sql #toiuu #performance"),
            ("go", "Service Go bị tăng RAM liên tục khi traffic giật cục, hóa ra do chưa giới hạn worker pool và quên `GOMEMLIMIT`. Share lại đoạn graceful shutdown chuẩn tụi mình đang dùng:", "ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt, syscall.SIGTERM)\ndefer stop()\n<-ctx.Done()\nshutdownCtx, cancel := context.WithTimeout(context.Background(), 10*time.Second)\ndefer cancel()\n_ = srv.Shutdown(shutdownCtx)", "#golang #devops #toiuu"),

            ("dart", "Anh em làm Flutter hay dính lỗi `BuildContext` khi user đóng modal Story lúc đang upload ảnh: nhớ kiểm tra `if (!mounted) return;` sau mọi lệnh `await` gọi mạng nhé.", "Future<void> _submitStory(XFile file) async {\n  await context.read<StoriesProvider>().upload(file);\n  if (!mounted) return;\n  Navigator.of(context).pop(true);\n}", "#flutter #dart #fixbug #laptrinh"),
            ("dart", "SignalR bên Flutter hồi trước hay bị lặp 2 tin nhắn cuối mỗi khi rớt mạng rồi nối lại. Lưu mốc `afterId` và gộp theo map ID là dứt điểm hoàn toàn.", "Future<void> syncMissedMessages(int roomId, int lastKnownId) async {\n  final gap = await _chatRepo.getMessages(roomId, afterId: lastKnownId);\n  for (final m in gap) { _byId[m.id] = m; }\n  notifyListeners();\n}", "#flutter #dart #fixbug #systemdesign"),
            ("dart", "Đo hiệu năng trên Flutter Web: bọc `RepaintBoundary` quanh từng card bài viết có code block giúp thời gian dựng frame giảm từ 19ms xuống còn 6ms khi cuộn nhanh.", "ListView.separated(\n  itemCount: posts.length,\n  itemBuilder: (_, i) => RepaintBoundary(child: PostCard(post: posts[i])),\n  separatorBuilder: (_, __) => const SizedBox(height: 12),\n);", "#flutter #toiuu #performance"),
            ("kotlin", "Mẫu Kotlin `Flow` gọn nhẹ cho thanh tìm kiếm realtime, gõ tới đâu lọc tới đó mà không spam request lên server:", "val results = queryFlow\n    .debounce(300)\n    .map { it.trim() }\n    .distinctUntilChanged()\n    .flatMapLatest { q -> searchRepo.search(q) }", "#kotlin #laptrinh #cleancode"),
            ("swift", "Debug lỗi giật màn hình trên SwiftUI: hóa ra decode cục JSON feed 4MB ngay trên `@MainActor` làm đứng thanh cuộn. Đẩy sang `Task.detached` phát mượt 120Hz lại ngay.", "func loadFeed() async throws -> [PostDTO] {\n    let (data, _) = try await URLSession.shared.data(from: feedURL)\n    return try await Task.detached(priority: .userInitiated) {\n        try JSONDecoder().decode([PostDTO].self, from: data)\n    }.value\n}", "#swift #toiuu #debugging"),

            ("typescript", "Thay sạch mấy hộp thoại `window.confirm()` mặc định bằng thẻ `<dialog>` thuần của HTML, vừa hỗ trợ phím tắt vừa ăn theo Dark Mode cực đẹp.", "function openConfirmDialog(dialog: HTMLDialogElement): Promise<boolean> {\n  dialog.showModal();\n  return new Promise((resolve) => {\n    dialog.addEventListener('close', () => resolve(dialog.returnValue === 'confirm'), { once: true });\n  });\n}", "#typescript #react #a11y #chiase"),
            ("typescript", "Hỏi anh em làm React: lúc làm search gợi ý thì mọi người hủy request cũ bằng gì? Team mình vẫn ưu tiên `AbortController` thuần trong `useEffect` cho nhẹ, đỡ cài thêm thư viện.", "useEffect(() => {\n  const ac = new AbortController();\n  fetch(`/api/search?q=${encodeURIComponent(q)}`, { signal: ac.signal })\n    .then(r => r.json()).then(setData).catch(() => {});\n  return () => ac.abort();\n}, [q]);", "#react #typescript #javascript #hoctap"),
            ("typescript", "Mẹo Next.js App Router: tách các widget thống kê nặng vào `<Suspense>` riêng để trang chính hiện ra dưới 200ms cho người dùng đỡ phải chờ.", "<Suspense fallback={<AnalyticsSkeleton />}>\n  <TrendingReposPanel />\n</Suspense>", "#nextjs #react #toiuu"),
            ("css", "Soi giao diện 390px trên điện thoại mới phát hiện lỗi tràn ngang do đoạn code block dài nằm trong CSS Grid. Đặt `minmax(0, 1fr)` là hết bệnh ngay, khỏi cần `overflow-x: hidden` chắp vá.", ".minet-feed-layout {\n  display: grid;\n  grid-template-columns: minmax(0, 640px) 300px;\n  gap: 1.5rem;\n}", "#css #a11y #fixbug"),
            ("javascript", "Lý do nút bật Dark Mode tự dưng tịt khi bấm trúng icon SVG bên trong: `event.target` dính vào `<path>` chứ không phải `<button>`. Đổi qua `closest('#themeToggleBtn')` là ăn cả chuột lẫn cảm ứng.", "document.addEventListener('click', (e) => {\n  const btn = e.target.closest('#themeToggleBtn');\n  if (!btn) return;\n  document.documentElement.classList.toggle('dark');\n});", "#javascript #fixbug #kinhnghiem"),

            ("sql", "Tối ưu SQL Server thành công: thêm covering index cho `(UserId, IsRead, DateCreated DESC)` trên bảng `Notifications` giúp bỏ hẳn bước quét toàn bảng mỗi lần load chuông thông báo.", "CREATE NONCLUSTERED INDEX IX_Notifications_User_Unread\nON dbo.Notifications (UserId, IsRead, DateCreated DESC)\nINCLUDE (Type, PostId);", "#sql #toiuu #hethong"),
            ("sql", "Mẹo đánh partial index trên PostgreSQL cho bảng hay dùng soft-delete: chỉ index các dòng `WHERE is_deleted = false` giúp giảm 42% dung lượng index.", "CREATE INDEX idx_posts_active_feed\nON posts (date_created DESC, id DESC)\nWHERE is_deleted = false AND is_private = false;", "#postgres #sql #toiuu"),
            ("sql", "Gặp ca parameter sniffing khá khoai trên SQL Server: query tìm kiếm bị cache execution plan của user ít dữ liệu rồi áp cho user nhiều dữ liệu. Thêm `OPTION (RECOMPILE)` cho query này là ổn định p99 ngay.", "SELECT TOP (20) Id, Content, DateCreated\nFROM Posts\nWHERE IsDeleted = 0 AND Language = @Lang\nORDER BY DateCreated DESC\nOPTION (RECOMPILE);", "#sql #debugging #kinhnghiem"),
            ("python", "Chống cache stampede cho Redis khi nhiều người bấm Explore cùng lúc: dùng single-flight lock để chỉ 1 request đi lấy dữ liệu mới, các request còn lại chờ ké.", "def get_trending_cached(key: str, ttl: int = 900):\n    val = redis_client.get(key)\n    if val: return json.loads(val)\n    with redis_client.lock(f'lock:{key}', timeout=5):\n        return redis_client.get(key) or refresh_and_store(key, ttl)", "#redis #python #systemdesign"),

            ("bash", "Ép cân Docker image .NET 10 từ 410MB xuống còn 118MB bằng multi-stage build kết hợp `aspnet:10.0-alpine`. Pull image khi deploy nhanh hơn hẳn.", "docker build --target runtime -t minet-api:10-alpine .\ndocker images minet-api:10-alpine --format '{{.Repository}}:{{.Tag}} -> {{.Size}}'", "#docker #devops #dotnet"),
            ("yaml", "Từ ngày cấu hình `readinessProbe` trỏ vào `/health/ready` trên Kubernetes, team mình không còn cảnh pod vừa lên chưa kết nối xong DB mà đã nhận traffic gây lỗi 502 nữa.", "readinessProbe:\n  httpGet:\n    path: /health/ready\n    port: 8080\n  initialDelaySeconds: 5\n  periodSeconds: 10", "#kubernetes #devops #hethong"),
            ("yaml", "Mẹo tăng tốc GitHub Actions: cache thư mục NuGet và Flutter pub theo hash của file lock giúp thời gian chạy CI mỗi PR giảm từ gần 10 phút xuống còn hơn 2 phút.", "- uses: actions/cache@v4\n  with:\n    path: ~/.nuget/packages\n    key: ${{ runner.os }}-nuget-${{ hashFiles('**/packages.lock.json') }}", "#devops #testing #toiuu"),
            ("bash", "Lưu ý khi cấu hình Nginx làm reverse proxy cho SignalR / WebSocket: quên 2 dòng `proxy_http_version 1.1` và `Upgrade` là client tự tụt xuống Long Polling lúc nào không hay.", "proxy_http_version 1.1;\nproxy_set_header Upgrade $http_upgrade;\nproxy_set_header Connection \"upgrade\";\nproxy_read_timeout 3600s;", "#devops #fixbug #hethong"),

            ("csharp", "Tách rạch ròi Cookie và JWT Bearer trên SignalR hub bằng PolicyScheme: tránh cảnh trình duyệt chạy Web MVC + Flutter Web chung localhost gửi lẫn Cookie làm rớt WebSocket.", "options.ForwardDefaultSelector = ctx =>\n    ctx.Request.Headers.Authorization.ToString().StartsWith(\"Bearer \")\n    || !string.IsNullOrEmpty(ctx.Request.Query[\"access_token\"])\n        ? JwtBearerDefaults.AuthenticationScheme\n        : IdentityConstants.ApplicationScheme;", "#security #baomat #dotnet #jwt"),
            ("csharp", "Đừng bao giờ tin mỗi `Content-Type` từ client gửi lên khi upload ảnh. Kiểm tra trực tiếp magic bytes (PNG/JPEG/GIF/WEBP) chặn đứng trò đổi đuôi file SVG/HTML giả làm ảnh.", "static bool IsPng(ReadOnlySpan<byte> header) =>\n    header.Length >= 8 && header[..8].SequenceEqual(\"\\x89PNG\\r\\n\\x1a\\n\"u8);", "#security #baomat #csharp"),
            ("typescript", "Nhắc nhẹ anh em làm OAuth2 PKCE cho app mobile: mỗi lần đăng nhập phải sinh `code_verifier` ngẫu nhiên mới hoàn toàn và gắn `state` để chống CSRF.", "const verifier = base64Url(crypto.getRandomValues(new Uint8Array(32)));\nconst challenge = base64Url(await crypto.subtle.digest('SHA-256', encode(verifier)));", "#oauth #baomat #typescript"),
            ("python", "Chống lỗ hổng SSRF khi server đi fetch webhook từ URL người dùng nhập: phân giải DNS trước rồi chặn toàn bộ dải IP nội bộ (`127.0.0.0/8`, `169.254.169.254`).", "ip = ipaddress.ip_address(socket.gethostbyname(parsed.hostname))\nif ip.is_private or ip.is_loopback or ip.is_link_local:\n    raise ValueError('Chan dia chi noi bo')", "#security #baomat #python"),

            ("python", "Thử nghiệm RAG trên kho tài liệu nội bộ: kết hợp tìm kiếm từ khóa BM25 với vector search qua công thức Reciprocal Rank Fusion kéo Recall@5 từ 68% lên 89%.", "def rrf_score(ranks: list[int], k: int = 60) -> float:\n    return sum(1.0 / (k + r) for r in ranks)", "#ai #rag #llm #python"),
            ("python", "Chạy thử `qwen2.5-coder:7b` local qua Ollama để tóm tắt diff PR tự động — trả JSON có cấu trúc mất chưa tới 1.8 giây trên card 12GB VRAM.", "resp = requests.post('http://localhost:11434/api/generate', json={\n    'model': 'qwen2.5-coder:7b', 'prompt': diff_prompt, 'format': 'json', 'stream': False\n})", "#ai #llm #python #congnghe"),
            ("python", "Fix lỗi loss vọt lên NaN khi fine-tune PyTorch mixed-precision bằng cách bật gradient clipping (`max_norm=1.0`) và chuyển qua BF16.", "torch.nn.utils.clip_grad_norm_(model.parameters(), max_norm=1.0)\noptimizer.step()\noptimizer.zero_grad(set_to_none=True)", "#ai #python #fixbug"),
            ("python", "Script nhỏ tụi mình hay chạy để đo p50, p95, p99 trước mỗi đợt release — xem trung bình cộng dễ bị đánh lừa bởi mấy request trúng cache lắm.", "samples.sort()\np50 = samples[int(len(samples) * 0.50)]\np95 = samples[int(len(samples) * 0.95)]\np99 = samples[int(len(samples) * 0.99)]", "#python #performance #testing"),

            ("rust", "Tránh giữ `std::sync::Mutex` qua điểm `.await` trong Tokio nhé mọi người — mình vừa đổi sang channel `mpsc` có giới hạn là hết hẳn lỗi khựng executor.", "tokio::select! {\n    _ = heartbeat.tick() => { tx.send(Frame::Ping).await?; }\n    Some(cmd) = rx.recv() => { handle_command(cmd).await?; }\n}", "#rust #systemdesign #fixbug"),
            ("rust", "So sánh parse JSON kiểu zero-copy với deserialize toàn bộ trong Rust: chỉ đọc đúng trường `event_type` giúp giảm tới 78% lượt cấp phát bộ nhớ.", "#[derive(serde::Deserialize)]\nstruct Envelope<'a> { event_type: &'a str, #[serde(borrow)] payload: &'a serde_json::value::RawValue }", "#rust #toiuu #cleancode"),
            ("cpp", "Lỗi kinh điển trong C++20 hay gặp lúc review code: trả về `std::string_view` trỏ vào biến tạm `std::string`, biên dịch `-O2` vẫn chạy mà bật ASan lên là báo lỗi ngay.", "// Nen tra ve std::string khi tao chuoi moi\nstd::string build_cache_key(std::string_view prefix, int id) {\n    return std::format(\"{}:{}\", prefix, id);\n}", "#cpp #debugging #kinhnghiem"),
            ("javascript", "Kinh nghiệm làm WebRTC: lúc tắt cuộc gọi mà chỉ `.close()` `RTCPeerConnection` quên `.stop()` từng `MediaStreamTrack` là đèn camera trên laptop vẫn sáng trưng.", "localStream?.getTracks().forEach(track => track.stop());\npeerConnection?.close();\npeerConnection = null;", "#webrtc #javascript #fixbug"),

            ("typescript", "Dẹp được 90% ca Playwright test chập chờn trên CI sau khi bỏ hết `waitForTimeout(1000)` và chuyển sang chờ đúng API response trả về.", "await Promise.all([\n  page.waitForResponse(r => r.url().includes('/api/posts') && r.status() === 200),\n  page.getByRole('button', { name: 'Publish' }).click(),\n]);", "#playwright #testing #typescript"),
            ("csharp", "Mẹo viết integration test với Oracle 26ai Free trong xUnit: mỗi class test tự tạo một schema riêng rồi `DROP USER ... CASCADE` lúc dọn dẹp để chạy song song không đụng nhau.", "var schema = $\"MINET_TEST_{Guid.NewGuid():N}\"[..27].ToUpperInvariant();\n// Migrate, chay test tren Oracle that, roi DROP USER ... CASCADE trong DisposeAsync", "#testing #dotnet #oracle"),
            ("dart", "Widget test mà mock hết HTTP đôi khi bỏ sót lỗi đổi tên field JSON từ backend. Thêm bài test parse file fixture thật giúp bắt được lỗi đổi `totalCount` trước khi lên prod.", "test('PagedPosts parse dung du lieu server', () {\n  final page = PagedPosts.fromJson(fixtureMap);\n  expect(page.totalCount, greaterThan(0));\n  expect(page.hasMore, isTrue);\n});", "#flutter #testing #dart"),

            ("bash", "Thói quen nhỏ giúp tốc độ review PR của team tăng gấp đôi: luôn kèm 2-3 dòng lệnh kiểm chứng và ảnh chụp trước/sau vào phần mô tả PR.", "git diff --stat origin/main...HEAD\ndotnet test --filter Category=Fast", "#codereview #kinhnghiem #cleancode")
        };

        private static readonly string[] CodePostClosers =
        {
            "",
            "\nTeam các bạn thường xử lý case này theo hướng nào?",
            "\nAnh em nào cần bảng số liệu benchmark chi tiết cứ nhắn mình gửi nhé.",
            "\nMất nguyên buổi tối mới tìm ra nguyên nhân, note lại đây cho đỡ quên.",
            "\nAi có cách viết gọn hơn nữa góp ý giúp mình với!"
        };

        // 36 repo thực tế trên GitHub
        private static readonly (string FullName, string Desc, string Lang, int Stars, int Forks)[] RepoTemplates =
        {
            ("dotnet/aspnetcore", "ASP.NET Core is a cross-platform .NET framework for building modern cloud-based web applications.", "C#", 36400, 10500),
            ("dotnet/efcore", "EF Core is a modern object-database mapper for .NET.", "C#", 13900, 3200),
            ("flutter/flutter", "Flutter makes it easy and fast to build beautiful apps for mobile and beyond.", "Dart", 168500, 28200),
            ("facebook/react", "The library for web and native user interfaces.", "JavaScript", 232000, 47500),
            ("vercel/next.js", "The React Framework for the Web.", "TypeScript", 129500, 27700),
            ("prisma/prisma", "Next-generation ORM for Node.js & TypeScript | PostgreSQL, MySQL, SQL Server, SQLite.", "TypeScript", 41200, 1700),
            ("postgres/postgres", "Mirror of the official PostgreSQL GIT repository.", "C", 17100, 4800),
            ("docker/compose", "Define and run multi-container applications with Docker.", "Go", 34800, 5400),
            ("prometheus/prometheus", "The Prometheus monitoring system and time series database.", "Go", 57400, 9400),
            ("langchain-ai/langchain", "Build context-aware reasoning applications and RAG pipelines.", "Python", 101500, 16400),
            ("ollama/ollama", "Get up and running with Llama 3, Qwen, DeepSeek, and other local LLMs.", "Go", 118000, 9500),
            ("microsoft/playwright", "Playwright is a framework for Web Testing and Automation across Chromium, Firefox, and WebKit.", "TypeScript", 69800, 3900),
            ("grafana/grafana", "The open and composable observability and data visualization platform.", "TypeScript", 66500, 12400),
            ("nginx/nginx", "The official NGINX Open Source repository.", "C", 25900, 7200),
            ("supabase/supabase", "The open source Firebase alternative built on PostgreSQL.", "TypeScript", 78900, 7800),
            ("vitejs/vite", "Next generation frontend tooling. It's fast!", "TypeScript", 71200, 6500),
            ("tailwindlabs/tailwindcss", "A utility-first CSS framework for rapid UI development.", "CSS", 85800, 4400),
            ("fastapi/fastapi", "FastAPI framework, high performance, easy to learn, fast to code, ready for production.", "Python", 81600, 7050),
            ("tokio-rs/tokio", "A runtime for writing reliable asynchronous applications with Rust.", "Rust", 28300, 2680),
            ("microsoft/TypeScript", "TypeScript is a superset of JavaScript that compiles to clean JavaScript output.", "TypeScript", 102800, 12800),
            ("golang/go", "The Go programming language.", "Go", 126000, 17900),
            ("redis/redis", "In-memory database that persists on disk for fast caching, streams, and pub/sub.", "C", 68100, 24000),
            ("kubernetes/kubernetes", "Production-Grade Container Scheduling and Management.", "Go", 112800, 40300),
            ("JetBrains/kotlin", "The Kotlin Programming Language.", "Kotlin", 49900, 5880),
            ("spring-projects/spring-boot", "Spring Boot helps you to create Spring-powered, production-grade applications.", "Java", 76200, 40900),
            ("nestjs/nest", "A progressive Node.js framework for building efficient, scalable enterprise server-side apps.", "TypeScript", 69400, 7750),
            ("sveltejs/svelte", "Web development for the rest of us.", "JavaScript", 81500, 4400),
            ("oven-sh/bun", "Incredibly fast JavaScript runtime, bundler, test runner, and package manager.", "TypeScript", 76400, 2950),
            ("denoland/deno", "A modern runtime for JavaScript and TypeScript.", "Rust", 101200, 5550),
            ("hashicorp/terraform", "Terraform enables you to safely and predictably create, change, and improve infrastructure.", "Go", 44200, 9700),
            ("apache/kafka", "Mirror of Apache Kafka — distributed event streaming platform.", "Java", 29500, 14100),
            ("elastic/elasticsearch", "Free and Open Source, Distributed, RESTful Search Engine.", "Java", 71400, 24900),
            ("pytorch/pytorch", "Tensors and Dynamic neural networks in Python with strong GPU acceleration.", "Python", 87200, 23400),
            ("huggingface/transformers", "State-of-the-art Machine Learning for PyTorch, TensorFlow, and JAX.", "Python", 139000, 27900),
            ("vitest-dev/vitest", "Next generation testing framework powered by Vite.", "TypeScript", 13900, 1300),
            ("biomejs/biome", "A toolchain of the web — ultra-fast formatter and linter written in Rust.", "Rust", 17400, 560)
        };

        // Chia sẻ repo với hashtag đa dạng (KHÔNG lặp cứng #opensource #github ở mọi bài -> trending tự nhiên)
        private static readonly (string Angle, string ExtraTags)[] RepoShareAngles =
        {
            ("Chiều nay ngồi đọc source code của {0}, cách họ tổ chức pipeline xử lý request và bắt lỗi rất đáng học hỏi.", "#chiase #cleancode"),
            ("Mới chuyển một service nội bộ sang {0}. Cài đặt mất nửa buổi mà thời gian chạy CI giảm hẳn.", "#congnghe #toiuu"),
            ("Bạn nào đang làm đồ án hoặc build sản phẩm thực tế quý này thì {0} vẫn là repo rất đáng tham khảo.", "#doan #tailieu"),
            ("So sánh 3 thư viện xong tụi mình chốt dùng {0} — phần tài liệu và hướng dẫn migrate viết quá kỹ.", "#kinhnghiem #chiase"),
            ("Team mới áp dụng {0} sprint vừa rồi, giảm được một nửa code rườm rà. Nhớ chỉnh timeout mặc định khi bỏ vào Docker nhé.", "#devops #laptrinh"),
            ("Muốn học tư duy thiết kế kiến trúc chuẩn chỉnh thì cứ vào đọc các PR gần đây của {0}, rất nhiều bài học thực tế.", "#hethong #hoctap"),
            ("Benchmark thử {0} ở máy cá nhân so với stack cũ — lượng RAM tiêu thụ khi chịu tải cao gọn hơn hẳn.", "#performance #toiuu"),
            ("Chia sẻ lại {0} cho mấy bạn hôm trước hỏi bộ công cụ tụi mình dùng làm template đồ án tốt nghiệp.", "#doan #devviet"),
            ("Quá nể đội ngũ maintainer của {0}, bản cập nhật mới nhất vá đúng 2 lỗi khó chịu mà tụi mình phải lách mấy tháng nay.", "#opensource #congnghe"),
            ("Cuối tuần rảnh ngồi trace thử cách {0} xử lý backpressure và graceful shutdown lúc quá tải.", "#systemdesign #kinhnghiem"),
            ("Xóa được 2 đoạn script tự chế hay lỗi vặt để thay bằng {0}. Đúng là xóa bớt code vẫn là cách refactor sướng nhất.", "#cleancode #fixbug"),
            ("Có ai đang theo dõi roadmap bản mới của {0} không? Thấy mấy cải tiến cho DX nhìn hứa hẹn phết.", "#github #congnghe")
        };

        // 36 bài thảo luận / tâm sự / Q&A / postmortem tiếng Việt tự nhiên
        private static readonly (string Content, string Tags, bool CanAttachImage)[] PublicDiscussionTemplates =
        {
            ("Quan điểm cá nhân: nhiều team nhảy sang microservices hơi sớm khi nghiệp vụ chưa đủ lớn. Một Modular Monolith chia module rõ ràng với 1 database đánh index chuẩn vẫn dễ bảo trì hơn 10 service rời rạc.", "#systemdesign #hethong #cleancode", false),
            ("Hỏi đáp anh em làm API cho app mobile: khi mạng 4G chập chờn thì mọi người chọn phân trang kiểu cursor (`afterId`/`beforeId`) hay dùng ETag + delta sync? Mình đang làm màn chat cần ổn định.", "#hethong #flutter #dotnet #chiase", false),
            ("Rút kinh nghiệm sau sự cố hôm nay: một job dọn dữ liệu thiếu điều kiện `WHERE` không phải lỗi của cá nhân nào — đó là lỗi thiếu integration test và thiếu chốt chặn số dòng xóa tối đa.", "#kinhnghiem #devops #testing #tamsu", true),
            ("Vừa rà soát lại độ tương phản màu (WCAG AA) cho cả Light Mode và Dark Mode trên màn hình 390px. Mấy dòng timestamp màu xám trên nền tin nhắn xanh rất dễ bị chìm nếu không chỉnh kỹ.", "#a11y #css #congnghe", true),
            ("So sánh nhanh sau 6 tháng dùng cả Playwright và Cypress: khả năng mở nhiều tab test WebSocket/WebRTC cùng trace viewer của Playwright khiến cả team QA chuyển hẳn sang dùng luôn.", "#playwright #testing #typescript", false),
            ("Mẹo review code giúp team bớt căng thẳng hẳn: mấy lỗi format nhỏ thì gắn nhãn `nit:`, còn góp ý sửa kiến trúc thì giải thích rõ *tại sao* thay vì chỉ bảo sửa đi.", "#codereview #tamsu #cleancode", false),
            ("Đừng copy `DateTime.UtcNow` theo thói quen mà không kiểm tra schema DB đang lưu giờ gì nhé anh em. Nhất quán một chuẩn thời gian xuyên suốt cả dự án quan trọng hơn nhiều.", "#dotnet #sql #fixbug", false),
            ("Nhật ký dev: vừa xử lý xong vụ gọi audio/video WebRTC 1:1 tự nối lại mượt mà khi rớt Wi-Fi vài giây bằng cách giữ lease tạm thời thay vì ngắt cuộc gọi ngay lập tức.", "#webrtc #flutter #dotnet #laptrinh", true),
            ("Nhắc nhẹ mấy bạn mới làm backend: tuyệt đối không cache response lỗi 403 hoặc 429 rate-limit từ API bên thứ 3 (như GitHub)! Dính 1 phát là cả hệ thống bị khóa theo 15 phút luôn.", "#laptrinh #fixbug #kinhnghiem", false),
            ("So sánh Redis với `IMemoryCache` tích hợp sẵn: dự án chạy 1 node cứ bắt đầu với `IMemoryCache` qua interface rõ ràng, khi nào scale nhiều server hẵng thêm Redis đỡ tốn công vận hành.", "#redis #systemdesign #dotnet", false),
            ("Hỏi anh em làm AI: mọi người đánh giá độ ảo giác (hallucination) của RAG trong CI bằng cách nào cho đỡ tốn tiền API? Mình đang tính dựng bộ test chấm điểm bằng Ollama local.", "#ai #rag #llm #testing", false),
            ("Nhắc trước khi chạy migration lớn: thêm cột `NOT NULL` có giá trị mặc định trên bảng vài chục triệu dòng vẫn có thể khóa ghi tùy phiên bản DB. Nhớ test trên bản sao staging trước!", "#sql #postgres #devops", false),
            ("Thay hết mấy chỗ `SELECT *` trong trang thống kê Admin bằng DTO chỉ lấy đúng cột cần dùng và `CountAsync()`. Thời gian tải trang tụt từ 620ms xuống còn 85ms.", "#sql #toiuu #dotnet", true),
            ("Mọi người tổ chức state trong Flutter thế nào khi một màn hình vừa có phân trang REST, vừa có nút like phản hồi tức thì, vừa nhận tin nhắn SignalR realtime? Chia sẻ góc nhìn với mình nhé.", "#flutter #dart #hoctap", false),
            ("Checklist bảo mật tụi mình luôn kiểm tra trước khi deploy: CSP header, `X-Content-Type-Options: nosniff`, kiểm tra magic bytes file upload, rate limit đăng nhập và tuyệt đối không lộ secret trong git.", "#security #baomat #devops", false),
            ("Tối ưu cache khi build Docker: luôn `COPY *.csproj` / `package-lock.json` để restore gói trước rồi mới copy toàn bộ source code. Team mình tiết kiệm được cả tiếng chờ CI mỗi ngày.", "#docker #devops #toiuu", false),
            ("3 năm code Rust tay ngang, điều giá trị nhất mình học được để áp dụng ngược lại cho C# và TypeScript không phải tốc độ — mà là tư duy rõ ràng về vòng đời dữ liệu và xử lý lỗi.", "#rust #tamsu #cleancode", false),
            ("Góc nhìn tuyển dụng IT: một buổi ngồi debug chung 45 phút trên một PR đang lỗi cho thấy thực lực ứng viên rõ gấp 10 lần mấy bài đảo cây nhị phân trên bảng trắng.", "#phongvan #tamsu #kinhnghiem", false),
            ("Mới viết tool đo độ trễ local cho 5 API chính — p95 dao động khoảng 53ms đến 141ms trên Oracle 26ai Free. Ghi lại làm mốc chuẩn để sau thêm tính năng không bị chậm đi.", "#performance #testing #dotnet", true),
            ("Nếu endpoint hủy đăng ký push notification trên mobile không kiểm tra số thứ tự tăng dần, một request mạng chậm từ phiên đăng nhập cũ có thể vô tình xóa nhầm token của máy mới.", "#security #hethong #fixbug", false),
            ("Kinh nghiệm làm Frontend: thay vì đồng bộ giá trị qua 3 cái `useEffect` chồng chéo, hãy tính toán trực tiếp lúc render. Nửa số lỗi nháy giao diện của team biến mất nhờ xóa bớt state thừa.", "#react #typescript #cleancode", false),
            ("Vừa hoàn thiện điều hướng bàn phím, nhãn ARIA và modal `<dialog>` đồng bộ cho toàn bộ trang quản trị Admin. Không còn hộp thoại alert mặc định nào của trình duyệt nữa.", "#a11y #javascript #congnghe", true),
            ("Bài học Kubernetes: đừng bao giờ bỏ trống `resources.requests` và `limits`, và nhớ cấu hình `PodDisruptionBudget` trước khi bật tự động scale node.", "#kubernetes #devops #kinhnghiem", false),
            ("Hỏi đáp: team quy mô vừa và nhỏ thì mọi người chọn bộ giám sát nào? Đang cân nhắc giữa Prometheus + Grafana + Loki với giải pháp OpenTelemetry trọn gói.", "#devops #hethong #congnghe", false),
            ("Chiến thắng nhỏ hôm nay: xử lý triệt để lỗi N+1 query trong worker gửi Weekly Digest bằng cách gộp toàn bộ ngôn ngữ lập trình của user trong đúng 2 câu SQL.", "#sql #dotnet #toiuu", false),
            ("Lý do không nên lấy mỗi ID tự tăng làm cursor phân trang nếu sort theo ngày: các bản ghi seed cùng lúc trùng timestamp rất dễ bị nhảy dòng nếu không kèm `(DateCreated DESC, Id DESC)`.", "#sql #systemdesign #fixbug", false),
            ("Thử nghiệm chạy bộ test Web JS bằng Bun so với Node 22 — thời gian khởi động nhanh thấy rõ, nhưng trên CI vẫn giữ Node LTS để đảm bảo đồng nhất môi trường.", "#javascript #typescript #testing", false),
            ("Debug CORS trên máy cá nhân: nhớ là `http://localhost:8080` và `http://127.0.0.1:8080` bị trình duyệt tính là 2 origin khác nhau nhé! Và đừng bao giờ bật `AllowAnyOrigin()` chung với `AllowCredentials()`.", "#baomat #fixbug #kinhnghiem", false),
            ("Nguyên tắc kiến trúc giữ team sống khỏe: không bao giờ trả trực tiếp Entity của EF Core ra ngoài API, luôn map sang DTO riêng để tránh vòng lặp serialize và lộ cột nhạy cảm.", "#dotnet #cleancode #systemdesign", true),
            ("Ai đang chuyển từ REST polling sang SignalR / WebSocket lưu ý: hãy coi sự kiện realtime là tín hiệu báo mới, luôn giữ API HTTP lấy dữ liệu bù mỗi khi rớt mạng nối lại.", "#systemdesign #flutter #dotnet", false),
            ("Chuyện nghề QA: có con bug chỉ rụng sau 17h chiều giờ Việt Nam vì test dùng `DateTime.Today` còn DB lưu UTC. Đổi sang mock thời gian qua `TimeProvider` là test chạy ổn định 100%.", "#testing #fixbug #dotnet", false),
            ("Hệ sinh thái Python dạo này làm nhanh thật sự — bộ `uv` + `ruff` + FastAPI + Pydantic v2 dựng xong một microservice có type check rõ ràng trong chớp mắt.", "#python #devops #congnghe", false),
            ("Thay vì tranh luận tabs hay spaces trong bình luận PR, cứ gắn Biome hoặc Prettier vào pre-commit hook để dành thời gian bàn về logic và bảo mật.", "#codereview #cleancode #typescript", false),
            ("Hoàn thiện tính năng chạm để zoom ảnh toàn màn hình và xem bình luận trực tiếp trong chi tiết bài viết trên Flutter. Chăm chút mấy tiểu tiết UX làm app mượt hẳn.", "#flutter #congnghe #dart", true),
            ("Nhắc nhở thiết kế DB: unique index ghép cặp như `(UserId, RepoFullName)` hay `(ConversationId, UserId)` là chốt chặn cuối cùng chống lỗi user bấm đúp gửi 2 request cùng lúc.", "#sql #postgres #hethong", false),
            ("Tâm sự nghề dev: cách giúp mình lên level nhanh nhất hồi còn junior là xung phong nhận những con bug chập chờn khó chịu nhất, viết báo cáo rõ nguyên nhân rồi sửa dứt điểm.", "#tamsu #kinhnghiem #devviet", false)
        };

        private static readonly string[] PrivateNoteTemplates =
        {
            "Ghi chú kiến trúc riêng: chỉ cân nhắc thêm Redis backplane cho SignalR khi chuyển từ 1 server lên nhiều node. Cần đo RAM trước khi chốt. #systemdesign #redis",
            "Checklist phát hành app mobile: kiểm tra notification channel trên Android thật, deep link `minet://auth/callback` và ký keystore release. #flutter #hoctap",
            "Rút kinh nghiệm sprint: tách PR lớn thành PR migration DB + PR service + PR giao diện để đồng đội review kỹ và nhanh hơn. #codereview #kinhnghiem",
            "Tự kiểm tra bảo mật: rà lại `dotnet user-secrets` trước khi lên staging và kiểm tra giới hạn tần suất gọi `/api/auth/forgot-password`. #baomat #security",
            "Ghi chú tối ưu query: đo `STATISTICS IO` cho `/api/search` khi dữ liệu tăng để xem có cần thêm Full-Text Index không. #sql #toiuu",
            "Tài liệu ôn phỏng vấn hệ thống: consistent hashing, Raft, các mức cô lập giao dịch SQL (MVCC) và kiểm soát nghẽn TCP. #phongvan #hethong",
            "Checklist dựng TURN server cho WebRTC: gia hạn chứng chỉ TLS cho coturn, cấu hình HMAC tạm thời và test gọi qua mạng 4G thực tế. #webrtc #devops",
            "Nhật ký thử nghiệm RAG với Ollama: so sánh chunk size 512 và 1024 với 15% overlap trên kho tài liệu kỹ thuật tiếng Việt. #ai #rag",
            "Danh sách dọn nợ kỹ thuật: thay nốt mấy hàm JS popup cũ trong Razor bằng native `<dialog>` cho đồng nhất giao diện. #javascript #cleancode",
            "Bản nháp quy trình trực sự cố: bổ sung câu lệnh `sqlcmd` kiểm tra khóa bảng và cách lấy dump thread pool Kestrel khi gặp 503. #devops #kinhnghiem",
            "Ghi chú hiệu năng Flutter Web: đo dung lượng shader CanvasKit khi khởi động và lazy-load bộ highlight code. #flutter #toiuu",
            "Ghi chú học tập: so sánh cơ chế cân bằng lại consumer group của Kafka với quorum queue của RabbitMQ. #systemdesign #java"
        };

        // 36 bình luận IT tiếng Việt có chiều sâu (trade-off, tối ưu, edge case)
        private static readonly string[] TechnicalComments =
        {
            "Lưu ý một điểm đánh đổi của `AsSplitQuery()`: dưới mức cô lập Read Committed, nếu có transaction khác ghi chen giữa 2 câu SELECT thì dữ liệu con có thể lệch nhẹ trừ khi bọc trong snapshot.",
            "Bạn đã đo thử lượng cấp phát bộ nhớ lúc tải cao chưa? Bên mình đổi `.ToList()` trong vòng lặp nóng sang `ArrayPool<T>` giảm được tầm 30% thời gian dừng GC.",
            "Tháng trước team mình cũng dính y chang deadlock này! Sắp xếp thứ tự ID tăng dần trước khi khóa `DBMS_LOCK` là hết hẳn khóa chéo.",
            "Bài viết rất thực tế. Nhưng nếu client gửi request xong bị rớt mạng trước khi nhận HTTP 200 thì sao? Dùng thêm Idempotency Key giúp tránh tạo trùng dữ liệu đấy.",
            "Bạn có so sánh dung lượng index tăng thêm khi nhét nhiều cột vào `INCLUDE` không? Với bảng ghi nhiều tụi mình chỉ giữ tối đa 2-3 cột nhẹ thôi.",
            "Truyền `CancellationToken` xuyên suốt đúng là cứu cánh, hồi trước bên mình bị treo đống connection SQL chỉ vì user bấm back liên tục lúc đang search.",
            "Bên app Flutter tụi mình kết hợp `RepaintBoundary` với chỉnh `cacheExtent` hợp lý giúp máy Android cấu hình thấp cuộn mượt hơn hẳn.",
            "Cho mình hỏi edge case của keyset pagination: nếu trang Admin cần nhảy thẳng tới trang số 15 thì bạn xử lý sao, hay chỉ dùng keyset cho cuộn vô hạn?",
            "Mẹo thêm cho anh em dùng Docker: nhớ tạo `USER` không phải root ở stage cuối để lỡ có lỗ hổng cũng không bị chiếm quyền hệ thống.",
            "Bên mình test thử RRF hybrid search với cross-encoder reranker — RRF ăn được tầm 85% độ chính xác mà độ trễ lại thấp hơn nhiều.",
            "Đồng ý hai tay chuyện tránh `OFFSET` trên bảng lớn. Có đánh index đi nữa mà `OFFSET 100000` thì DB vẫn phải duyệt bỏ 100 nghìn dòng.",
            "Trường hợp mở 2 tab trình duyệt cùng một tài khoản thì xử lý thế nào bạn? Bên mình phải thêm biến đếm `sessionEpoch` để response đăng xuất cũ không đá nhầm phiên mới.",
            "Kiểm tra magic bytes chuẩn quá! Team mình còn xóa luôn metadata EXIF của ảnh đại diện lúc upload để tránh lộ tọa độ GPS của người dùng.",
            "Trên PostgreSQL 16+ chạy `EXPLAIN (ANALYZE, BUFFERS)` rất sướng, nhìn tỷ lệ shared hit vs read biết ngay đang nghẽn CPU hay nghẽn ổ đĩa.",
            "Một lưu ý nhỏ với `OPTION (RECOMPILE)`: rất hợp cho query tìm kiếm phức tạp ít gọi, nhưng tránh đặt lên API chạy 1.000+ RPS kẻo CPU biên dịch plan tăng vọt.",
            "Bên Safari tụi mình cũng từng dính lỗi kẹt đèn camera WebRTC! Phải gọi `track.stop()` rồi gán thêm `video.srcObject = null` mới nhả phần cứng hẳn.",
            "Bạn thử chạy Playwright kèm cờ `--repeat-each=20` ở máy cá nhân xem, cách đó bắt mấy test chập chờn trước khi merge cực hiệu quả.",
            "Quá chuẩn vụ `minmax(0, 1fr)`. Hầu hết lỗi tràn khung CSS Grid mình từng sửa đều do `1fr` mặc định tương đương `minmax(auto, 1fr)`.",
            "Nếu dùng khóa single-flight trên Redis, nhớ đặt TTL khóa ngắn hơn HTTP timeout và xóa khóa bằng Lua script so sánh giá trị để không xóa nhầm khóa của request sau.",
            "Với Kubernetes readiness probe, bên mình giữ `/health/live` thật nhẹ không đụng DB, chỉ kiểm tra SQL/Redis ở `/health/ready` để tránh pod bị restart dây chuyền.",
            "Team mình mới chuyển monorepo từ ESLint + Prettier sang Biome tuần trước — bước lint trên CI tụt từ 48 giây xuống còn chưa tới 2 giây.",
            "Bạn xử lý tương thích ngược thế nào khi app mobile bản cũ chưa kịp cập nhật? Tụi mình giữ nguyên tắc chỉ thêm field mới chứ không đổi tên hay xóa field cũ trong DTO.",
            "Khoan, `flatMapLatest` chỉ bỏ qua kết quả cũ hay hủy luôn socket HTTP đang chạy vậy? Gắn thêm CancelToken của Dio nữa là tiết kiệm băng thông cho server luôn.",
            "Tư duy postmortem rất hay. Mỗi lần gặp sự cố xong viết thêm 1 regression test và thêm ràng buộc DB là hệ thống chắc chắn lên từng ngày.",
            "Tụi mình từng bị lỗi lệch đồng hồ JWT giữa các container cho tới khi chỉnh `ClockSkew = TimeSpan.FromMinutes(1)` và đồng bộ NTP.",
            "Kinh nghiệm HikariCP chuẩn đét. Tắt thêm `spring.jpa.open-in-view=false` còn giúp phát hiện sớm mấy chỗ N+1 query ẩn khi review code.",
            "Chạy `qwen2.5-coder:7b` bản Q4_K_M với context 16k ăn hết bao nhiêu VRAM vậy bạn? Đang tính thử trên con laptop 8GB VRAM ở nhà.",
            "Nhớ kèm header `Vary: Origin` mỗi khi trả về `Access-Control-Allow-Origin` động nhé, không là proxy/CDN cache nhầm CORS giữa các domain đấy.",
            "Cache theo hash file lock trên CI đúng là chân ái, hóa đơn runner tháng đầu tiên của team mình giảm gần 35%.",
            "Trong Rust/Tokio thì chỉ nên dùng `tokio::sync::Mutex` khi tranh chấp rất thấp; tách hẳn sang mô hình actor nhắn tin qua channel sạch hơn nhiều.",
            "Hỏi nhỏ chút: bạn bật `AsNoTracking()` mặc định cho cả DbContext hay chỉ gắn ở từng câu truy vấn đọc? Team mình chọn gắn từng chỗ cho an toàn.",
            "Đánh unique index ghép cặp đúng là cứu tinh cho mấy nút Like/Favorite trên app mobile lúc người dùng bấm liên tiếp 2 cái.",
            "Rất ủng hộ việc gắn nhãn `nit:` hay `blocking:` trong PR. Giảm hẳn cảm giác khó chịu khi review code qua lại giữa các thành viên.",
            "Bạn đã thử benchmark `System.Text.Json` source generator cho mấy DTO này chưa? Bỏ qua reflection giúp container khởi động nhanh hơn tầm 120ms.",
            "Lúc thêm ràng buộc `NOT NULL` trên Postgres bảng lớn, tạo `CHECK (col IS NOT NULL) NOT VALID` trước rồi validate sau sẽ không bị khóa ghi toàn bảng.",
            "Bắt lỗi `event.target.closest(...)` quá chuẩn! Gắn listener ở cấp `document` còn giúp nút vẫn chạy bình thường sau khi AJAX thay đổi một phần DOM."
        };

        // 15 kịch bản hội thoại DM IT tiếng Việt khớp với CallLog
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
            ("API `/api/notifications` vừa đo thử với bộ dữ liệu 100 user mất tới 480ms, bạn rảnh không mình xem chung execution plan?",
             "Mình vừa chạy `STATISTICS IO` — nó đang quét toàn bảng `Notifications` vì cột `IsRead` chưa nằm ở đầu index.",
             "Vậy để thêm composite index `(UserId, IsRead, DateCreated)` rồi benchmark lại xem p95 tụt còn bao nhiêu.",
             "Ngon rồi! p95 từ 480ms tụt thẳng xuống 44ms luôn. Mình đẩy PR migration ngay đây."),
            ("Hệ thống vừa báo deadlock SQL Server khi 2 máy gọi `/api/devices/register` trùng đúng 1 mili-giây.",
             "Kiểm tra lại thứ tự khóa bảng xem — nếu một luồng khóa `DeviceTokens` trước bảng fence dưới mức Serializable là dính deadlock ngay.",
             "Gọi nhanh 5 phút để thống nhất khóa đúng một chiều `Users -> Fence -> DeviceTokens` nhé.",
             "Vừa bắn thử 50 luồng đăng ký đồng thời, 0 deadlock và các request cũ bị chặn 409 chuẩn chỉnh."),
            ("Theo bạn `/api/conversations/{id}/messages` nên giữ phân trang `skip/take` hay dùng cursor `beforeId`/`afterId`?",
             "Chắc chắn dùng cursor `beforeId`/`afterId` chứ, dùng `skip/take` đang lướt mà có tin nhắn mới tới là bị nhảy trùng dòng ngay.",
             "Hợp lý! Gọi âm thanh nhanh chốt hợp đồng `throughId` để bên Flutter đồng bộ lúc mất kết nối nhé.",
             "Chốt xong xuôi, mình đã cập nhật `ChatRepository` và chạy pass hết bộ test rồi."),
            ("Trang Explore bị GitHub chặn rate-limit nữa rồi, hay `GitHubService` đang cache nhầm cả response 429?",
             "Mình kiểm tra rồi, nó chỉ cache HTTP 200 thôi, lỗi do lúc cache vừa hết hạn có nhiều người bấm cùng lúc nên bắn nhiều request ra ngoài.",
             "Để mình thêm `SemaphoreSlim` theo từng bộ lọc để chỉ cho 1 request đi gọi GitHub thôi.",
             "Test bắn 20 request song song mà chỉ có đúng 1 lượt gọi ra GitHub API. Ngon lành!"),
            ("Build bản Flutter Web release bị cảnh báo `BuildContext` across async gaps ở màn hình `CreateStorySheet`.",
             "Thêm dòng `if (!mounted) return;` ngay sau lệnh `await` upload ảnh, rồi chạy `dart analyze` kiểm tra lại nhé.",
             "Hết cảnh báo rồi! Tiện gọi video nhanh mình demo luôn tính năng zoom ảnh toàn màn hình mới làm.",
             "Zoom mượt thật sự, bộ `flutter test` cũng xanh toàn bộ rồi!"),
            ("Báo lỗi nhẹ: màn hình Settings trên điện thoại 390px bị tràn ngang tầm 24px với cái số đếm chuông thông báo đè lên icon.",
             "Mình đang soi CSS đây — file `tailwind.css` biên dịch sẵn không có mấy class như `min-w-[18px]` nên badge bị lệch.",
             "Gọi nhanh xem qua bản sửa trong `site.css` cả Light Mode lẫn Dark Mode trước khi mình commit nhé.",
             "Cả giao diện sáng, tối và màn hình 390px đều gọn gàng, hết sạch tràn ngang rồi."),
            ("Docker build trên staging tốn gần 8 phút vì mỗi lần sửa 1 dòng code là `dotnet restore` chạy lại từ đầu.",
             "Tách bước copy `MiNet.sln` và các file `.csproj` lên trước để `dotnet restore`, rồi mới `COPY . .` ở dưới.",
             "À với trên Kubernetes mình trỏ readiness probe vào `/health/ready` thay vì `/health/live` đúng không?",
             "Đúng rồi! Readiness kiểm tra kết nối SQL còn liveness giữ thật nhẹ. Giờ build còn chưa tới 2 phút."),
            ("Test E2E Playwright trên CI thỉnh thoảng rụng, có vẻ nó bấm nút Gửi trước khi SignalR kịp join vào phòng chat.",
             "Bỏ mấy chỗ `sleep` cứng đi, đổi sang chờ đúng trạng thái kết nối xanh hoặc response `/chatHub/negotiate` 200.",
             "Chuẩn bài. Vào gọi nhanh mình chia sẻ màn hình xem file trace zip của lần chạy lỗi hôm qua nhé.",
             "Chạy lặp lại 10 lần liên tiếp không rụng phát nào nữa. Merge PR ổn định test thôi!"),
            ("Bạn review giúp mình PR bổ sung `Content-Security-Policy` và kiểm tra magic bytes lúc upload ảnh nhé.",
             "Đã xem qua CSP header — ổn áp rồi, nhớ kiểm tra `connect-src` có mở `ws:`/`wss:` cho 3 hub SignalR chưa nhé.",
             "May bạn nhắc! Gọi nhanh trao đổi thêm mấy case xoay vòng refresh token JWT cho chắc ăn.",
             "Đã approve và merge! Bộ test bảo mật với upload ảnh giả đều pass sạch."),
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
             "Đã gắn hết ticket lên bảng sprint và cập nhật tài liệu vận hành. Phối hợp quá ăn ý!")
        };

        // 9 Group Chat chuyên ngành IT bằng tiếng Việt (số lượng nhóm tự nhiên, không tròn 10)
        private static readonly (string Title, string Welcome, string[] Messages)[] GroupChatScripts =
        {
            (BulkMarkerGroupTitle,
             "Chào mừng đến với Hội Backend .NET & Oracle — nơi trao đổi ASP.NET Core, EF Core, Oracle 26ai và tối ưu API.",
             new[]
             {
                 "Nhắc anh em: trước khi merge nhớ chạy `dotnet build MiNet.sln -c Release` và soi lại câu query EF Core sinh ra nhé.",
                 "Vừa đẩy bản tối ưu split-query cho `PostsService`, độ trễ p95 của `/api/feed` trên Oracle 26ai tụt xuống dưới 100ms rồi.",
                 "Lưu ý nhẹ: `GET /api/calls/history` bắt buộc truyền `?conversationId=` và có kiểm tra quyền thành viên trong DB.",
                 "Có ai đo thử hiệu năng `ExecuteUpdateAsync` so với load entity lên rồi update khi đánh dấu đã đọc hàng loạt chưa?",
                 "`ExecuteUpdateAsync` không phải track 200 object vào RAM nên thời gian xử lý read-all nhanh gấp 4 lần luôn."
             }),
            ("Team Flutter & Mobile VN",
             "Kênh trao đổi Flutter, Dart, tối ưu giao diện mobile và đồng bộ realtime qua SignalR.",
             new[]
             {
                 "Toàn bộ 308 bài test widget và tích hợp bên Flutter đều xanh sau khi nối xong `CallHistorySheet` vào phòng chat 1:1.",
                 "Nhớ luôn kiểm tra `if (!mounted) return;` sau mọi lệnh `await` để không bị crash khi người dùng thoát màn hình sớm.",
                 "`flutter test` và `dart analyze` hiện tại sạch bóng 0 cảnh báo trên toàn bộ thư mục `MiNet.Mobile`.",
                 "Đã chỉnh lại độ tương phản chữ giờ gửi và trạng thái `Seen` trên bong bóng chat màu xanh cho dễ đọc hơn hẳn.",
                 "Tuần này thử đo thêm RAM của CanvasKit khi cuộn danh sách dài có nhiều ảnh story và code block."
             }),
            ("Cộng đồng Frontend & UI/UX",
             "Chia sẻ về CSS hệ thống, chuẩn Accessibility (WCAG), React/TypeScript và trải nghiệm người dùng.",
             new[]
             {
                 "Đã thay toàn bộ 7 hộp thoại `confirm()` mặc định của trình duyệt bằng `<dialog id='minet-confirm-dialog'>` tự thiết kế.",
                 "Chú ý file `tailwind.css` build sẵn không có mấy class tự chế như `min-w-[18px]`, các style quan trọng cứ viết thẳng vào `site.css`.",
                 "Kiểm tra giao diện 390px trên điện thoại cho Home, Favorites, Chat và Settings: không còn bị tràn ngang chỗ nào.",
                 "Icon chuông SVG vẽ trực tiếp nhìn sắc nét cả ở chế độ Sáng lẫn Tối mà không phụ thuộc CDN bên ngoài.",
                 "Gửi anh em checklist kiểm tra tương phản màu và phím Tab trước khi chốt giao diện."
             }),
            ("AI, RAG & Dữ liệu",
             "Thảo luận về Python, hệ thống RAG, chạy LLM local bằng Ollama và phân tích dữ liệu SQL.",
             new[]
             {
                 "Thử kết hợp BM25 với vector search trên tài liệu kỹ thuật: độ phủ Recall@5 tăng từ 68% lên 89%.",
                 "Có bạn nào chạy `qwen2.5-coder:7b` local qua Ollama để tóm tắt PR chưa? Tốc độ phản hồi khá ấn tượng.",
                 "Vừa thêm index tổng hợp cho trang thống kê Admin, biểu đồ tăng trưởng theo tuần load dưới 35ms.",
                 "Nhắc nhau luôn log p50/p95/p99 thay vì lấy trung bình cộng khi đánh giá tốc độ LLM hoặc database.",
                 "Mình đẩy script benchmark local lên rồi, ai cần đo lại độ trễ API trên bộ dữ liệu mẫu cứ lấy về chạy."
             }),
            ("DevOps, Docker & Hạ tầng",
             "Nơi bàn về Docker, Kubernetes, GitHub Actions CI/CD, Nginx và giám sát hệ thống.",
             new[]
             {
                 "Đổi sang Alpine + multi-stage build giúp Docker image API tụt từ 410MB xuống còn 118MB.",
                 "Đã trỏ readiness probe của K8s vào `/health/ready` để kiểm tra SQL sẵn sàng, còn `/health/live` giữ thật gọn.",
                 "Cache gói NuGet và Flutter pub theo hash file lock giúp CI chạy nhanh hơn 60% so với trước.",
                 "Đã kiểm tra lại header `Upgrade` và `Connection` trên Nginx cho cả 3 hub SignalR: `/chatHub`, `/notificationHub`, `/callHub`.",
                 "Mẫu dashboard Prometheus + Grafana theo dõi p95 HTTP và số kết nối WebSocket đang chạy ổn định."
             }),
            ("Bảo mật & An toàn thông tin",
             "Trao đổi về OAuth2/PKCE, JWT, CSP headers, kiểm soát truy cập và rà soát chuẩn OWASP.",
             new[]
             {
                 "PolicyScheme `HubCookieOrBearer` tách biệt hoàn toàn Cookie và JWT Bearer trên 3 SignalR hub khi chạy chung localhost.",
                 "Kiểm tra magic bytes của file ảnh upload đã chặn được các file giả mạo phần mở rộng với HTTP 400.",
                 "Nhắc chung: tuyệt đối không đưa JWT key hay OAuth secret vào `appsettings.json`, chỉ lưu ở `dotnet user-secrets`.",
                 "Cơ chế xóa token push notification đa thiết bị đã nâng fence SHA-256 kèm khóa `DBMS_LOCK` + `MERGE INTO`.",
                 "Hoàn tất rà soát OWASP: rate limit đăng nhập, chống CSRF trên form MVC và header CSP đều đang bật."
             }),
            ("Rust, C++ & Hệ thống",
             "Kênh dành cho lập trình hệ thống, Tokio async, quản lý bộ nhớ và truyền thông WebRTC.",
             new[]
             {
                 "Hết hẳn lỗi nghẽn executor Tokio sau khi bỏ `Mutex` dùng chung để chuyển sang truyền tin qua kênh `mpsc`.",
                 "Đã kiểm chứng tắt sạch track camera/mic WebRTC khi cúp máy hoặc đóng tab (`pagehide`).",
                 "Cơ chế giới hạn thời gian giữ kết nối tạm thời khi rớt mạng giúp cuộc gọi tự kết thúc sạch sẽ nếu không có heartbeat.",
                 "Chạy thử Biome (viết bằng Rust) để lint 200 file JS/TS: tốn đúng 180 mili-giây!",
                 "Tip cho anh em C++20: luôn bật ASan và UBSan trên CI để bắt sớm lỗi trỏ vùng nhớ tạm `std::string_view`."
             }),
            ("QA Automation & Kiểm thử",
             "Chia sẻ kinh nghiệm viết xUnit, Playwright E2E, Flutter test và kiểm tra hồi quy trước khi phát hành.",
             new[]
             {
                 "Mọi PR đều kiểm tra đủ 401 khi chưa đăng nhập, 403 khi sai chủ sở hữu và đối chiếu trực tiếp dữ liệu SQL.",
                 "Xóa sạch các lệnh chờ cứng `sleep` trong Playwright giúp 10 lần chạy liên tiếp pass cả 10 không chập chờn.",
                 "Mỗi class test dùng một schema Oracle riêng nên chạy song song không bao giờ đụng migration.",
                 "Hôm nay vừa chạy kiểm tra toàn bộ 100 tài khoản qua REST API và Web MVC đều pass 100%.",
                 "Nhớ dọn dẹp refresh token test và dữ liệu tạm sau khi chạy xong kiểm thử tự động nhé."
             }),
            ("Mã nguồn mở & Công cụ Dev",
             "Chia sẻ các repo GitHub hay ho, công cụ CLI mới và kinh nghiệm đóng góp Open Source.",
             new[]
             {
                 "Thuật toán Rising Fast tính sao tăng theo ngày tuổi giúp tìm được nhiều dự án mới cực chất trên Explore.",
                 "Vừa share `microsoft/playwright` và `oven-sh/bun` lên feed, nút bookmark repo lưu lại xem sau rất tiện.",
                 "Không bao giờ cache response lỗi 403/429 từ GitHub API để hệ thống tự phục hồi ngay khi hết giới hạn.",
                 "Worker Weekly Digest gom ngôn ngữ lập trình của user trong 2 câu SQL để gợi ý repo đúng gu từng người.",
                 "Anh em có tool CLI hoặc thư viện mã nguồn mở nào hay cứ thả link vào đây nhé!"
             })
        };

        public static async Task SeedBulkUsersDatasetAsync(
            AppDbContext db,
            UserManager<User> userManager,
            RoleManager<IdentityRole<int>> roleManager)
        {
            await DbInitializer.SeedUsersAndRolesAsync(userManager, roleManager, includeDemoUsers: true);

            var rng = new Random(20261217);
            var now = DateTime.Now;
            var bulkUsers = new List<User>(BulkUserCount);

            // 1. Ensure user1@gmail.com .. user100@gmail.com exist, are active, have unique names,
            //    unique GitHub avatars (dev-avatar-001.jpg .. dev-avatar-100.jpg), and share BulkSeedPassword.
            for (int i = 1; i <= BulkUserCount; i++)
            {
                var email = $"user{i}@gmail.com";
                var user = await userManager.FindByEmailAsync(email);
                var displayName = BuildUniqueDeveloperName(i);
                var bio = RolesAndBios[(i - 1) % RolesAndBios.Length];
                var uniqueAvatar = $"/images/profilePictures/dev-avatar-{i:D3}.jpg";
                var gitHubLogin = $"minet-dev-{i:D3}";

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
                        GitHubSyncedAt = now.AddHours(-i),
                        EmailConfirmed = true,
                        IsDeleted = false,
                        DateCreated = now.AddDays(-(BulkUserCount + 3 + (i % 45)))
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
                    if (!string.Equals(user.Bio, bio, StringComparison.Ordinal))
                    {
                        user.Bio = bio;
                        changed = true;
                    }
                    // Assign a unique non-repeating avatar to every user (preserving custom uploaded ones not in seed/default pools)
                    if (string.IsNullOrWhiteSpace(user.ProfilePictureUrl) ||
                        user.ProfilePictureUrl == "/images/avatar/user.png" ||
                        user.ProfilePictureUrl.Contains("dev-avatar-") ||
                        user.ProfilePictureUrl == "/images/profilePictures/44363259-a151-47f3-92a8-829ea42f6682.jpeg" ||
                        user.ProfilePictureUrl == "/images/profilePictures/70ab16fb-4d29-4fbd-abe7-356816d3b022.png")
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
                        user.GitHubSyncedAt = now.AddHours(-i);
                        changed = true;
                    }
                    if (!user.DateCreated.HasValue) { user.DateCreated = now.AddDays(-(BulkUserCount + 1 - i)); changed = true; }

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
                        {
                            var errors = string.Join("; ", resetResult.Errors.Select(e => e.Description));
                            throw new InvalidOperationException($"Failed to sync password for {email}: {errors}");
                        }
                    }
                }

                if (!await userManager.IsInRoleAsync(user, AppRoles.User))
                {
                    await userManager.AddToRoleAsync(user, AppRoles.User);
                }

                var claims = await userManager.GetClaimsAsync(user);
                var fullNameClaim = claims.FirstOrDefault(c => c.Type == CustomClaim.FullName);
                if (fullNameClaim == null)
                {
                    await userManager.AddClaimAsync(user, new Claim(CustomClaim.FullName, user.Name));
                }
                else if (!string.Equals(fullNameClaim.Value, user.Name, StringComparison.Ordinal))
                {
                    await userManager.ReplaceClaimAsync(user, fullNameClaim, new Claim(CustomClaim.FullName, user.Name));
                }

                bulkUsers.Add(user);
            }

            // 2. Ensure UserLanguages (2 to 4 languages per user for organic totals)
            var bulkUserIds = bulkUsers.Select(u => u.Id).ToHashSet();
            var existingLangPairs = (await db.UserLanguages
                .AsNoTracking()
                .Where(ul => bulkUserIds.Contains(ul.UserId))
                .Select(ul => new { ul.UserId, ul.Language })
                .ToListAsync())
                .Select(x => $"{x.UserId}:{x.Language.ToLowerInvariant()}")
                .ToHashSet();

            for (int idx = 0; idx < bulkUsers.Count; idx++)
            {
                var u = bulkUsers[idx];
                var langs = LanguageSets[idx % LanguageSets.Length];
                for (int l = 0; l < langs.Length; l++)
                {
                    var key = $"{u.Id}:{langs[l].ToLowerInvariant()}";
                    if (existingLangPairs.Add(key))
                    {
                        db.UserLanguages.Add(new UserLanguage
                        {
                            UserId = u.Id,
                            Language = langs[l],
                            RepoCount = Math.Max(1, 9 - l * 3 + rng.Next(0, 5))
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // Idempotency guard for bulk social/chat/call content
            if (await db.Conversations.AnyAsync(c => c.IsGroup && c.Title == BulkMarkerGroupTitle))
                return;

            // 3. Seed organic Posts (varied 2-4 posts per user, unique post images 001..045, Vietnamese IT captions)
            var publicPostsByUser = new List<Post>[BulkUserCount];
            var allPublicPosts = new List<Post>(280);
            var pendingRepoShares = new List<(Post Post, (string FullName, string Desc, string Lang, int Stars, int Forks) Repo)>();
            var hashtagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            int nextPostImageIdx = 1;
            const int maxUniquePostImages = 45;

            for (int idx = 0; idx < bulkUsers.Count; idx++)
            {
                var user = bulkUsers[idx];
                publicPostsByUser[idx] = new List<Post>(4);

                // Post A: Code snippet / bugfix / postmortem (100% of users get at least 1 code post)
                var codeTpl = CodePostTemplates[(idx * 3 + rng.Next(0, 5)) % CodePostTemplates.Length];
                var closer = CodePostClosers[rng.Next(0, CodePostClosers.Length)];
                var createdA = now.AddHours(-rng.Next(2, 220)).AddMinutes(-rng.Next(1, 59));
                string? imgA = (nextPostImageIdx <= maxUniquePostImages && idx % 4 == 0)
                    ? $"/images/posts/dev-post-{nextPostImageIdx++:D3}.jpg"
                    : null;

                var postA = new Post
                {
                    UserId = user.Id,
                    Content = $"{codeTpl.Lead} {codeTpl.Tags}\n```{codeTpl.LangTag}\n{codeTpl.Code}\n```{closer}",
                    ImageUrl = imgA,
                    Language = PostLanguage.Normalize(codeTpl.LangTag),
                    IsPrivate = false,
                    IsDeleted = false,
                    NrOfReports = 0,
                    DateCreated = createdA,
                    DateUpdate = createdA
                };
                db.Posts.Add(postA);
                publicPostsByUser[idx].Add(postA);
                allPublicPosts.Add(postA);
                AccumulateHashtags(postA.Content, hashtagCounts);

                // Post B: GitHub RepoShare (~63% of users share a repo -> organic non-round count!)
                if (idx % 3 != 2 || rng.Next(0, 4) == 0)
                {
                    var repo = RepoTemplates[(idx * 7 + rng.Next(0, 3)) % RepoTemplates.Length];
                    var shareTpl = RepoShareAngles[(idx + rng.Next(0, RepoShareAngles.Length)) % RepoShareAngles.Length];
                    var normalizedRepoLang = PostLanguage.Normalize(repo.Lang) ?? "laptrinh";
                    var createdB = now.AddHours(-rng.Next(4, 240)).AddMinutes(-rng.Next(1, 59));
                    var postB = new Post
                    {
                        UserId = user.Id,
                        Content = $"{string.Format(shareTpl.Angle, repo.FullName)} {shareTpl.ExtraTags} #{normalizedRepoLang}",
                        Language = PostLanguage.Normalize(repo.Lang),
                        IsPrivate = false,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdB,
                        DateUpdate = createdB
                    };
                    db.Posts.Add(postB);
                    publicPostsByUser[idx].Add(postB);
                    allPublicPosts.Add(postB);
                    pendingRepoShares.Add((postB, repo));
                    AccumulateHashtags(postB.Content, hashtagCounts);
                }

                // Post C: Public Vietnamese IT discussion / Q&A / devlog (most users)
                if (idx % 5 != 4)
                {
                    var disc = PublicDiscussionTemplates[(idx * 5 + rng.Next(0, 7)) % PublicDiscussionTemplates.Length];
                    var createdC = now.AddHours(-rng.Next(6, 260)).AddMinutes(-rng.Next(1, 59));
                    string? imgC = (nextPostImageIdx <= maxUniquePostImages && (disc.CanAttachImage || idx % 5 == 1))
                        ? $"/images/posts/dev-post-{nextPostImageIdx++:D3}.jpg"
                        : null;

                    var postC = new Post
                    {
                        UserId = user.Id,
                        Content = $"{disc.Content} {disc.Tags}",
                        ImageUrl = imgC,
                        Language = null,
                        IsPrivate = false,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdC,
                        DateUpdate = createdC
                    };
                    db.Posts.Add(postC);
                    publicPostsByUser[idx].Add(postC);
                    allPublicPosts.Add(postC);
                    AccumulateHashtags(postC.Content, hashtagCounts);
                }

                // Post D: Private engineering notes (~27% of users)
                if (idx % 4 == 1 || rng.Next(0, 8) == 0)
                {
                    var note = PrivateNoteTemplates[rng.Next(0, PrivateNoteTemplates.Length)];
                    var createdD = now.AddHours(-rng.Next(10, 300)).AddMinutes(-rng.Next(1, 59));
                    db.Posts.Add(new Post
                    {
                        UserId = user.Id,
                        Content = note,
                        ImageUrl = null,
                        Language = null,
                        IsPrivate = true,
                        IsDeleted = false,
                        NrOfReports = 0,
                        DateCreated = createdD,
                        DateUpdate = createdD
                    });
                }
            }
            await db.SaveChangesAsync();

            // 4. Attach PostRepoShares
            foreach (var (post, repo) in pendingRepoShares)
            {
                db.PostRepoShares.Add(new PostRepoShare
                {
                    PostId = post.Id,
                    RepoFullName = repo.FullName,
                    RepoHtmlUrl = $"https://github.com/{repo.FullName}",
                    OwnerAvatarUrl = "https://avatars.githubusercontent.com/u/9919?v=4",
                    Description = repo.Desc,
                    Language = repo.Lang,
                    Stars = repo.Stars,
                    Forks = repo.Forks,
                    DateCreated = post.DateCreated
                });
            }

            // 5. Upsert Hashtags (with organic counts)
            var existingHashtags = await db.Hashtags.ToDictionaryAsync(h => h.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var kv in hashtagCounts)
            {
                if (existingHashtags.TryGetValue(kv.Key, out var existing))
                {
                    existing.Count += kv.Value;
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

            // 6. Organic Likes (0..11 per post), Comments (0..5 per post), Favorites (1..3 per user), RepoBookmarks (1..4 per user)
            var likeKeys = new HashSet<string>();
            var favKeys = new HashSet<string>();
            foreach (var post in allPublicPosts)
            {
                int likeTarget = rng.Next(0, 12);
                for (int l = 0; l < likeTarget; l++)
                {
                    var liker = bulkUsers[rng.Next(0, BulkUserCount)];
                    if (liker.Id != post.UserId && likeKeys.Add($"{post.Id}:{liker.Id}"))
                    {
                        db.Likes.Add(new Like { PostId = post.Id, UserId = liker.Id });
                    }
                }

                int commentTarget = rng.Next(0, 5);
                for (int c = 0; c < commentTarget; c++)
                {
                    var commenter = bulkUsers[rng.Next(0, BulkUserCount)];
                    if (commenter.Id == post.UserId) continue;
                    var commentTime = post.DateCreated.AddMinutes(rng.Next(5, 180));
                    if (commentTime > now) commentTime = now.AddMinutes(-rng.Next(1, 30));
                    db.Comments.Add(new Comment
                    {
                        PostId = post.Id,
                        UserId = commenter.Id,
                        Content = TechnicalComments[rng.Next(0, TechnicalComments.Length)],
                        DateCreated = commentTime,
                        DateUpdated = commentTime
                    });
                }
            }

            var existingBookmarks = (await db.RepoBookmarks
                .AsNoTracking()
                .Where(b => bulkUserIds.Contains(b.UserId))
                .Select(b => new { b.UserId, b.RepoFullName })
                .ToListAsync())
                .Select(x => $"{x.UserId}:{x.RepoFullName.ToLowerInvariant()}")
                .ToHashSet();

            for (int idx = 0; idx < bulkUsers.Count; idx++)
            {
                var actor = bulkUsers[idx];

                // 1 to 3 Favorites per user (using post[0] which is never reported so always visible)
                int favCount = rng.Next(1, 4);
                for (int f = 0; f < favCount; f++)
                {
                    var targetIdx = (idx + f * 7 + 1) % BulkUserCount;
                    var targetPost = publicPostsByUser[targetIdx][0];
                    if (favKeys.Add($"{targetPost.Id}:{actor.Id}"))
                    {
                        db.Favorites.Add(new Favorite
                        {
                            PostId = targetPost.Id,
                            UserId = actor.Id,
                            DateCreated = now.AddHours(-rng.Next(1, 48))
                        });
                    }
                }

                // 1 to 4 Repo Bookmarks per user
                int bmCount = rng.Next(1, 5);
                for (int b = 0; b < bmCount; b++)
                {
                    var repo = RepoTemplates[rng.Next(0, RepoTemplates.Length)];
                    var bkKey = $"{actor.Id}:{repo.FullName.ToLowerInvariant()}";
                    if (existingBookmarks.Add(bkKey))
                    {
                        db.RepoBookmarks.Add(new RepoBookmark
                        {
                            UserId = actor.Id,
                            RepoFullName = repo.FullName,
                            RepoHtmlUrl = $"https://github.com/{repo.FullName}",
                            OwnerAvatarUrl = "https://avatars.githubusercontent.com/u/9919?v=4",
                            Description = repo.Desc,
                            Language = repo.Lang,
                            Stars = repo.Stars,
                            DateCreated = now.AddHours(-rng.Next(1, 72))
                        });
                    }
                }
            }

            // 7. Controlled Reports (7 posts with 1-3 reports visible in Admin queue, 2 posts with 5 reports auto-hidden)
            var reportCandidates = allPublicPosts.Where(p => p != publicPostsByUser[0][0]).ToList();
            for (int r = 0; r < 9; r++)
            {
                var reportedPost = reportCandidates[(r * 17 + 5) % reportCandidates.Count];
                // Ensure we don't report anyone's [0] post that might be favorited
                if (publicPostsByUser.Any(list => list[0].Id == reportedPost.Id))
                    continue;
                int reportCount = r < 7 ? (r % 3) + 1 : 5;
                for (int rep = 0; rep < reportCount; rep++)
                {
                    var reporter = bulkUsers[(r * 11 + rep + 3) % BulkUserCount];
                    if (reporter.Id != reportedPost.UserId)
                    {
                        db.Reports.Add(new Report
                        {
                            PostId = reportedPost.Id,
                            UserId = reporter.Id,
                            DateCreated = now.AddMinutes(-(r * 19 + rep * 7 + 12))
                        });
                    }
                }
                reportedPost.NrOfReports = reportCount;
            }

            // 8. Active Stories: 31 unique stories (dev-story-001.jpg .. dev-story-031.jpg) from 31 distinct users
            const int uniqueStoryCount = 31;
            var storyUserOrder = Enumerable.Range(0, BulkUserCount).OrderBy(_ => rng.Next()).Take(uniqueStoryCount).ToList();
            for (int s = 0; s < uniqueStoryCount; s++)
            {
                var storyAuthor = bulkUsers[storyUserOrder[s]];
                db.Stories.Add(new Story
                {
                    UserId = storyAuthor.Id,
                    ImageUrl = $"/images/stories/dev-story-{s + 1:D3}.jpg",
                    DateCreated = now.AddMinutes(-rng.Next(10, 1380)),
                    IsDeleted = false
                });
            }

            // 9. Friendships (varied 2 to 6 friends per user) & FriendRequests
            var existingFriendPairs = (await db.Friendships
                .AsNoTracking()
                .Select(f => new { f.SenderId, f.ReceiverId })
                .ToListAsync())
                .Select(f => PairKey(f.SenderId, f.ReceiverId))
                .ToHashSet();

            var existingRequestPairs = (await db.FriendRequests
                .AsNoTracking()
                .Select(fr => new { fr.SenderId, fr.ReceiverId })
                .ToListAsync())
                .Select(fr => PairKey(fr.SenderId, fr.ReceiverId))
                .ToHashSet();

            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var u = bulkUsers[idx];
                int friendLinks = rng.Next(2, 5);
                for (int step = 1; step <= friendLinks; step++)
                {
                    var peer = bulkUsers[(idx + step * 3 + rng.Next(0, 2)) % BulkUserCount];
                    if (peer.Id == u.Id) continue;
                    var pk = PairKey(u.Id, peer.Id);
                    if (existingFriendPairs.Add(pk))
                    {
                        var friendedAt = now.AddDays(-rng.Next(2, 35));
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
                                DateCreated = friendedAt.AddHours(-2),
                                DateUpdated = friendedAt
                            });
                        }
                    }
                }

                // Every user gets at least 1 Pending request (find first non-friend peer)
                for (int offset = 13; offset < BulkUserCount; offset++)
                {
                    var pendingTarget = bulkUsers[(idx + offset) % BulkUserCount];
                    var pendingKey = PairKey(u.Id, pendingTarget.Id);
                    if (!existingFriendPairs.Contains(pendingKey) && existingRequestPairs.Add(pendingKey))
                    {
                        var reqTime = now.AddHours(-rng.Next(1, 24));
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

                if (idx % 6 == 0)
                {
                    var rejectedTarget = bulkUsers[(idx + 29) % BulkUserCount];
                    var rejKey = PairKey(u.Id, rejectedTarget.Id);
                    if (!existingFriendPairs.Contains(rejKey) && existingRequestPairs.Add(rejKey))
                    {
                        db.FriendRequests.Add(new FriendRequest
                        {
                            SenderId = u.Id,
                            ReceiverId = rejectedTarget.Id,
                            Status = FriendshipStatus.Rejected,
                            DateCreated = now.AddDays(-6),
                            DateUpdated = now.AddDays(-5)
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // 10. Conversations: every user has >=1 DM (total ~118 DMs, organic!) + 9 Group Chats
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

            var dmList = new List<(Conversation Conv, User UserA, User UserB)>(140);
            var newlyCreatedDms = new List<(Conversation Conv, User UserA, User UserB)>();

            // Base ring ensures every user has at least 1 DM; extra 23 DMs give organic count (~123 DMs)
            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var userA = bulkUsers[idx];
                var userB = bulkUsers[(idx + 1) % BulkUserCount];
                var key = PairKey(userA.Id, userB.Id);

                if (dmByPair.TryGetValue(key, out var existingDm))
                {
                    dmList.Add((existingDm, userA, userB));
                }
                else
                {
                    var dm = new Conversation
                    {
                        IsGroup = false,
                        DateCreated = now.AddDays(-rng.Next(5, 25)),
                        UpdatedAt = now.AddMinutes(-rng.Next(5, 300))
                    };
                    db.Conversations.Add(dm);
                    dmByPair[key] = dm;
                    dmList.Add((dm, userA, userB));
                    newlyCreatedDms.Add((dm, userA, userB));
                }

                if (idx % 4 == 1)
                {
                    var userC = bulkUsers[(idx + 7) % BulkUserCount];
                    var key2 = PairKey(userA.Id, userC.Id);
                    if (!dmByPair.ContainsKey(key2))
                    {
                        var dm2 = new Conversation
                        {
                            IsGroup = false,
                            DateCreated = now.AddDays(-rng.Next(3, 18)),
                            UpdatedAt = now.AddMinutes(-rng.Next(10, 400))
                        };
                        db.Conversations.Add(dm2);
                        dmByPair[key2] = dm2;
                        dmList.Add((dm2, userA, userC));
                        newlyCreatedDms.Add((dm2, userA, userC));
                    }
                }
            }

            var groupConversations = new List<(Conversation Conv, List<User> Members, int ScriptIdx)>(GroupChatScripts.Length);
            var groupCount = GroupChatScripts.Length;
            var groupMemberSets = Enumerable.Range(0, groupCount).Select(_ => new HashSet<int>()).ToArray();
            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                groupMemberSets[idx % groupCount].Add(idx);
                if (idx % 7 == 0)
                    groupMemberSets[(idx + 3) % groupCount].Add(idx);
            }
            for (int g = 0; g < groupCount; g++)
            {
                var members = groupMemberSets[g].OrderBy(i => i).Select(i => bulkUsers[i]).ToList();
                var group = new Conversation
                {
                    IsGroup = true,
                    Title = GroupChatScripts[g].Title,
                    DateCreated = now.AddDays(-(14 + g)),
                    UpdatedAt = now.AddMinutes(-(g * 11 + 7))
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
                for (int m = 0; m < members.Count; m++)
                {
                    db.ConversationMembers.Add(new ConversationMember
                    {
                        ConversationId = group.Id,
                        UserId = members[m].Id,
                        Role = m == 0 ? "Owner" : "Member",
                        IsMuted = m == members.Count - 1,
                        JoinedDate = group.DateCreated
                    });
                }
            }
            await db.SaveChangesAsync();

            // 11. Messages: Vietnamese IT DM scenarios & Group Chat discussions
            var dmLastMessages = new List<(Conversation Conv, User UserA, User UserB, Message FirstMsg, Message LastMsg)>(dmList.Count);
            for (int idx = 0; idx < dmList.Count; idx++)
            {
                var (dm, userA, userB) = dmList[idx];
                var script = DmChatScenarios[(idx + rng.Next(0, 3)) % DmChatScenarios.Length];
                var baseTime = now.AddHours(-rng.Next(2, 72));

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
                    DateSent = baseTime.AddMinutes(4),
                    DateEdited = idx % 3 == 0 ? baseTime.AddMinutes(5) : null
                };
                var m3 = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userA.Id,
                    Content = script.T3,
                    Type = MessageType.Text,
                    DateSent = baseTime.AddMinutes(9)
                };
                var m4 = new Message
                {
                    ConversationId = dm.Id,
                    SenderId = userB.Id,
                    Content = script.T4,
                    Type = MessageType.Text,
                    DateSent = baseTime.AddMinutes(22)
                };
                db.Messages.AddRange(m1, m2, m3, m4);
                dmLastMessages.Add((dm, userA, userB, m1, m4));
            }

            foreach (var (group, members, scriptIdx) in groupConversations)
            {
                var script = GroupChatScripts[scriptIdx];
                var baseTime = now.AddHours(-rng.Next(8, 24));
                db.Messages.Add(new Message
                {
                    ConversationId = group.Id,
                    SenderId = members[0].Id,
                    Content = script.Welcome,
                    Type = MessageType.System,
                    DateSent = baseTime
                });
                for (int k = 0; k < script.Messages.Length; k++)
                {
                    var sender = members[(k + 1) % members.Count];
                    db.Messages.Add(new Message
                    {
                        ConversationId = group.Id,
                        SenderId = sender.Id,
                        Content = script.Messages[k],
                        Type = MessageType.Text,
                        DateSent = baseTime.AddMinutes((k + 1) * 19)
                    });
                }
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
            }

            // 12. CallSessions (1 to 3 calls per DM -> organic total, never round 200)
            var createdCalls = new List<(CallSession Call, Conversation Dm)>(dmList.Count * 2);
            for (int idx = 0; idx < dmList.Count; idx++)
            {
                var (dm, userA, userB) = dmList[idx];

                var c1Start = now.AddHours(-rng.Next(2, 48)).AddMinutes(12);
                var c1Connected = c1Start.AddSeconds(6);
                var c1Ended = c1Connected.AddSeconds(55 + rng.Next(10, 420));
                var call1 = new CallSession
                {
                    ConversationId = dm.Id,
                    InitiatedByUserId = userA.Id,
                    Kind = idx % 2 == 0 ? CallKind.Audio : CallKind.Video,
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

                if (idx % 3 != 2 || rng.Next(0, 2) == 0)
                {
                    var c2Start = now.AddMinutes(-rng.Next(20, 900));
                    var outcomeKind = rng.Next(0, 4);
                    CallSessionStatus c2Status;
                    string c2Reason;
                    DateTime? c2Connected = null;
                    DateTime c2Ended;
                    CallParticipantStatus calleeStatus;

                    switch (outcomeKind)
                    {
                        case 0:
                            c2Status = CallSessionStatus.Ended;
                            c2Reason = "ended";
                            c2Connected = c2Start.AddSeconds(5);
                            c2Ended = c2Connected.Value.AddSeconds(rng.Next(45, 240));
                            calleeStatus = CallParticipantStatus.Left;
                            break;
                        case 1:
                            c2Status = CallSessionStatus.Missed;
                            c2Reason = "missed";
                            c2Ended = c2Start.AddSeconds(40);
                            calleeStatus = CallParticipantStatus.TimedOut;
                            break;
                        case 2:
                            c2Status = CallSessionStatus.Declined;
                            c2Reason = "declined";
                            c2Ended = c2Start.AddSeconds(9);
                            calleeStatus = CallParticipantStatus.Declined;
                            break;
                        default:
                            c2Status = CallSessionStatus.Cancelled;
                            c2Reason = "cancelled";
                            c2Ended = c2Start.AddSeconds(12);
                            calleeStatus = CallParticipantStatus.Invited;
                            break;
                    }

                    var call2 = new CallSession
                    {
                        ConversationId = dm.Id,
                        InitiatedByUserId = userB.Id,
                        Kind = idx % 2 == 0 ? CallKind.Video : CallKind.Audio,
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
                {
                    dm.UpdatedAt = call.EndedAt.Value;
                }
            }

            // 13. Notifications (4 to 7 per user in Vietnamese -> organic total)
            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var recipient = bulkUsers[idx];
                var actor = bulkUsers[(idx + 1) % BulkUserCount];
                var senderReq = bulkUsers[(idx + BulkUserCount - 13) % BulkUserCount];
                var ownPost = publicPostsByUser[idx][0];

                db.Notifications.AddRange(
                    new Notification
                    {
                        UserId = recipient.Id,
                        Type = NotificationType.Like,
                        PostId = ownPost.Id,
                        Message = $"{actor.Name} đã thích bài viết của bạn",
                        IsRead = rng.Next(0, 3) == 0,
                        DateCreated = now.AddMinutes(-rng.Next(5, 180)),
                        DateUpdated = now.AddMinutes(-rng.Next(1, 30))
                    },
                    new Notification
                    {
                        UserId = recipient.Id,
                        Type = NotificationType.Comment,
                        PostId = ownPost.Id,
                        Message = $"{actor.Name} đã bình luận về bài viết của bạn",
                        IsRead = false,
                        DateCreated = now.AddMinutes(-rng.Next(10, 240)),
                        DateUpdated = now.AddMinutes(-rng.Next(5, 60))
                    },
                    new Notification
                    {
                        UserId = recipient.Id,
                        Type = NotificationType.Favorite,
                        PostId = ownPost.Id,
                        Message = $"{actor.Name} đã lưu bài viết của bạn vào mục yêu thích",
                        IsRead = true,
                        DateCreated = now.AddHours(-rng.Next(2, 12)),
                        DateUpdated = now.AddHours(-1)
                    },
                    new Notification
                    {
                        UserId = recipient.Id,
                        Type = NotificationType.FriendRequest,
                        Message = $"{senderReq.Name} đã gửi cho bạn lời mời kết bạn",
                        IsRead = false,
                        DateCreated = now.AddHours(-rng.Next(1, 8)),
                        DateUpdated = now.AddHours(-1)
                    });

                if (idx % 2 == 0 || rng.Next(0, 3) == 0)
                {
                    db.Notifications.Add(new Notification
                    {
                        UserId = recipient.Id,
                        Type = idx % 2 == 0 ? NotificationType.FriendRequestApproved : NotificationType.WeeklyDigest,
                        Message = idx % 2 == 0
                            ? $"{actor.Name} đã chấp nhận lời mời kết bạn của bạn"
                            : "Bản tin tổng hợp GitHub hàng tuần của bạn đã sẵn sàng!",
                        IsRead = true,
                        DateCreated = now.AddDays(-1),
                        DateUpdated = now.AddHours(-10)
                    });
                }
            }

            // 14. DeviceTokens + DeviceTokenRegistrationFences (1 or 2 per user -> organic total)
            var existingTokens = (await db.DeviceTokens.AsNoTracking().Select(d => d.Token).ToListAsync()).ToHashSet(StringComparer.Ordinal);
            var existingFences = (await db.DeviceTokenRegistrationFences.AsNoTracking().Select(f => f.TokenHash).ToListAsync()).ToHashSet(StringComparer.Ordinal);

            for (int idx = 0; idx < BulkUserCount; idx++)
            {
                var u = bulkUsers[idx];
                int tokenCount = idx % 7 == 0 ? 2 : 1;
                for (int t = 0; t < tokenCount; t++)
                {
                    var token = $"minet-bulk-device-token-user-{idx + 1:D3}-d{t + 1}";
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
                        db.DeviceTokens.Add(new DeviceToken
                        {
                            UserId = u.Id,
                            Token = token,
                            Platform = (idx + t) % 2 == 0 ? "android" : "ios",
                            DeviceName = (idx + t) % 2 == 0 ? $"Pixel 9 ({u.Name})" : $"iPhone 16 ({u.Name})",
                            DateCreated = now.AddDays(-rng.Next(3, 14)),
                            LastUsedAt = now.AddMinutes(-rng.Next(5, 300)),
                            RegistrationSequence = 1L
                        });
                    }
                }
            }

            await db.SaveChangesAsync();
        }

        private static string BuildUniqueDeveloperName(int index)
        {
            var zero = index - 1;
            var first = FirstNames[zero % FirstNames.Length];
            var last = LastNames[(zero * 3 + zero / FirstNames.Length * 7) % LastNames.Length];
            if (zero < FirstNames.Length)
                return $"{first} {last}";
            var middle = MiddleNames[(zero - FirstNames.Length) % MiddleNames.Length];
            return $"{first} {middle} {last}";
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
