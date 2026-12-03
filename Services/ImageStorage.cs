using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace FashionStore.Services;

public interface IImageStorage
{
    /// <summary>Validates and saves an uploaded image. Returns a web path like /uploads/products/abc.jpg, or an error.</summary>
    Task<(string? RelativePath, string? Error)> SaveAsync(IFormFile file, string folder);
    void Delete(string? relativePath);
}

public class ImageStorage : IImageStorage
{
    private static readonly string[] AllowedExtensions = [".jpg", ".jpeg", ".png", ".webp"];
    private static readonly string[] AllowedFolders = ["products", "logos", "avatars", "refunds", "reviews"];
    private const long MaxBytes = 15 * 1024 * 1024;
    private const string UrlPrefix = "/uploads/";

    // A phone photo can come in at 4000x3000+ and several MB; nobody on the site needs more than this
    // to fill a product card or a detail page, so anything bigger is shrunk down before it ever touches disk.
    private const int MaxEdge = 1600;

    private readonly string _root;

    public ImageStorage(IWebHostEnvironment env)
    {
        var web = env.WebRootPath ?? System.IO.Path.Combine(env.ContentRootPath, "wwwroot");
        _root = System.IO.Path.GetFullPath(System.IO.Path.Combine(web, "uploads"));
    }

    public async Task<(string? RelativePath, string? Error)> SaveAsync(IFormFile file, string folder)
    {
        if (!AllowedFolders.Contains(folder)) throw new ArgumentException("Unknown upload folder.", nameof(folder));
        if (file.Length == 0) return (null, "The file is empty.");
        if (file.Length > MaxBytes) return (null, "The image must be 15 MB or smaller.");

        var ext = System.IO.Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext)) return (null, "Only JPG, PNG or WEBP images are allowed.");

        // Do not trust the extension alone - check the real file signature.
        var header = new byte[12];
        int read;
        await using (var stream = file.OpenReadStream())
            read = await stream.ReadAsync(header.AsMemory(0, header.Length));

        var valid = ext switch
        {
            ".jpg" or ".jpeg" => read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF,
            ".png" => read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47,
            ".webp" => read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
                       && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P',
            _ => false
        };
        if (!valid) return (null, "That file is not a valid image.");

        // Decode for real (catches a file that merely *starts* with the right bytes), fix the orientation
        // a phone camera encodes in EXIF, and shrink anything bigger than we will ever display.
        Image image;
        try
        {
            await using var stream = file.OpenReadStream();
            image = await Image.LoadAsync(stream);
        }
        catch (Exception)
        {
            return (null, "That file is not a valid image.");
        }

        using (image)
        {
            image.Mutate(x => x.AutoOrient());
            if (image.Width > MaxEdge || image.Height > MaxEdge)
            {
                image.Mutate(x => x.Resize(new ResizeOptions
                {
                    Mode = ResizeMode.Max,
                    Size = new Size(MaxEdge, MaxEdge)
                }));
            }

            var dir = System.IO.Path.Combine(_root, folder);
            Directory.CreateDirectory(dir);
            var name = Guid.NewGuid().ToString("N") + ext;
            var fullPath = System.IO.Path.Combine(dir, name);

            IImageEncoder encoder = ext switch
            {
                ".png" => new PngEncoder(),
                ".webp" => new WebpEncoder { Quality = 85 },
                _ => new JpegEncoder { Quality = 85 }
            };

            await using (var target = File.Create(fullPath))
                await image.SaveAsync(target, encoder);

            return ($"{UrlPrefix}{folder}/{name}", null);
        }
    }

    public void Delete(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath) || !relativePath.StartsWith(UrlPrefix)) return;
        try
        {
            var full = System.IO.Path.GetFullPath(System.IO.Path.Combine(
                _root, relativePath[UrlPrefix.Length..].Replace('/', System.IO.Path.DirectorySeparatorChar)));
            if (full.StartsWith(_root + System.IO.Path.DirectorySeparatorChar) && File.Exists(full))
                File.Delete(full);
        }
        catch (IOException) { /* a leftover file is harmless */ }
    }
}
