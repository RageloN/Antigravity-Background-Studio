using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AntigravityBackgroundStudio.Core.Models;

namespace AntigravityBackgroundStudio.Core.Services;

/// <summary>
/// Manages persistent config.json, deduplicated custom wallpaper history in SavedWallpapers,
/// thumbnail generation, and embedded preset loading.
/// </summary>
public sealed class WallpaperLibraryService
{
    public const string DefaultAppFolderName = "AntigravityBackgroundStudio";
    public const string ConfigFileName = "config.json";
    public const string SavedWallpapersFolderName = "SavedWallpapers";
    public const string ThumbnailsFolderName = ".thumbs";
    public const string PresetResourcePrefix = "AntigravityBackgroundStudio.Presets.";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
    };

    public string RootDirectory { get; }
    public string ConfigFilePath { get; }
    public string SavedWallpapersDirectory { get; }
    public string ThumbnailsDirectory { get; }

    public WallpaperLibraryService(string? rootDirectory = null)
    {
        string baseDir = string.IsNullOrWhiteSpace(rootDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), DefaultAppFolderName)
            : Path.GetFullPath(rootDirectory);

        RootDirectory = baseDir;
        ConfigFilePath = Path.Combine(baseDir, ConfigFileName);
        SavedWallpapersDirectory = Path.Combine(baseDir, SavedWallpapersFolderName);
        ThumbnailsDirectory = Path.Combine(SavedWallpapersDirectory, ThumbnailsFolderName);
    }

    public static bool IsSupportedImageFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return SupportedExtensions.Contains(Path.GetExtension(path));
    }

    public AppConfig LoadConfig()
    {
        EnsureDirectories();
        if (!File.Exists(ConfigFilePath))
        {
            return new AppConfig();
        }

        try
        {
            string json = File.ReadAllText(ConfigFilePath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
            config.CurrentSettings = (config.CurrentSettings ?? new BackgroundSettings()).Clone();
            config.SavedWallpapers ??= new List<SavedWallpaperEntry>();

            // Prune entries whose stored files were manually deleted by the user outside the app.
            config.SavedWallpapers = config.SavedWallpapers
                .Where(w => !string.IsNullOrWhiteSpace(w.StoredFileName) &&
                            File.Exists(GetStoredWallpaperPath(w)))
                .OrderByDescending(w => w.LastUsedUtc)
                .ToList();

            return config;
        }
        catch
        {
            return new AppConfig();
        }
    }

    public void SaveConfig(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        EnsureDirectories();

        string tempPath = $"{ConfigFilePath}.{Guid.NewGuid():N}.tmp";
        string json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, ConfigFilePath, overwrite: true);
    }

    /// <summary>
    /// Saves a user-chosen wallpaper into SavedWallpapers/, deduplicating by SHA-256 content hash,
    /// creates a thumbnail, and updates config.json.
    /// </summary>
    public SavedWallpaperEntry AddOrUpdateCustomWallpaper(
        AppConfig config,
        string sourceFilePath,
        BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);
        ArgumentNullException.ThrowIfNull(settings);

        if (!File.Exists(sourceFilePath))
        {
            throw new FileNotFoundException("Selected wallpaper file does not exist.", sourceFilePath);
        }

        string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
        if (!SupportedExtensions.Contains(ext))
        {
            throw new NotSupportedException($"Unsupported image extension: '{ext}'. Supported: .png, .jpg, .jpeg, .webp.");
        }

        EnsureDirectories();

        byte[] sourceBytes = File.ReadAllBytes(sourceFilePath);
        string sha256 = Convert.ToHexString(SHA256.HashData(sourceBytes)).ToLowerInvariant();
        DateTimeOffset now = DateTimeOffset.UtcNow;

        var existing = config.SavedWallpapers.FirstOrDefault(w =>
            string.Equals(w.Sha256, sha256, StringComparison.OrdinalIgnoreCase) &&
            File.Exists(GetStoredWallpaperPath(w)));

        if (existing is not null)
        {
            existing.LastUsedUtc = now;
            existing.Settings = settings.Clone();
            if (string.IsNullOrWhiteSpace(existing.ThumbnailFileName) ||
                !File.Exists(GetThumbnailPath(existing)))
            {
                existing.ThumbnailFileName = TryCreateThumbnail(sourceBytes, sha256) ?? existing.StoredFileName;
            }

            ReorderSavedList(config);
            SaveConfig(config);
            return existing;
        }

        string shortHash = sha256[..16];
        string storedFileName = $"{shortHash}{ext}";
        string storedFullPath = Path.Combine(SavedWallpapersDirectory, storedFileName);
        if (!File.Exists(storedFullPath))
        {
            File.WriteAllBytes(storedFullPath, sourceBytes);
        }

        string? thumbFileName = TryCreateThumbnail(sourceBytes, sha256) ?? storedFileName;

        var entry = new SavedWallpaperEntry
        {
            Id = shortHash,
            Sha256 = sha256,
            OriginalFileName = Path.GetFileName(sourceFilePath),
            StoredFileName = storedFileName,
            ThumbnailFileName = thumbFileName,
            AddedUtc = now,
            LastUsedUtc = now,
            Settings = settings.Clone(),
        };

        config.SavedWallpapers.Insert(0, entry);
        ReorderSavedList(config);
        SaveConfig(config);
        return entry;
    }

    /// <summary>
    /// Updates saved settings and last-used timestamp for an existing saved entry.
    /// </summary>
    public void TouchSavedWallpaper(AppConfig config, SavedWallpaperEntry entry, BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(settings);

        entry.LastUsedUtc = DateTimeOffset.UtcNow;
        entry.Settings = settings.Clone();
        ReorderSavedList(config);
        SaveConfig(config);
    }

    /// <summary>
    /// Removes a saved wallpaper entry from history and deletes its stored files if unreferenced.
    /// </summary>
    public bool RemoveSavedWallpaper(AppConfig config, string entryId)
    {
        ArgumentNullException.ThrowIfNull(config);
        var entry = config.SavedWallpapers.FirstOrDefault(w =>
            string.Equals(w.Id, entryId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            return false;
        }

        config.SavedWallpapers.Remove(entry);

        bool stillReferencedByFile = config.SavedWallpapers.Any(w =>
            string.Equals(w.StoredFileName, entry.StoredFileName, StringComparison.OrdinalIgnoreCase));
        if (!stillReferencedByFile)
        {
            TryDeleteFile(GetStoredWallpaperPath(entry));
        }

        if (!string.IsNullOrWhiteSpace(entry.ThumbnailFileName) &&
            !string.Equals(entry.ThumbnailFileName, entry.StoredFileName, StringComparison.OrdinalIgnoreCase))
        {
            bool thumbReferenced = config.SavedWallpapers.Any(w =>
                string.Equals(w.ThumbnailFileName, entry.ThumbnailFileName, StringComparison.OrdinalIgnoreCase));
            if (!thumbReferenced)
            {
                TryDeleteFile(GetThumbnailPath(entry));
            }
        }

        if (string.Equals(config.ActiveSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(config.ActiveWallpaperId, entry.Id, StringComparison.OrdinalIgnoreCase))
        {
            config.ActiveSourceType = null;
            config.ActiveWallpaperId = null;
        }

        SaveConfig(config);
        return true;
    }

    public string GetStoredWallpaperPath(SavedWallpaperEntry entry) =>
        Path.Combine(SavedWallpapersDirectory, entry.StoredFileName);

    public string GetThumbnailPath(SavedWallpaperEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.ThumbnailFileName) ||
            string.Equals(entry.ThumbnailFileName, entry.StoredFileName, StringComparison.OrdinalIgnoreCase))
        {
            return GetStoredWallpaperPath(entry);
        }

        return Path.Combine(ThumbnailsDirectory, entry.ThumbnailFileName);
    }

    /// <summary>
    /// Resolves the bytes and file extension for whichever wallpaper (saved or preset) is currently active in config.
    /// </summary>
    public (byte[] Bytes, string Extension)? ResolveActiveWallpaperBytes(AppConfig config, Assembly? resourceAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        if (string.IsNullOrWhiteSpace(config.ActiveWallpaperId))
        {
            return null;
        }

        if (string.Equals(config.ActiveSourceType, "saved", StringComparison.OrdinalIgnoreCase))
        {
            var saved = config.SavedWallpapers.FirstOrDefault(w =>
                string.Equals(w.Id, config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase));
            if (saved is null)
            {
                return null;
            }

            string path = GetStoredWallpaperPath(saved);
            if (!File.Exists(path))
            {
                return null;
            }

            return (File.ReadAllBytes(path), Path.GetExtension(path));
        }

        if (string.Equals(config.ActiveSourceType, "preset", StringComparison.OrdinalIgnoreCase))
        {
            var presets = LoadEmbeddedPresets(resourceAssembly);
            var preset = presets.FirstOrDefault(p =>
                string.Equals(p.Id, config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.FileName, config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase));
            if (preset is not null)
            {
                return (preset.ImageBytes, Path.GetExtension(preset.FileName));
            }
        }

        return null;
    }

    /// <summary>
    /// Enumerates all preset wallpapers embedded under Assets/Presets/ (with optional Category subfolders).
    /// </summary>
    public static IReadOnlyList<PresetWallpaper> LoadEmbeddedPresets(Assembly? assembly = null)
    {
        var targetAssembly = assembly ?? Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var presets = new List<PresetWallpaper>();

        foreach (string resName in targetAssembly.GetManifestResourceNames()
                     .Where(n => n.StartsWith(PresetResourcePrefix, StringComparison.OrdinalIgnoreCase))
                     .OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            string relPath = resName[PresetResourcePrefix.Length..].Replace('\\', '/').Trim('/');
            if (!IsSupportedImageFile(relPath))
            {
                continue;
            }

            string[] parts = relPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string categoryKey = parts.Length > 1 ? parts[0] : "Genel";
            string fileName = parts[^1];

            using Stream? stream = targetAssembly.GetManifestResourceStream(resName);
            if (stream is null)
            {
                continue;
            }

            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            presets.Add(new PresetWallpaper
            {
                ResourceName = resName,
                Id = relPath,
                CategoryKey = categoryKey,
                FileName = fileName,
                DisplayName = FormatPresetDisplayName(fileName),
                ImageBytes = ms.ToArray(),
            });
        }

        return presets;
    }

    public static string LocalizeCategory(string categoryKey, bool isTurkish) => categoryKey.ToLowerInvariant() switch
    {
        "sade" or "minimal" => isTurkish ? "Sade" : "Minimal",
        "anime" => "Anime",
        "soyut" or "abstract" => isTurkish ? "Soyut" : "Abstract",
        "manzara" or "scenery" => isTurkish ? "Manzara" : "Scenery",
        "doga" or "doğa" or "nature" => isTurkish ? "Doğa" : "Nature",
        "uzay" or "space" => isTurkish ? "Uzay" : "Space",
        "araba" or "cars" => isTurkish ? "Araba" : "Cars",
        "oyun-film" or "oyun & film" or "games-film" or "games & film" => isTurkish ? "Oyun & Film" : "Games & Film",
        "siber" or "cyber" => isTurkish ? "Siber" : "Cyber",
        "genel" or "general" => isTurkish ? "Genel" : "General",
        _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(categoryKey.Replace('-', ' ').Replace('_', ' ').ToLowerInvariant()),
    };

    /// <summary>
    /// Converts raw image bytes into a data URI suitable for injection into Antigravity's Electron UI,
    /// gently downscaling oversized (> 3 MB) photos so renderer startup stays fast.
    /// </summary>
    public static string BuildOptimizedDataUri(byte[] imageBytes, string extension)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        const int MaxInlineBytes = 3 * 1024 * 1024;

        if (imageBytes.Length <= MaxInlineBytes)
        {
            string mime = GetMimeType(extension);
            return $"data:{mime};base64,{Convert.ToBase64String(imageBytes)}";
        }

        try
        {
            using var input = new MemoryStream(imageBytes);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            BitmapSource frame = decoder.Frames[0];

            const double maxDimension = 2560.0;
            double scale = Math.Min(1.0, Math.Min(maxDimension / frame.PixelWidth, maxDimension / frame.PixelHeight));
            BitmapSource scaled = scale < 0.999
                ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                : frame;

            var encoder = new JpegBitmapEncoder { QualityLevel = 92 };
            encoder.Frames.Add(BitmapFrame.Create(scaled));

            using var output = new MemoryStream();
            encoder.Save(output);
            return $"data:image/jpeg;base64,{Convert.ToBase64String(output.ToArray())}";
        }
        catch
        {
            string mime = GetMimeType(extension);
            return $"data:{mime};base64,{Convert.ToBase64String(imageBytes)}";
        }
    }

    public static string GetMimeType(string? extension) => (extension ?? string.Empty).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => "image/png",
    };

    public static string FormatPresetDisplayName(string fileName)
    {
        string stem = Path.GetFileNameWithoutExtension(fileName);
        stem = Regex.Replace(stem, @"^\d+[-_\s]*", string.Empty);
        stem = stem.Replace('-', ' ').Replace('_', ' ').Trim();
        if (string.IsNullOrEmpty(stem))
        {
            return fileName;
        }

        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(stem.ToLowerInvariant());
    }

    private string? TryCreateThumbnail(byte[] sourceBytes, string sha256)
    {
        try
        {
            using var input = new MemoryStream(sourceBytes);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count == 0)
            {
                return null;
            }

            BitmapSource frame = decoder.Frames[0];
            double scale = Math.Min(1.0, Math.Min(320.0 / Math.Max(1, frame.PixelWidth), 200.0 / Math.Max(1, frame.PixelHeight)));
            BitmapSource resized = scale < 1.0
                ? new TransformedBitmap(frame, new ScaleTransform(scale, scale))
                : frame;

            string thumbName = $"{sha256[..16]}.jpg";
            string thumbPath = Path.Combine(ThumbnailsDirectory, thumbName);

            var encoder = new JpegBitmapEncoder { QualityLevel = 84 };
            encoder.Frames.Add(BitmapFrame.Create(resized));

            using var fs = new FileStream(thumbPath, FileMode.Create, FileAccess.Write, FileShare.None);
            encoder.Save(fs);
            return thumbName;
        }
        catch
        {
            return null;
        }
    }

    private void EnsureDirectories()
    {
        Directory.CreateDirectory(RootDirectory);
        Directory.CreateDirectory(SavedWallpapersDirectory);
        Directory.CreateDirectory(ThumbnailsDirectory);
    }

    private static void ReorderSavedList(AppConfig config)
    {
        config.SavedWallpapers = config.SavedWallpapers
            .OrderByDescending(w => w.LastUsedUtc)
            .ToList();
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore transient file lock on cleanup.
        }
    }
}
