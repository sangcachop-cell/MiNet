using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using MiNet.Controllers.Base;
using MiNet.Data.Services;
using MiNet.Data.Helpers;
using MiNet.ViewModels.Chat;

namespace MiNet.Controllers
{
    [Authorize]
    public class ChatController : BaseController
    {
        private readonly IChatService _chatService;
        private readonly IFilesService _filesService;
        private readonly IFriendsService _friendsService;
        private readonly ILogger<ChatController> _logger;

        public ChatController(IChatService chatService, IFilesService filesService,
            IFriendsService friendsService, ILogger<ChatController> logger)
        {
            _chatService = chatService;
            _filesService = filesService;
            _friendsService = friendsService;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            try
            {
                return View(new ChatListVM
                {
                    CurrentUserId = userId.Value,
                    Page = await _chatService.GetConversationPageAsync(userId.Value)
                });
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpGet]
        public async Task<IActionResult> Message(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            try
            {
                var conversation = await _chatService.GetConversationSummaryAsync(id, userId.Value);
                if (conversation == null) return NotFound();
                return View(new ConversationDetailsVM
                {
                    CurrentUserId = userId.Value,
                    Page = await _chatService.GetConversationPageAsync(userId.Value),
                    Conversation = conversation,
                    MessagePage = await _chatService.GetMessagesPageAsync(id, userId.Value)
                });
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpGet]
        public async Task<IActionResult> Conversations(int skip = 0, string? q = null)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return Unauthorized();
            try { return Json(await _chatService.GetConversationPageAsync(userId.Value, skip, 30, q)); }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpGet]
        public async Task<IActionResult> Summary(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return Unauthorized();
            try
            {
                var value = await _chatService.GetConversationSummaryAsync(id, userId.Value);
                return value == null ? NotFound() : Json(value);
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpGet]
        public async Task<IActionResult> History(int id, int? beforeId = null, int? afterId = null, int? throughId = null, string? q = null)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return Unauthorized();
            try
            {
                return Json(await _chatService.GetMessagesPageAsync(id, userId.Value,
                    beforeId: beforeId, afterId: afterId, search: q, throughId: throughId));
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpGet]
        public async Task<IActionResult> Friends()
        {
            var userId = GetUserId();
            if (!userId.HasValue) return Unauthorized();
            if (!await _chatService.IsActiveUserAsync(userId.Value)) return StatusCode(403, "Your account is unavailable.");
            var friendships = await _friendsService.GetFriendsAsync(userId.Value);
            return Json(friendships.Select(f => f.SenderId == userId.Value ? f.Receiver : f.Sender)
                .DistinctBy(u => u.Id).Select(u => new
                {
                    userId = u.Id, name = u.Name, userName = PublicIdentity.UserName(u.UserName, u.Email), profilePictureUrl = u.ProfilePictureUrl
                }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> StartPrivateChat(int targetUserId)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            try
            {
                var (conversation, _) = await _chatService.GetOrCreatePrivateConversationAsync(userId.Value, targetUserId);
                return await CreatedConversation(conversation.Id, userId.Value);
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGroup(string? title, int[]? memberIds)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > 100)
                return BadRequest("Group title must contain 1 to 100 characters.");
            if (memberIds == null || memberIds.Length == 0 || memberIds.Any(id => id <= 0))
                return BadRequest("Valid group members are required.");
            try
            {
                var ids = memberIds.Append(userId.Value).Distinct().ToList();
                var conversation = await _chatService.CreateConversationAsync(ids, title.Trim(), userId.Value);
                return await CreatedConversation(conversation.Id, userId.Value);
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Leave(int id)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return RedirectToLogin();
            try
            {
                // The service publishes removal and evicts connections exactly once.
                await _chatService.LeaveConversationAsync(userId.Value, id);
                return RedirectToAction(nameof(Index));
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<IActionResult> UploadAttachment(IFormFile file)
        {
            var userId = GetUserId();
            if (!userId.HasValue) return Unauthorized();
            if (!await _chatService.IsActiveUserAsync(userId.Value)) return StatusCode(403, "Your account is unavailable.");
            if (file == null || file.Length == 0) return BadRequest("No file uploaded.");
            if (file.Length > 10 * 1024 * 1024) return BadRequest("File size exceeds 10MB limit.");
            try
            {
                var fileUrl = await _filesService.UploadFileAsync(file, "attachments/chat");
                return Ok(new { url = fileUrl });
            }
            catch (ChatOperationException ex) { return ChatError(ex); }
            catch (ArgumentException ex) { return BadRequest(ex.Message); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error uploading chat attachment.");
                return StatusCode(500, "An internal error occurred while uploading the file.");
            }
        }

        private async Task<IActionResult> CreatedConversation(int id, int userId)
        {
            if (Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase))
                return Json(await _chatService.GetConversationSummaryAsync(id, userId));
            return RedirectToAction(nameof(Message), new { id });
        }

        private ObjectResult ChatError(ChatOperationException ex) => StatusCode(ex.StatusCode, new { message = ex.Message });
    }
}
