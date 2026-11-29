namespace AntigravityBackgroundStudio.Core.Models;

/// <summary>
/// Supported CSS background sizing modes.
/// </summary>
public enum BackgroundFitMode
{
    Cover = 0,
    Contain = 1,
    Center = 2,
}

/// <summary>
/// Visual appearance parameters applied to the selected wallpaper.
/// </summary>
public sealed class BackgroundSettings
{
    public const int DefaultOpacityPercent = 82;
    public const int MinOpacityPercent = 0;
    public const int MaxOpacityPercent = 95;
    public const int DefaultBlurPx = 4;
    public const int MinBlurPx = 0;
    public const int MaxBlurPx = 20;

    /// <summary>
    /// Darkening overlay percentage (0..95) so foreground text stays legible.
    /// </summary>
    public int OpacityPercent { get; set; } = DefaultOpacityPercent;

    /// <summary>
    /// Gaussian blur radius in pixels (0..20).
    /// </summary>
    public int BlurPx { get; set; } = DefaultBlurPx;

    /// <summary>
    /// Background image placement mode.
    /// </summary>
    public BackgroundFitMode FitMode { get; set; } = BackgroundFitMode.Cover;

    public BackgroundSettings Clone() => new()
    {
        OpacityPercent = Math.Clamp(OpacityPercent, MinOpacityPercent, MaxOpacityPercent),
        BlurPx = Math.Clamp(BlurPx, MinBlurPx, MaxBlurPx),
        FitMode = Enum.IsDefined(FitMode) ? FitMode : BackgroundFitMode.Cover,
    };
}
