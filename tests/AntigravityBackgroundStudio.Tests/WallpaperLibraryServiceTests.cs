using System.IO;
using AntigravityBackgroundStudio.Core.Models;
using AntigravityBackgroundStudio.Core.Services;
using Xunit;

namespace AntigravityBackgroundStudio.Tests;

public sealed class WallpaperLibraryServiceTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "ag_bg_lib_tests_" + Guid.NewGuid().ToString("N"));

    private static readonly byte[] SamplePng =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
        0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
        0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
        0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
        0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
        0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
        0x42, 0x60, 0x82
    ];

    public WallpaperLibraryServiceTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void AddOrUpdateCustomWallpaper_DeduplicatesBySha256AndPersistsMetadata()
    {
        string storeDir = Path.Combine(_tempRoot, "appdata");
        var service = new WallpaperLibraryService(storeDir);
        var config = service.LoadConfig();

        string fileA = Path.Combine(_tempRoot, "photo-one.png");
        string fileB = Path.Combine(_tempRoot, "photo-duplicate.png");
        File.WriteAllBytes(fileA, SamplePng);
        File.WriteAllBytes(fileB, SamplePng);

        var first = service.AddOrUpdateCustomWallpaper(config, fileA, new BackgroundSettings { OpacityPercent = 80, BlurPx = 3, FitMode = BackgroundFitMode.Cover });
        var second = service.AddOrUpdateCustomWallpaper(config, fileB, new BackgroundSettings { OpacityPercent = 65, BlurPx = 10, FitMode = BackgroundFitMode.Contain });

        Assert.Equal(first.Id, second.Id);
        Assert.Single(config.SavedWallpapers);
        Assert.Single(Directory.GetFiles(service.SavedWallpapersDirectory));

        var reloaded = service.LoadConfig();
        Assert.Single(reloaded.SavedWallpapers);
        Assert.Equal(65, reloaded.SavedWallpapers[0].Settings.OpacityPercent);
        Assert.Equal(10, reloaded.SavedWallpapers[0].Settings.BlurPx);
        Assert.Equal(BackgroundFitMode.Contain, reloaded.SavedWallpapers[0].Settings.FitMode);

        // Removing deletes both config entry and stored image
        Assert.True(service.RemoveSavedWallpaper(reloaded, first.Id));
        Assert.Empty(reloaded.SavedWallpapers);
        Assert.Empty(Directory.GetFiles(service.SavedWallpapersDirectory));
    }

    [Fact]
    public void FormatPresetDisplayName_FormatsNumericPrefixAndHyphens()
    {
        Assert.Equal("Midnight Nebula", WallpaperLibraryService.FormatPresetDisplayName("01-midnight-nebula.png"));
        Assert.Equal("Catppuccin Aurora", WallpaperLibraryService.FormatPresetDisplayName("02_catppuccin_aurora.jpg"));
    }

    [Theory]
    [InlineData("Sade", true, "Sade")]
    [InlineData("Sade", false, "Minimal")]
    [InlineData("Manzara", true, "Manzara")]
    [InlineData("Manzara", false, "Scenery")]
    [InlineData("Oyun-Film", true, "Oyun & Film")]
    [InlineData("Oyun-Film", false, "Games & Film")]
    [InlineData("Anime", true, "Anime")]
    [InlineData("Soyut", false, "Abstract")]
    public void LocalizeCategory_MapsKnownAndCustomCategories(string key, bool isTurkish, string expected)
    {
        Assert.Equal(expected, WallpaperLibraryService.LocalizeCategory(key, isTurkish));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup failure.
        }
    }
}
