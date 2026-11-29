namespace AntigravityBackgroundStudio.Core.Models;

/// <summary>
/// Represents a persistent custom wallpaper saved in the local library.
/// </summary>
public sealed class SavedWallpaperEntry
{
    public string Id { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;
    public string? ThumbnailFileName { get; set; }
    public DateTimeOffset AddedUtc { get; set; }
    public DateTimeOffset LastUsedUtc { get; set; }
    public BackgroundSettings Settings { get; set; } = new();
}

/// <summary>
/// Represents an embedded preset wallpaper discovered from assembly resources.
/// </summary>
public sealed class PresetWallpaper
{
    public string ResourceName { get; init; } = string.Empty;
    public string Id { get; init; } = string.Empty;
    public string CategoryKey { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public byte[] ImageBytes { get; init; } = Array.Empty<byte>();
}
