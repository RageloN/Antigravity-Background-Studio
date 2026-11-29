namespace AntigravityBackgroundStudio.Core.Models;

/// <summary>
/// Current patch state of the target Antigravity installation.
/// </summary>
public enum PatchStatus
{
    NotFound = 0,
    Original = 1,
    Active = 2,
    ResetAfterUpdate = 3,
}

/// <summary>
/// Persistent application configuration stored in %AppData%\AntigravityBackgroundStudio\config.json.
/// </summary>
public sealed class AppConfig
{
    public string Language { get; set; } = "tr";
    public string? AntigravityInstallPath { get; set; }
    public bool AutoRestoreOnStartup { get; set; }
    public bool WasPatchEnabled { get; set; }
    public string? ActiveSourceType { get; set; } // "saved" | "preset"
    public string? ActiveWallpaperId { get; set; } // SavedWallpaperEntry.Id or PresetWallpaper.FileName
    public string? LastPatchedAppVersion { get; set; }
    public string? LastPatchedAsarSha256 { get; set; }
    public BackgroundSettings CurrentSettings { get; set; } = new();
    public List<SavedWallpaperEntry> SavedWallpapers { get; set; } = new();
}
