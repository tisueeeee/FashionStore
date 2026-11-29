namespace FashionStore.Services;

public interface IDocumentStorage
{
    /// <summary>
    /// Validates and saves an uploaded SSM business registration document (PDF, JPG, PNG up to 10MB).
    /// Returns the web-relative URL path, or an error message.
    /// </summary>
    Task<(string? RelativePath, string? Error)> SaveSsmDocumentAsync(IFormFile? file);
}

public class DocumentStorage : IDocumentStorage
{
    private const long MaxBytes = 10 * 1024 * 1024; // 10 MB
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".jpg", ".jpeg", ".png"
    };

    private readonly IWebHostEnvironment _env;
    private readonly ILogger<DocumentStorage> _logger;

    public DocumentStorage(IWebHostEnvironment env, ILogger<DocumentStorage> logger)
    {
        _env = env;
        _logger = logger;
    }

    public async Task<(string? RelativePath, string? Error)> SaveSsmDocumentAsync(IFormFile? file)
    {
        if (file == null || file.Length == 0)
            return (null, "Please upload your SSM business registration document.");

        if (file.Length > MaxBytes)
            return (null, "The SSM document must be 10 MB or smaller.");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            return (null, "Only PDF, JPG, or PNG document files are accepted.");

        // Validate MIME type
        var mime = file.ContentType.ToLowerInvariant();
        if (mime != "application/pdf" && mime != "image/jpeg" && mime != "image/png" && mime != "image/pjpeg")
            return (null, "The uploaded file content type is not supported.");

        // Inspect header bytes (magic numbers) to prevent file extension spoofing
        try
        {
            await using var stream = file.OpenReadStream();
            var header = new byte[8];
            var bytesRead = await stream.ReadAsync(header, 0, header.Length);
            if (bytesRead < 4)
                return (null, "The uploaded document is invalid or corrupted.");

            bool isValidMagic = ext switch
            {
                ".pdf" => header[0] == 0x25 && header[1] == 0x50 && header[2] == 0x44 && header[3] == 0x46, // %PDF
                ".jpg" or ".jpeg" => header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,           // JPEG
                ".png" => header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47, // PNG
                _ => false
            };

            if (!isValidMagic)
                return (null, "The file content does not match its file extension. Please upload an authentic PDF or image document.");

            // Reset stream position for copying to disk
            stream.Position = 0;

            var targetDir = Path.Combine(_env.WebRootPath, "uploads", "documents");
            Directory.CreateDirectory(targetDir);

            var safeFileName = $"ssm_{Guid.NewGuid():N}{ext}";
            var fullPath = Path.Combine(targetDir, safeFileName);

            await using var output = File.Create(fullPath);
            await stream.CopyToAsync(output);

            _logger.LogInformation("SSM document saved successfully at {Path}", fullPath);
            return ($"/uploads/documents/{safeFileName}", null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save SSM document: {FileName}", file.FileName);
            return (null, "An error occurred while saving the document. Please try again.");
        }
    }
}
