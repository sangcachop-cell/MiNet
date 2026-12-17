using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using MiNet.Data.Models;
using System.Diagnostics;

namespace MiNet.Data
{
    public class AppDbContext : IdentityDbContext<User, IdentityRole<int>, int>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }

        public DbSet<Post> Posts { get; set; }
        public override DbSet<User> Users { get; set; }
        public DbSet<Like> Likes { get; set; }
        public DbSet<Comment> Comments { get; set; }
        public DbSet<Favorite> Favorites { get; set; }
        public DbSet<Report> Reports { get; set; }
        public DbSet<Story> Stories { get; set; }
        public DbSet<Hashtag> Hashtags { get; set; }
        public DbSet<FriendRequest> FriendRequests { get; set; }
        public DbSet<Friendship> Friendships { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Conversation> Conversations { get; set; }
        public DbSet<ConversationMember> ConversationMembers { get; set; }
        public DbSet<Message> Messages { get; set; }
        public DbSet<PostRepoShare> PostRepoShares { get; set; }
        public DbSet<RepoBookmark> RepoBookmarks { get; set; }
        public DbSet<UserLanguage> UserLanguages { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<DeviceToken> DeviceTokens { get; set; }
        public DbSet<DeviceTokenRegistrationFence> DeviceTokenRegistrationFences { get; set; }
        public DbSet<CallSession> CallSessions { get; set; }
        public DbSet<CallParticipant> CallParticipants { get; set; }


        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            //User
            modelBuilder.Entity<User>()
                .HasMany(u => u.Posts)
                .WithOne(p => p.User)
                .HasForeignKey(p => p.UserId);

            modelBuilder.Entity<User>()
                .HasMany(u => u.Stories)
                .WithOne(p => p.User)
                .HasForeignKey(p => p.UserId);


            //Likes
            modelBuilder.Entity<Like>()
                .HasKey(l => new { l.PostId, l.UserId });

            modelBuilder.Entity<Like>()
                .HasOne(l => l.Post)
                .WithMany(p => p.Likes)
                .HasForeignKey(l => l.PostId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Like>()
                .HasOne(l => l.User)
                .WithMany(u => u.Likes)
                .HasForeignKey(l =>l.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            //Commments
            modelBuilder.Entity<Comment>()
                .HasOne(l => l.Post)
                .WithMany(p => p.Comments)
                .HasForeignKey(l => l.PostId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Comment>()
                .HasOne(l => l.User)
                .WithMany(u => u.Comments)
                .HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            
            //Favorites
            modelBuilder.Entity<Favorite>()
                .HasKey(f => new { f.PostId, f.UserId });

            modelBuilder.Entity<Favorite>()
                .HasOne(f => f.Post)
                .WithMany(p => p.Favorites)
                .HasForeignKey(f => f.PostId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Favorite>()
                .HasOne(f => f.User)
                .WithMany(u => u.Favorites)
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            //Reports
            modelBuilder.Entity<Report>()
                .HasKey(f => new { f.PostId, f.UserId });

            modelBuilder.Entity<Report>()
                .HasOne(f => f.Post)
                .WithMany(p => p.Reports)
                .HasForeignKey(f => f.PostId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Report>()
                .HasOne(f => f.User)
                .WithMany(u => u.Reports)
                .HasForeignKey(f => f.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<User>().ToTable("Users");
            modelBuilder.Entity<User>().HasIndex(u => u.DateCreated);
            modelBuilder.Entity<IdentityRole<int>>().ToTable("Roles");
            modelBuilder.Entity<IdentityUserRole<int>>().ToTable("UserRoles");
            modelBuilder.Entity<IdentityUserClaim<int>>().ToTable("UserClaims");
            modelBuilder.Entity<IdentityUserLogin<int>>().ToTable("UserLogins");
            modelBuilder.Entity<IdentityRoleClaim<int>>().ToTable("RoleClaims");
            modelBuilder.Entity<IdentityUserToken<int>>().ToTable("UserTokens");

            //Friendship configurations
            modelBuilder.Entity<FriendRequest>()
                .HasOne(fr => fr.Sender)
                .WithMany()
                .HasForeignKey(fr => fr.SenderId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<FriendRequest>()
                .HasOne(fr => fr.Receiver)
                .WithMany()
                .HasForeignKey(fr => fr.ReceiverId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Friendship>()
                .HasOne(fr => fr.Sender)
                .WithMany()
                .HasForeignKey(fr => fr.SenderId)
                .OnDelete(DeleteBehavior.NoAction);

            modelBuilder.Entity<Friendship>()
                .HasOne(fr => fr.Receiver)
                .WithMany()
                .HasForeignKey(fr => fr.ReceiverId)
                .OnDelete(DeleteBehavior.Cascade);

            // Repo share (1-1 with Post) & saved repos
            modelBuilder.Entity<PostRepoShare>()
                .HasOne(r => r.Post)
                .WithOne(p => p.RepoShare)
                .HasForeignKey<PostRepoShare>(r => r.PostId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<PostRepoShare>()
                .HasIndex(r => r.PostId)
                .IsUnique();

            modelBuilder.Entity<PostRepoShare>()
                .HasIndex(r => r.RepoFullName);

            modelBuilder.Entity<RepoBookmark>()
                .HasOne(b => b.User)
                .WithMany()
                .HasForeignKey(b => b.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RepoBookmark>()
                .HasIndex(b => new { b.UserId, b.RepoFullName })
                .IsUnique();

            // Languages taken from the user's GitHub repositories
            modelBuilder.Entity<UserLanguage>()
                .HasOne(l => l.User)
                .WithMany(u => u.Languages)
                .HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<UserLanguage>()
                .HasIndex(l => new { l.UserId, l.Language })
                .IsUnique();

            // Conversation configurations
            modelBuilder.Entity<ConversationMember>()
                .Property(cm => cm.Role)
                .HasDefaultValue("Member");

            modelBuilder.Entity<ConversationMember>()
                .Property(cm => cm.IsMuted)
                .HasDefaultValue(false);

            modelBuilder.Entity<Message>()
                .Property(m => m.IsDeleted)
                .HasDefaultValue(false);

            modelBuilder.Entity<ConversationMember>()
                .HasIndex(cm => new { cm.ConversationId, cm.UserId })
                .IsUnique();

            modelBuilder.Entity<ConversationMember>()
                .HasIndex(cm => new { cm.UserId, cm.ConversationId });

            modelBuilder.Entity<Message>()
                .HasIndex(m => new { m.ConversationId, m.Id });

            modelBuilder.Entity<ConversationMember>()
                .HasOne(cm => cm.Conversation)
                .WithMany(c => c.Members)
                .HasForeignKey(cm => cm.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<ConversationMember>()
                .HasOne(cm => cm.User)
                .WithMany()
                .HasForeignKey(cm => cm.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            // Message configurations
            modelBuilder.Entity<Message>()
                .HasOne(m => m.Conversation)
                .WithMany(c => c.Messages)
                .HasForeignKey(m => m.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Message>()
                .HasOne(m => m.Sender)
                .WithMany()
                .HasForeignKey(m => m.SenderId)
                .OnDelete(DeleteBehavior.SetNull);

            // Refresh tokens for API/mobile JWT sessions
            modelBuilder.Entity<RefreshToken>()
                .HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<RefreshToken>()
                .HasIndex(rt => rt.TokenHash)
                .IsUnique();

            modelBuilder.Entity<RefreshToken>()
                .HasIndex(rt => rt.UserId);

            // Push notification device tokens (FCM/APNs)
            modelBuilder.Entity<DeviceToken>()
                .HasOne(dt => dt.User)
                .WithMany()
                .HasForeignKey(dt => dt.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<DeviceToken>()
                .HasIndex(dt => dt.Token)
                .IsUnique();

            modelBuilder.Entity<DeviceToken>()
                .HasIndex(dt => dt.UserId);

            modelBuilder.Entity<DeviceToken>()
                .Property(dt => dt.RegistrationSequence)
                .HasDefaultValue(0L);

            modelBuilder.Entity<CallSession>()
                .HasOne(call => call.Conversation)
                .WithMany(conversation => conversation.CallSessions)
                .HasForeignKey(call => call.ConversationId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CallSession>()
                .HasIndex(call => new { call.ConversationId, call.DateCreated });

            modelBuilder.Entity<CallSession>()
                .HasIndex(call => new { call.Status, call.ExpiresAt });

            modelBuilder.Entity<CallParticipant>()
                .HasOne(participant => participant.CallSession)
                .WithMany(call => call.Participants)
                .HasForeignKey(participant => participant.CallSessionId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<CallParticipant>()
                .HasOne(participant => participant.User)
                .WithMany()
                .HasForeignKey(participant => participant.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CallParticipant>()
                .HasIndex(participant => new { participant.CallSessionId, participant.UserId })
                .IsUnique();

            modelBuilder.Entity<CallParticipant>()
                .HasIndex(participant => new { participant.UserId, participant.Status });

            modelBuilder.Entity<Message>()
                .HasOne(message => message.CallSession)
                .WithOne()
                .HasForeignKey<Message>(message => message.CallSessionId)
                .OnDelete(DeleteBehavior.NoAction);

            // Performance indexes
            modelBuilder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.IsRead });

            modelBuilder.Entity<Notification>()
                .HasIndex(n => new { n.UserId, n.DateCreated, n.Id });

            modelBuilder.Entity<Post>()
                .HasIndex(p => new { p.IsDeleted, p.IsPrivate, p.DateCreated, p.Id });

            modelBuilder.Entity<Post>()
                .HasIndex(p => new { p.Language, p.IsDeleted, p.IsPrivate });

            modelBuilder.Entity<Story>()
                .HasIndex(s => new { s.IsDeleted, s.DateCreated });

            modelBuilder.Entity<FriendRequest>()
                .HasIndex(fr => new { fr.ReceiverId, fr.Status });

            modelBuilder.Entity<FriendRequest>()
                .HasIndex(fr => new { fr.SenderId, fr.Status });

            modelBuilder.Entity<User>()
                .HasIndex(u => u.GitHubLogin);

            // Oracle column mappings: NCLOB for long/nullable-empty text, compact max lengths for indexed strings.
            modelBuilder.Entity<Post>()
                .Property(p => p.Content)
                .HasColumnType("NCLOB")
                .IsRequired(false)
                .UsePropertyAccessMode(PropertyAccessMode.Property);

            modelBuilder.Entity<Message>()
                .Property(m => m.Content)
                .HasColumnType("NCLOB")
                .IsRequired(false)
                .UsePropertyAccessMode(PropertyAccessMode.Property);

            modelBuilder.Entity<IdentityUserToken<int>>()
                .Property(t => t.Value)
                .HasColumnType("NCLOB");

            modelBuilder.Entity<IdentityUserClaim<int>>()
                .Property(c => c.ClaimValue)
                .HasColumnType("NCLOB");

            modelBuilder.Entity<PostRepoShare>().Property(r => r.RepoFullName).HasMaxLength(200);
            modelBuilder.Entity<RepoBookmark>().Property(b => b.RepoFullName).HasMaxLength(200);
            modelBuilder.Entity<UserLanguage>().Property(l => l.Language).HasMaxLength(100);
            modelBuilder.Entity<FriendRequest>().Property(fr => fr.Status).HasMaxLength(50);
            modelBuilder.Entity<Notification>().Property(n => n.Type).HasMaxLength(50);
            modelBuilder.Entity<Hashtag>().Property(h => h.Name).HasMaxLength(100);
            modelBuilder.Entity<Conversation>().Property(c => c.Title).HasMaxLength(100);
            modelBuilder.Entity<CallSession>().Property(c => c.EndReason).HasMaxLength(100);
        }
    }
}
