namespace LeagueApi.Services;

/// <summary>
/// Stores uploaded photos on disk (Photos:Path, default App_Data/photos, git-ignored), one file per photo,
/// named by the Photos.Id GUID. Only JPEG, PNG and WebP are accepted, checked by their first bytes (not the file name).
/// </summary>
public class PhotoStorage
{
    public const long MaxBytes = 10 * 1024 * 1024;
    private readonly string _root;

    public PhotoStorage(IConfiguration configuration, IHostEnvironment environment)
    {
        var path = configuration["Photos:Path"] ?? "App_Data/photos";
        _root = Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(environment.ContentRootPath, path));
        Directory.CreateDirectory(_root);
    }

    /// <summary>Returns the content type (image/jpeg, image/png, image/webp) or null if the bytes aren't one of them.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> head)
    {
        if (head.Length >= 3 && head[0] == 0xFF && head[1] == 0xD8 && head[2] == 0xFF) return "image/jpeg";
        if (head.Length >= 8 && head[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (head.Length >= 12 && head[..4].SequenceEqual("RIFF"u8) && head[8..12].SequenceEqual("WEBP"u8)) return "image/webp";
        return null;
    }

    public async Task SaveAsync(Guid id, Stream content, CancellationToken ct)
    {
        await using var file = File.Create(PathFor(id));
        await content.CopyToAsync(file, ct);
    }

    /// <summary>Full path and content type of a stored photo, or null if the file is missing.</summary>
    public (string Path, string ContentType)? Find(Guid id)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return null;
        Span<byte> head = stackalloc byte[12];
        using (var file = File.OpenRead(path))
        {
            var read = file.Read(head);
            head = head[..read];
        }
        return (path, DetectContentType(head) ?? "application/octet-stream");
    }

    public void Delete(Guid id)
    {
        var path = PathFor(id);
        if (File.Exists(path)) File.Delete(path);
    }

    private string PathFor(Guid id) => Path.Combine(_root, id.ToString("N"));
}
