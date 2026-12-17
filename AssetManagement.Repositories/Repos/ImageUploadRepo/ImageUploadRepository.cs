using AssetManagement.Repositories.IRepos.IImageUpload;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace AssetManagement.Repositories.Repos.ImageUploadRepo
{
    public class ImageUploadRepository : IImageUploadRepository
    {
        private const long MaxFileSizeBytes = 10 * 1024 * 1024; // 10 MB
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".gif"
        };

        private readonly IWebHostEnvironment _env;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ImageUploadRepository(IWebHostEnvironment env, IHttpContextAccessor httpContextAccessor)
        {
            _env = env;
            _httpContextAccessor = httpContextAccessor;
        }

        private string GetWebRootPath() =>
            string.IsNullOrWhiteSpace(_env.WebRootPath)
                ? Path.Combine(_env.ContentRootPath, "wwwroot")
                : _env.WebRootPath;

        public void ImageDelete(string imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
            {
                return;
            }

            if (!Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri))
            {
                return;
            }

            var rootPath = Path.GetFullPath(GetWebRootPath());
            var relativePath = uri.AbsolutePath.TrimStart('/');
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return;
            }

            var filePath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
            // Prevent path traversal outside wwwroot
            if (!filePath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }

        public async Task<string> ImageUpload(IFormFile file)
        {
            if (file == null || file.Length <= 0)
            {
                throw new ArgumentException("Image file cannot be empty.", nameof(file));
            }

            if (file.Length > MaxFileSizeBytes)
            {
                throw new InvalidOperationException($"Image size exceeds the {MaxFileSizeBytes / (1024 * 1024)} MB limit.");
            }

            var extension = Path.GetExtension(file.FileName);
            if (string.IsNullOrWhiteSpace(extension) || !AllowedExtensions.Contains(extension))
            {
                throw new InvalidOperationException("Unsupported image format. Allowed formats: .jpg, .jpeg, .png, .webp, .gif.");
            }

            var rootPath = GetWebRootPath();
            var imagesFolder = Path.Combine(rootPath, "images");
            Directory.CreateDirectory(imagesFolder);

            var fileName = $"{Guid.NewGuid()}{extension.ToLowerInvariant()}";
            var filePath = Path.Combine(imagesFolder, fileName);

            await using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await file.CopyToAsync(stream);
            }

            var request = _httpContextAccessor.HttpContext?.Request;
            return request != null
                ? $"{request.Scheme}://{request.Host}/images/{fileName}"
                : $"/images/{fileName}";
        }
    }
}