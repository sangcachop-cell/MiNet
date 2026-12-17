using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using MiNet.Controllers.Base;
using MiNet.Data.Helpers.Constants;
using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using MiNet.Data.Services;
using MiNet.ViewModels.Stories;


namespace MiNet.Controllers
{
    [Authorize(Roles = AppRoles.User)]
    public class StoriesController : BaseController
    {
        private readonly IStoriesService _storiesService;
        private readonly IFilesService _filesService;
        
        public StoriesController(IStoriesService storiesService, IFilesService filesService)
        {
            _storiesService = storiesService;
            _filesService = filesService;
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(12 * 1024 * 1024)]
        public async Task<IActionResult> CreateStory(StoryVM storyVM)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            if (storyVM?.Image == null || storyVM.Image.Length == 0)
            {
                TempData["FeedError"] = "Please select an image for your story.";
                return RedirectToAction("Index", "Home");
            }

            string imageUploadPath;
            try
            {
                imageUploadPath = await _filesService.UploadImageAsync(storyVM.Image, ImageFileType.StoryImage);
            }
            catch (ArgumentException ex)
            {
                TempData["FeedError"] = ex.Message;
                return RedirectToAction("Index", "Home");
            }

            if (string.IsNullOrWhiteSpace(imageUploadPath))
            {
                TempData["FeedError"] = "Story image upload failed. Please choose a valid image file.";
                return RedirectToAction("Index", "Home");
            }

            var newStory = new Story
            {
                DateCreated = DateTime.Now,
                IsDeleted = false,
                ImageUrl = imageUploadPath,
                UserId = loggedInUserId.Value
            };

            await _storiesService.CreateStoryAsync(newStory);

            return RedirectToAction("Index", "Home");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteStory(int storyId)
        {
            var loggedInUserId = GetUserId();
            if (loggedInUserId == null) return RedirectToLogin();

            var result = await _storiesService.DeleteStoryAsync(storyId, loggedInUserId.Value);
            switch (result)
            {
                case DeleteStoryResult.Deleted:
                    TempData["FeedSuccess"] = "Story deleted.";
                    break;
                case DeleteStoryResult.Forbidden:
                    TempData["FeedError"] = "You do not have permission to delete this story.";
                    break;
                default:
                    TempData["FeedError"] = "Story was not found.";
                    break;
            }

            return RedirectToAction("Index", "Home");
        }
    }
}
