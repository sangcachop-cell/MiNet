using MiNet.Data.Helpers.Enums;
using MiNet.Data.Models;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using static System.Net.Mime.MediaTypeNames;

namespace MiNet.Data.Services
{
    public class FilesService : IFilesService
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024;

        // Images rendered inline by the site: keep this list tight so nothing executable
        // (svg with script, html, swf...) can be served from wwwroot.
        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".webp"
        };

        // Chat attachments and other uploads
        private static readonly HashSet<string> AllowedAttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".zip", ".rar", ".7z", ".txt", ".md", ".json", ".csv", ".log",
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".cs", ".js", ".ts", ".html", ".css", ".sql", ".py", ".java", ".go", ".rs", ".php", ".rb",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".mp4", ".mp3", ".wav"
        };

        public async Task<string> UploadImageAsync(IFormFile file, ImageFileType imageFileType)
        {
            string folderPath = imageFileType switch
            {
                ImageFileType.PostImage => Path.Combine("images", "posts"),
                ImageFileType.StoryImage => Path.Combine("images", "stories"),
                ImageFileType.ProfilePicture => Path.Combine("images", "profilePictures"),
                ImageFileType.CoverImage => Path.Combine("images", "covers"),
                _ => throw new ArgumentException("Invalid file type")
            };

            if (file == null || file.Length == 0)
                return "";

            Validate(file, AllowedImageExtensions, "Only JPG, PNG, GIF or WEBP images are allowed.");

            if (!string.IsNullOrEmpty(file.ContentType) &&
                !file.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Only JPG, PNG, GIF or WEBP images are allowed.");
            }

            return await SaveAsync(file, folderPath);
        }

        public async Task<string> UploadFileAsync(IFormFile file, string subFolder)
        {
            if (file == null || file.Length == 0)
                return "";

            Validate(file, AllowedAttachmentExtensions, "This file type is not allowed.");

            return await SaveAsync(file, subFolder);
        }

        private static void Validate(IFormFile file, HashSet<string> allowedExtensions, string errorMessage)
        {
            if (file.Length > MaxFileSizeBytes)
                throw new ArgumentException("File size exceeds 10MB limit.");

            var extension = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(extension) || !allowedExtensions.Contains(extension))
                throw new ArgumentException(errorMessage);
        }

        private static async Task<string> SaveAsync(IFormFile file, string subFolder)
        {
            string rootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", subFolder);
            Directory.CreateDirectory(rootPath);

            // Extension is validated by the caller and the stored name is a fresh GUID,
            // so the original file name can never escape the target folder.
            string fileName = Guid.NewGuid().ToString() + Path.GetExtension(file.FileName);
            string fullPath = Path.Combine(rootPath, fileName);

            using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return Path.Combine(subFolder, fileName).Replace("\\", "/");
        }
    }
}
