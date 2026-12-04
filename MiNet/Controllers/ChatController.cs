using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Hubs;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.ViewModels.Chat;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace MiNet.Controllers
{
    [Authorize]
    public class ChatController : BaseController
    {
        private readonly IChatService _chatService;
        private readonly IFilesService _filesService;
        private readonly IUsersService _usersService;
        private readonly UserManager<User> _userManager;
        private readonly IHubContext<ChatHub> _hubContext;
        private readonly IChatConnectionTracker _connectionTracker;
        private readonly ILogger<ChatController> _logger;

        public ChatController(
            IChatService chatService,
            IFilesService filesService,
            IUsersService usersService,
            UserManager<User> userManager,
            IHubContext<ChatHub> hubContext,
            IChatConnectionTracker connectionTracker,
            ILogger<ChatController> logger)
        {
            _chatService = chatService;
            _filesService = filesService;
            _usersService = usersService;
            _userManager = userManager;
            _hubContext = hubContext;
            _connectionTracker = connectionTracker;
            _logger = logger;
        }

        public async Task<IActionResult> Index()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var conversations = await _chatService.GetUserConversationsAsync(userId.Value);
            var viewModel = new ChatListVM
            {
                Conversations = conversations,
                CurrentUserId = userId.Value
            };

            return View(viewModel);
        }

        public async Task<IActionResult> Message(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var conversation = await _chatService.GetConversationByIdAsync(id, userId.Value);
            if (conversation == null) return NotFound();

            var messages = await _chatService.GetMessageHistoryAsync(id);
            var viewModel = new ConversationDetailsVM
            {
                Conversation = conversation,
                Messages = messages,
                CurrentUserId = userId.Value
            };

            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> StartPrivateChat(int targetUserId)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            if (targetUserId <= 0 || targetUserId == userId.Value)
                return BadRequest();

            // Protection: Users cannot message Admins or deleted/locked users
            var targetUser = await _userManager.FindByIdAsync(targetUserId.ToString());
            if (targetUser == null || targetUser.IsDeleted || await _userManager.IsLockedOutAsync(targetUser))
                return NotFound();

            var isTargetAdmin = await _userManager.IsInRoleAsync(targetUser, AppRoles.Admin);
            var isCurrentAdmin = User.IsInRole(AppRoles.Admin);

            if (isTargetAdmin && !isCurrentAdmin)
            {
                return Forbid(); // Regular users can't message admins
            }

            var (conversation, _) = await _chatService.GetOrCreatePrivateConversationAsync(userId.Value, targetUserId);
            return RedirectToAction("Message", new { id = conversation.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGroup(string title, int[]? memberIds)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            var trimmedTitle = title?.Trim();
            if (string.IsNullOrWhiteSpace(trimmedTitle))
                return BadRequest("Group title is required.");

            if (memberIds == null || memberIds.Length == 0 || memberIds.Any(id => id <= 0))
                return BadRequest("Valid group members are required.");

            var allMemberIds = memberIds.Distinct().ToList();
            if (!allMemberIds.Contains(userId.Value))
                allMemberIds.Add(userId.Value);

            if (allMemberIds.Count < 2)
                return BadRequest("A group conversation requires at least 2 distinct members.");

            var targetMemberIds = allMemberIds.Where(id => id != userId.Value).ToList();
            var existingActiveIds = await _chatService.GetExistingActiveUserIdsAsync(targetMemberIds);
            var activeSet = existingActiveIds.ToHashSet();
            if (targetMemberIds.Any(id => !activeSet.Contains(id)))
                return NotFound();

            var isCurrentAdmin = User.IsInRole(AppRoles.Admin);
            foreach (var memberId in targetMemberIds)
            {
                var member = await _userManager.FindByIdAsync(memberId.ToString());
                if (member == null || member.IsDeleted || await _userManager.IsLockedOutAsync(member))
                    return NotFound();

                if (!isCurrentAdmin && await _userManager.IsInRoleAsync(member, AppRoles.Admin))
                    return Forbid();
            }

            var conversation = await _chatService.CreateConversationAsync(allMemberIds, trimmedTitle);

            return RedirectToAction("Message", new { id = conversation.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Leave(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();

            if (!await _chatService.ConversationExistsAsync(id))
                return NotFound();

            if (!await _chatService.IsMemberAsync(id, userId.Value))
                return Forbid();

            await _chatService.LeaveConversationAsync(userId.Value, id);

            // Evict all active SignalR connections of the leaving user from the conversation group
            var groupName = $"Conversation_{id}";
            foreach (var connId in _connectionTracker.GetConnections(userId.Value))
            {
                await _hubContext.Groups.RemoveFromGroupAsync(connId, groupName);
            }

            return RedirectToAction("Index");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UploadAttachment(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest("No file uploaded.");

            if (file.Length > 10 * 1024 * 1024)
                return BadRequest("File size exceeds 10MB limit.");

            try
            {
                var fileUrl = await _filesService.UploadFileAsync(file, "attachments/chat");
                return Ok(new { url = fileUrl });
            }
            catch (ArgumentException ex)
            {
                // Invalid extension / size — the client shows this message
                return BadRequest(ex.Message);
            }
            catch (System.Exception ex)
            {
                _logger.LogError(ex, "Error uploading chat attachment.");
                return StatusCode(500, "An internal error occurred while uploading the file.");
            }
        }
    }
}
