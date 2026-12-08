using MiNet.Data.Models;
using MiNet.Migrations;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MiNet.Data.Helpers
{
    public static class DbInitializer
    {
        public const string DemoSeedPassword = "Coding@1234?";
        private const string DemoGroupTitle = "MiNet Capstone Team";

        public static async Task SeedUsersAndRolesAsync(UserManager<User> userManager, RoleManager<IdentityRole<int>> roleManager,
            bool includeDemoUsers = false)
        {
            // Ensure every required role exists, including partially provisioned databases.
            foreach (var roleName in AppRoles.All)
            {
                if (!await roleManager.RoleExistsAsync(roleName))
                {
                    var createdRole = await roleManager.CreateAsync(new IdentityRole<int>(roleName));
                    if (!createdRole.Succeeded)
                        throw new InvalidOperationException("Unable to initialize application roles.");
                }
            }

            // Known demo accounts are only allowed when the Development host explicitly opts in.
            if (includeDemoUsers && !userManager.Users.Any(n => !string.IsNullOrEmpty(n.Email)))
            {
                var now = DateTime.Now;
                var newUser = new User()
                {
                    UserName = "Tuan.Tran",
                    Email = "user@gmail.com",
                    Name = "User",
                    ProfilePictureUrl = "/images/avatar/user.png",
                    EmailConfirmed = true,
                    DateCreated = now
                };

                var result = await userManager.CreateAsync(newUser, DemoSeedPassword);
                if (result.Succeeded)
                    await userManager.AddToRoleAsync(newUser, AppRoles.User);


                var newAdmin = new User()
                {
                    UserName = "admin.admin",
                    Email = "admin@gmail.com",
                    Name = "Admin",
                    ProfilePictureUrl = "/images/avatar/user.png",
                    EmailConfirmed = true,
                    DateCreated = now
                };

                var resultNewAdmin = await userManager.CreateAsync(newAdmin, DemoSeedPassword);
                if (resultNewAdmin.Succeeded)
                    await userManager.AddToRoleAsync(newAdmin, AppRoles.Admin);
            }
        }

        /// <summary>
        /// Idempotent Development-only demo dataset for defense walkthroughs (DEF-02):
        /// 8 developer accounts across stacks, 32 posts (text, code, repo shares, private, hashtags),
        /// friendships/requests, DM + group chats, notifications, and 2 controlled reported posts.
        /// Never called outside Development + explicit SeedDemoDataset=true opt-in.
        /// </summary>
        public static async Task SeedDemoDatasetAsync(
            AppDbContext db,
            UserManager<User> userManager,
            RoleManager<IdentityRole<int>> roleManager)
        {
            await SeedUsersAndRolesAsync(userManager, roleManager, includeDemoUsers: true);

            var now = DateTime.Now;
            var demoProfiles = new (string Email, string UserName, string Name, string Bio, string[] Languages, int DaysAgo)[]
            {
                ("demo.alice@minet.dev", "alice.dev", "Alice Nguyen", "Backend engineer working with ASP.NET Core, EF Core, and SQL Server.", new[] { "C#", "SQL", "TypeScript" }, 75),
                ("demo.bob@minet.dev", "bob.flutter", "Bob Tran", "Cross-platform mobile developer building Flutter + SignalR apps.", new[] { "Dart", "Kotlin", "C#" }, 60),
                ("demo.carol@minet.dev", "carol.web", "Carol Le", "Frontend architect focused on accessibility, CSS systems, and WebRTC.", new[] { "TypeScript", "JavaScript", "CSS" }, 45),
                ("demo.david@minet.dev", "david.py", "David Pham", "Data & ML engineer exploring FastAPI, PyTorch, and distributed pipelines.", new[] { "Python", "SQL", "Go" }, 38),
                ("demo.eva@minet.dev", "eva.rust", "Eva Vo", "Systems programmer interested in Rust, networking, and observability.", new[] { "Rust", "Go", "C++" }, 28),
                ("demo.frank@minet.dev", "frank.ops", "Frank Do", "DevOps & security specialist hardening containers and CI/CD pipelines.", new[] { "Go", "Shell", "Python" }, 19),
                ("demo.grace@minet.dev", "grace.qa", "Grace Bui", "QA automation lead writing Playwright, xUnit, and Flutter widget tests.", new[] { "C#", "Dart", "TypeScript" }, 10),
                ("demo.henry@minet.dev", "henry.oss", "Henry Dang", "Open-source maintainer curating developer tools and GitHub templates.", new[] { "TypeScript", "Rust", "Python" }, 3)
            };

            var demoUsers = new List<User>(demoProfiles.Length);
            foreach (var p in demoProfiles)
            {
                var existing = await userManager.FindByEmailAsync(p.Email);
                if (existing == null)
                {
                    existing = new User
                    {
                        UserName = p.UserName,
                        Email = p.Email,
                        Name = p.Name,
                        Bio = p.Bio,
                        ProfilePictureUrl = "/images/avatar/user.png",
                        EmailConfirmed = true,
                        DateCreated = now.AddDays(-p.DaysAgo)
                    };
                    var created = await userManager.CreateAsync(existing, DemoSeedPassword);
                    if (!created.Succeeded)
                        throw new InvalidOperationException($"Failed to seed demo user {p.Email}.");
                    await userManager.AddToRoleAsync(existing, AppRoles.User);
                }

                demoUsers.Add(existing);

                var existingLangs = await db.UserLanguages
                    .Where(ul => ul.UserId == existing.Id)
                    .Select(ul => ul.Language)
                    .ToListAsync();

                for (int i = 0; i < p.Languages.Length; i++)
                {
                    if (!existingLangs.Contains(p.Languages[i], StringComparer.OrdinalIgnoreCase))
                    {
                        db.UserLanguages.Add(new UserLanguage
                        {
                            UserId = existing.Id,
                            Language = p.Languages[i],
                            RepoCount = Math.Max(1, 6 - i * 2)
                        });
                    }
                }
            }
            await db.SaveChangesAsync();

            // Idempotency guard for content: if the demo group conversation already exists, dataset is seeded.
            if (await db.Conversations.AnyAsync(c => c.IsGroup && c.Title == DemoGroupTitle))
                return;

            var alice = demoUsers[0];
            var bob = demoUsers[1];
            var carol = demoUsers[2];
            var david = demoUsers[3];
            var eva = demoUsers[4];
            var frank = demoUsers[5];
            var grace = demoUsers[6];
            var henry = demoUsers[7];

            // 1. Seed 32 posts (text, fenced code blocks, repo shares, private posts, hashtags)
            var postTemplates = new (User Author, string Content, string? Language, bool IsPrivate, int HoursAgo, (string FullName, string Desc, string Lang, int Stars, int Forks)? Repo)[]
            {
                (alice, "Just upgraded our API to .NET 10 LTS and tuned EF Core split queries for the feed. #dotnet #efcore #backend\n```csharp\nvar items = await db.Posts.AsNoTracking().AsSplitQuery().Take(20).ToListAsync();\n```", "C#", false, 120, null),
                (bob, "Sharing a clean pattern for Flutter ChangeNotifier + SignalR reconnect without duplicate messages. #flutter #signalr #mobile\n```dart\nFuture<void> syncGap(int afterId) async => await repo.getMessages(afterId: afterId);\n```", "Dart", false, 114, null),
                (carol, "Finished auditing WCAG AA contrast across Light and Dark modes on desktop and 390px mobile viewports. #css #a11y #web", "CSS", false, 108, null),
                (david, "Benchmarking SQL Server index coverage on Notifications and Feed queries — p95 dropped under 170ms locally. #sql #performance #database", "SQL", false, 102, null),
                (eva, "Exploring WebRTC ICE candidate trickling and media track cleanup on pagehide. #webrtc #networking #realtime", "Rust", false, 96, null),
                (frank, "Remember to separate Cookie and Bearer auth schemes on SignalR hubs when running Web and SPA on localhost! #security #aspnetcore #devops", "C#", false, 90, null),
                (grace, "All 306 Flutter tests and 220 SQL integration tests are green on the release branch. #testing #qa #flutter", "Dart", false, 84, null),
                (henry, "Check out dotnet/aspnetcore — still one of the best references for modern web architecture. #dotnet #opensource", "C#", false, 78, ("dotnet/aspnetcore", "ASP.NET Core is a cross-platform .NET framework for building modern cloud-based web applications.", "C#", 36200, 10400)),
                (bob, "flutter/flutter 3.x rendering improvements make web and Android parity much smoother. #flutter #opensource", "Dart", false, 72, ("flutter/flutter", "Flutter makes it easy and fast to build beautiful apps for mobile and beyond.", "Dart", 168000, 28100)),
                (carol, "tailwindlabs/tailwindcss v3 utility patterns for responsive two-column feeds. #css #frontend #opensource", "CSS", false, 68, ("tailwindlabs/tailwindcss", "A utility-first CSS framework for rapid UI development.", "CSS", 85400, 4300)),
                (david, "tiangolo/fastapi remains my favorite Python reference for typed OpenAPI contracts. #python #api #opensource", "Python", false, 64, ("fastapi/fastapi", "FastAPI framework, high performance, easy to learn, fast to code, ready for production.", "Python", 80500, 6900)),
                (eva, "tokio-rs/tokio async runtime notes for high-concurrency network services. #rust #async #opensource", "Rust", false, 60, ("tokio-rs/tokio", "A runtime for writing reliable asynchronous applications with Rust.", "Rust", 27800, 2600)),
                (alice, "Private architecture scratchpad: evaluating Redis backplane only when moving past single-node deployment. #architecture #notes", "C#", true, 56, null),
                (bob, "Private mobile release checklist: verify Android notification channel and deep links on physical hardware. #mobile #release", "Dart", true, 54, null),
                (frank, "Never cache 403/429 GitHub rate-limit responses — always let the next request retry cleanly. #github #caching #backend", "Go", false, 50, null),
                (grace, "Tip: use unique GUID database names per test fixture so parallel SQL integration runs never collide. #testing #sql #dotnet", "C#", false, 46, null),
                (henry, "Quick TypeScript helper for debouncing search input and ignoring stale responses. #typescript #frontend\n```typescript\nconst controller = new AbortController();\nawait fetch(`/api/search?q=${encodeURIComponent(q)}`, { signal: controller.signal });\n```", "TypeScript", false, 42, null),
                (alice, "Rotating SecurityStamp inside a serialized sp_getapplock transaction guarantees instant JWT revocation on logout-all. #security #dotnet", "C#", false, 38, null),
                (bob, "Implemented inline comments on PostDetailScreen so tapping a notification opens the exact discussion immediately. #flutter #ux", "Dart", false, 34, null),
                (carol, "Replacing window.prompt with native HTML dialog elements improves keyboard navigation and screen reader focus. #web #a11y", "JavaScript", false, 30, null),
                (david, "Python snippet for calculating p50 and p95 latency from local benchmark logs. #python #performance\n```python\np95 = sorted(samples)[int(len(samples) * 0.95)]\n```", "Python", false, 26, null),
                (eva, "Why monotonic read receipts prevent out-of-order HTTP requests from rolling back unread badges. #realtime #chat", "Rust", false, 22, null),
                (frank, "Added Content-Security-Policy and X-Content-Type-Options: nosniff across all static media endpoints. #security #devops", "Go", false, 18, null),
                (grace, "Regression tests for cross-device FCM token deletion now enforce server-side high-water fences. #testing #security", "C#", false, 16, null),
                (henry, "Comparing Most Stars vs Rising Fast heuristics on GitHub Explore — age-normalized stars/day surfaces newer gems. #github #explore", "TypeScript", false, 14, null),
                (alice, "Added pagination and structured audit logs to Admin ReportedPosts moderation queue. #dotnet #admin", "C#", false, 12, null),
                (bob, "Fullscreen image viewer with pinch-to-zoom is live in the Flutter feed! #flutter #mobile", "Dart", false, 10, null),
                (carol, "Stories preview rail now shows author avatars and clean placeholders when legacy uploads are absent. #web #ui", "CSS", false, 8, null),
                (david, "Weekly digest worker batches user languages in 2 SQL queries instead of N+1. #sql #performance", "SQL", false, 6, null),
                (eva, "1-on-1 audio/video call recovery now bounds initial media lease until an actual heartbeat arrives. #webrtc #realtime", "Rust", false, 4, null),
                (frank, "[Demo Moderation Sample #1] Unsolicited promotional link posted in developer feed for Admin review walkthrough. #spam #demo", null, false, 3, null),
                (henry, "[Demo Moderation Sample #2] Off-topic duplicate thread flagged by community members for Admin moderation demo. #moderation #demo", null, false, 2, null)
            };

            var seededPosts = new List<Post>(postTemplates.Length);
            var hashtagCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var tpl in postTemplates)
            {
                var createdAt = now.AddHours(-tpl.HoursAgo);
                var post = new Post
                {
                    UserId = tpl.Author.Id,
                    Content = tpl.Content,
                    Language = tpl.Language,
                    IsPrivate = tpl.IsPrivate,
                    IsDeleted = false,
                    NrOfReports = 0,
                    DateCreated = createdAt,
                    DateUpdate = createdAt
                };
                db.Posts.Add(post);
                seededPosts.Add(post);

                if (!tpl.IsPrivate)
                {
                    foreach (var word in tpl.Content.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (word.StartsWith('#') && word.Length > 1)
                        {
                            var tag = word.TrimEnd('.', ',', '!', '?', ';', ':').ToLowerInvariant();
                            if (tag.Length > 1)
                                hashtagCounts[tag] = hashtagCounts.TryGetValue(tag, out var c) ? c + 1 : 1;
                        }
                    }
                }
            }
            await db.SaveChangesAsync();

            // Attach RepoShares to the 5 repo-share posts
            for (int i = 0; i < postTemplates.Length; i++)
            {
                var repo = postTemplates[i].Repo;
                if (repo.HasValue)
                {
                    db.PostRepoShares.Add(new PostRepoShare
                    {
                        PostId = seededPosts[i].Id,
                        RepoFullName = repo.Value.FullName,
                        RepoHtmlUrl = $"https://github.com/{repo.Value.FullName}",
                        OwnerAvatarUrl = "https://avatars.githubusercontent.com/u/9919?v=4",
                        Description = repo.Value.Desc,
                        Language = repo.Value.Lang,
                        Stars = repo.Value.Stars,
                        Forks = repo.Value.Forks,
                        DateCreated = seededPosts[i].DateCreated
                    });
                }
            }

            // Upsert Hashtags counts
            foreach (var kv in hashtagCounts)
            {
                var existingTag = await db.Hashtags.FirstOrDefaultAsync(h => h.Name == kv.Key);
                if (existingTag == null)
                {
                    db.Hashtags.Add(new Hashtag
                    {
                        Name = kv.Key,
                        Count = kv.Value,
                        DateCreated = now,
                        DateUpdate = now
                    });
                }
                else
                {
                    existingTag.Count += kv.Value;
                    existingTag.DateUpdate = now;
                }
            }

            // 2. Likes, Comments, Favorites
            var sampleInteractions = new[] { (0, bob), (0, carol), (0, grace), (1, alice), (1, grace), (7, alice), (7, bob), (8, carol), (9, henry) };
            foreach (var (postIdx, liker) in sampleInteractions)
            {
                db.Likes.Add(new Like { PostId = seededPosts[postIdx].Id, UserId = liker.Id });
            }
            db.Favorites.AddRange(
                new Favorite { PostId = seededPosts[0].Id, UserId = bob.Id, DateCreated = now.AddHours(-20) },
                new Favorite { PostId = seededPosts[7].Id, UserId = alice.Id, DateCreated = now.AddHours(-15) },
                new Favorite { PostId = seededPosts[8].Id, UserId = grace.Id, DateCreated = now.AddHours(-10) }
            );
            db.Comments.AddRange(
                new Comment { PostId = seededPosts[0].Id, UserId = bob.Id, Content = "Split queries saved us from cartesian explosion on comments too!", DateCreated = now.AddHours(-40), DateUpdated = now.AddHours(-40) },
                new Comment { PostId = seededPosts[1].Id, UserId = alice.Id, Content = "Clean cursor recovery pattern — pairs nicely with afterId/throughId.", DateCreated = now.AddHours(-35), DateUpdated = now.AddHours(-35) },
                new Comment { PostId = seededPosts[7].Id, UserId = grace.Id, Content = "Bookmarked for our architecture defense slides.", DateCreated = now.AddHours(-12), DateUpdated = now.AddHours(-12) }
            );

            // 3. Controlled Reported Posts (last 2 posts, 2 reports and 1 report — visible in /Admin/ReportedPosts)
            var reportPost1 = seededPosts[^2];
            var reportPost2 = seededPosts[^1];
            db.Reports.AddRange(
                new Report { PostId = reportPost1.Id, UserId = alice.Id, DateCreated = now.AddHours(-2) },
                new Report { PostId = reportPost1.Id, UserId = grace.Id, DateCreated = now.AddHours(-1) },
                new Report { PostId = reportPost2.Id, UserId = bob.Id, DateCreated = now.AddMinutes(-45) }
            );
            reportPost1.NrOfReports = 2;
            reportPost2.NrOfReports = 1;

            // 4. Friendships & Pending Friend Requests
            db.Friendships.AddRange(
                new Friendship { SenderId = alice.Id, ReceiverId = bob.Id, DateCreated = now.AddDays(-20) },
                new Friendship { SenderId = alice.Id, ReceiverId = carol.Id, DateCreated = now.AddDays(-18) },
                new Friendship { SenderId = bob.Id, ReceiverId = grace.Id, DateCreated = now.AddDays(-12) },
                new Friendship { SenderId = carol.Id, ReceiverId = henry.Id, DateCreated = now.AddDays(-8) }
            );
            db.FriendRequests.AddRange(
                new FriendRequest { SenderId = david.Id, ReceiverId = alice.Id, Status = FriendshipStatus.Pending, DateCreated = now.AddHours(-5), DateUpdated = now.AddHours(-5) },
                new FriendRequest { SenderId = eva.Id, ReceiverId = bob.Id, Status = FriendshipStatus.Pending, DateCreated = now.AddHours(-3), DateUpdated = now.AddHours(-3) }
            );

            // 5. Conversations (1 DM + 1 Group) & Messages
            var dm = new Conversation { IsGroup = false, DateCreated = now.AddDays(-5), UpdatedAt = now.AddMinutes(-20) };
            var group = new Conversation { IsGroup = true, Title = DemoGroupTitle, DateCreated = now.AddDays(-7), UpdatedAt = now.AddMinutes(-10) };
            db.Conversations.AddRange(dm, group);
            await db.SaveChangesAsync();

            db.ConversationMembers.AddRange(
                new ConversationMember { ConversationId = dm.Id, UserId = alice.Id, Role = "Member", JoinedDate = dm.DateCreated },
                new ConversationMember { ConversationId = dm.Id, UserId = bob.Id, Role = "Member", JoinedDate = dm.DateCreated },
                new ConversationMember { ConversationId = group.Id, UserId = alice.Id, Role = "Owner", JoinedDate = group.DateCreated },
                new ConversationMember { ConversationId = group.Id, UserId = bob.Id, Role = "Member", JoinedDate = group.DateCreated },
                new ConversationMember { ConversationId = group.Id, UserId = carol.Id, Role = "Member", JoinedDate = group.DateCreated },
                new ConversationMember { ConversationId = group.Id, UserId = grace.Id, Role = "Member", JoinedDate = group.DateCreated }
            );

            db.Messages.AddRange(
                new Message { ConversationId = dm.Id, SenderId = alice.Id, Content = "Hey Bob, did the Flutter SignalR reconnect test pass?", Type = MessageType.Text, DateSent = now.AddMinutes(-35) },
                new Message { ConversationId = dm.Id, SenderId = bob.Id, Content = "Yes! Zero duplicate messages and unread badges stay in sync.", Type = MessageType.Text, DateSent = now.AddMinutes(-20) },
                new Message { ConversationId = group.Id, SenderId = alice.Id, Content = "Welcome to the MiNet capstone defense prep channel!", Type = MessageType.Text, DateSent = now.AddHours(-4) },
                new Message { ConversationId = group.Id, SenderId = carol.Id, Content = "Dark mode contrast and 390px mobile layout are verified.", Type = MessageType.Text, DateSent = now.AddHours(-2) },
                new Message { ConversationId = group.Id, SenderId = grace.Id, Content = "All automated backend, Web JS, and Flutter suites are green.", Type = MessageType.Text, DateSent = now.AddMinutes(-10) }
            );

            // 6. Notifications
            db.Notifications.AddRange(
                new Notification { UserId = alice.Id, Type = NotificationType.Like, PostId = seededPosts[0].Id, Message = "Bob Tran liked your post", IsRead = false, DateCreated = now.AddHours(-2), DateUpdated = now.AddHours(-2) },
                new Notification { UserId = alice.Id, Type = NotificationType.Comment, PostId = seededPosts[0].Id, Message = "Bob Tran commented on your post", IsRead = false, DateCreated = now.AddHours(-1), DateUpdated = now.AddHours(-1) },
                new Notification { UserId = alice.Id, Type = NotificationType.FriendRequest, Message = "David Pham sent you a friend request", IsRead = false, DateCreated = now.AddMinutes(-30), DateUpdated = now.AddMinutes(-30) },
                new Notification { UserId = bob.Id, Type = NotificationType.Comment, PostId = seededPosts[1].Id, Message = "Alice Nguyen commented on your post", IsRead = true, DateCreated = now.AddHours(-3), DateUpdated = now.AddHours(-2) }
            );

            await db.SaveChangesAsync();
        }

        public static async Task SeedAsync(AppDbContext appDbContext) 
        {
            await Task.CompletedTask;
        }
    }
}
