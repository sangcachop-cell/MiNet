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
        private readonly string _webRootPath;

        public FilesService(string? webRootPath = null)
        {
            _webRootPath = !string.IsNullOrWhiteSpace(webRootPath)
                ? webRootPath
                : Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
        }

        // Images rendered inline by the site: keep this list tight so nothing executable
        // (svg with script, html, swf...) can be served from wwwroot.
        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".gif", ".webp"
        };

        // Chat attachments and other uploads (exclude executable web formats like .html and .js)
        private static readonly HashSet<string> AllowedAttachmentExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".zip", ".rar", ".7z", ".txt", ".md", ".json", ".csv", ".log",
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
            ".cs", ".ts", ".css", ".sql", ".py", ".java", ".go", ".rs", ".php", ".rb",
            ".jpg", ".jpeg", ".png", ".gif", ".webp", ".mp4", ".mp3", ".wav"
        };

        public async Task<string> UploadImageAsync(IFormFile file, ImageFileType imageFileType)
        {
            string folderPath = imageFileType switch
            {
                ImageFileType.PostImage => "images/posts",
                ImageFileType.StoryImage => "images/stories",
                ImageFileType.ProfilePicture => "images/profilePictures",
                ImageFileType.CoverImage => "images/covers",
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

        private async Task<string> SaveAsync(IFormFile file, string subFolder)
        {
            if (string.IsNullOrWhiteSpace(subFolder))
                throw new ArgumentException("Invalid upload folder.");

            var normalizedSubFolder = subFolder.Trim();
            if (Path.IsPathRooted(normalizedSubFolder) ||
                normalizedSubFolder.StartsWith('/') ||
                normalizedSubFolder.StartsWith('\\') ||
                normalizedSubFolder.Contains('\\'))
            {
                throw new ArgumentException("Invalid upload folder.");
            }

            var segments = normalizedSubFolder.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0 || segments.Any(segment => segment == "." || segment == ".."))
                throw new ArgumentException("Invalid upload folder.");

            var safeRelativeFolder = string.Join('/', segments);
            var wwwrootFull = Path.GetFullPath(_webRootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var targetDir = Path.GetFullPath(Path.Combine(wwwrootFull, safeRelativeFolder));
            if (!targetDir.StartsWith(wwwrootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Invalid upload folder.");

            Directory.CreateDirectory(targetDir);

            // Extension is validated by the caller and the stored name is a fresh GUID,
            // so the original file name can never escape the target folder.
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            string fileName = Guid.NewGuid().ToString() + extension;
            string fullPath = Path.Combine(targetDir, fileName);

            using (var stream = new FileStream(fullPath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            return Path.Combine(safeRelativeFolder, fileName).Replace("\\", "/");
        }
    }
}
