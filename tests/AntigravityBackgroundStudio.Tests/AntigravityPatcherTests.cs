using System.IO;
using System.Text;
using AntigravityBackgroundStudio.Core.Asar;
using AntigravityBackgroundStudio.Core.Models;
using AntigravityBackgroundStudio.Core.Services;
using Xunit;

namespace AntigravityBackgroundStudio.Tests;

public sealed class AntigravityPatcherTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "ag_bg_patcher_tests_" + Guid.NewGuid().ToString("N"));

    private static readonly byte[] TinyPng =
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

    public AntigravityPatcherTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void ApplyRepatchUpdateDetectAndRestore_WorkSafelyWithPermanentBackup()
    {
        string installDir = CreateSyntheticAntigravityHubInstall("hub_normal", "101100011");
        string asarPath = Path.Combine(installDir, "resources", "app.asar");
        string backupPath = Path.Combine(installDir, "resources", "app.asar.bak");
        byte[] originalAsarBytes = File.ReadAllBytes(asarPath);

        var patcher = new AntigravityPatcher();
        var config = new AppConfig();

        var initialInspect = patcher.Inspect(installDir, config);
        Assert.True(initialInspect.IsValidInstall);
        Assert.Equal(PatchStatus.Original, initialInspect.Status);
        Assert.Equal("dist/utils.js", initialInspect.TargetEntryPath);
        Assert.Equal(PatchTargetKind.AntigravityHubJs, initialInspect.TargetKind);

        var dryRun = patcher.DryRunPatch(installDir, TinyPng, ".png", new BackgroundSettings { OpacityPercent = 70, BlurPx = 6, FitMode = BackgroundFitMode.Contain });
        Assert.True(dryRun.Success);
        Assert.Equal(originalAsarBytes, File.ReadAllBytes(asarPath));

        var firstPatch = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings { OpacityPercent = 82, BlurPx = 4, FitMode = BackgroundFitMode.Cover });
        Assert.True(firstPatch.Success);
        Assert.Equal(PatchStatus.Active, firstPatch.ResultingStatus);
        Assert.True(File.Exists(backupPath));
        Assert.Equal(originalAsarBytes, File.ReadAllBytes(backupPath));
        config.WasPatchEnabled = true;

        // Second patch must update markers without overwriting untouched app.asar.bak
        var secondPatch = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings { OpacityPercent = 50, BlurPx = 12, FitMode = BackgroundFitMode.Center });
        Assert.True(secondPatch.Success);
        Assert.Equal(originalAsarBytes, File.ReadAllBytes(backupPath));
        using (var patchedArchive = AsarArchive.Open(asarPath))
        {
            string js = patchedArchive.ReadFileText("dist/utils.js");
            Assert.Contains(AntigravityPatcher.CssStartMarker, js);
            Assert.Contains(AntigravityPatcher.CssEndMarker, js);
            Assert.Contains("blur(12px)", js);
            Assert.Contains("background-size: auto", js);
            Assert.Contains(".bg-sidebar", js);
            Assert.Equal(1, js.Split(AntigravityPatcher.CssStartMarker).Length - 1);
        }

        // Simulate Antigravity auto-update replacing app.asar with a fresh unpatched build
        RebuildAsarWithJsContent(asarPath, "function getHubWebContents(w){return w.wc;}\nfunction registerWindowWebContents(win, contents) { /* v2.37 */ }\n");
        byte[] updatedCleanBytes = File.ReadAllBytes(asarPath);

        var afterUpdate = patcher.Inspect(installDir, config);
        Assert.Equal(PatchStatus.ResetAfterUpdate, afterUpdate.Status);

        // Re-applying after update must refresh app.asar.bak to the NEW clean version before patching
        var reapplyAfterUpdate = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings());
        Assert.True(reapplyAfterUpdate.Success);
        Assert.Equal(updatedCleanBytes, File.ReadAllBytes(backupPath));

        var restore = patcher.RestoreOriginal(installDir);
        Assert.True(restore.Success);
        Assert.Equal(updatedCleanBytes, File.ReadAllBytes(asarPath));
        config.WasPatchEnabled = false;
        Assert.Equal(PatchStatus.Original, patcher.Inspect(installDir, config).Status);
    }

    [Fact]
    public void IntegrityFuseWithUnpackedAllowed_UsesUnpackedFallbackCleanly()
    {
        // Integrity enabled ('1' at idx 4), OnlyLoadAppFromAsar disabled ('0' at idx 5)
        string installDir = CreateSyntheticAntigravityHubInstall("hub_integrity_fallback", "101110011");
        string asarPath = Path.Combine(installDir, "resources", "app.asar");
        byte[] untouchedAsar = File.ReadAllBytes(asarPath);

        var patcher = new AntigravityPatcher();
        var apply = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings());

        Assert.True(apply.Success);
        Assert.True(apply.UsedUnpackedFallback);
        Assert.Equal(untouchedAsar, File.ReadAllBytes(asarPath));
        Assert.True(Directory.Exists(Path.Combine(installDir, "resources", "app")));
        Assert.Equal(PatchStatus.Active, patcher.Inspect(installDir).Status);

        var restore = patcher.RestoreOriginal(installDir);
        Assert.True(restore.Success);
        Assert.False(Directory.Exists(Path.Combine(installDir, "resources", "app")));
        Assert.Equal(PatchStatus.Original, patcher.Inspect(installDir).Status);
    }

    [Fact]
    public void IntegrityAndOnlyLoadFromAsarBothEnabled_RefusesCorruptingAsar()
    {
        string installDir = CreateSyntheticAntigravityHubInstall("hub_locked", "101111011");
        var patcher = new AntigravityPatcher();

        var report = patcher.Inspect(installDir);
        Assert.False(report.CanPatchSafely);

        var apply = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings());
        Assert.False(apply.Success);
        Assert.Equal("INTEGRITY_FUSE_BLOCKED", apply.ErrorCode);
    }

    [Fact]
    public void UnpackedCssMode_PatchesAndRestoresCleanly()
    {
        string installDir = Path.Combine(_tempRoot, "unpacked_css");
        string appDir = Path.Combine(installDir, "resources", "app");
        Directory.CreateDirectory(appDir);
        File.WriteAllText(Path.Combine(installDir, "Antigravity.exe"), "stub");
        string cssPath = Path.Combine(appDir, "styles.css");
        string originalCss = "body { background: #101010; }\n";
        File.WriteAllText(cssPath, originalCss);

        var patcher = new AntigravityPatcher();
        var inspect = patcher.Inspect(installDir);
        Assert.True(inspect.UsesUnpackedAppDirectory);
        Assert.Equal(PatchTargetKind.StylesheetCss, inspect.TargetKind);

        var apply = patcher.ApplyPatch(installDir, TinyPng, ".png", new BackgroundSettings { OpacityPercent = 75, BlurPx = 0 });
        Assert.True(apply.Success);
        string patchedCss = File.ReadAllText(cssPath);
        Assert.Contains(AntigravityPatcher.CssStartMarker, patchedCss);
        Assert.Contains("filter: none", patchedCss);

        var restore = patcher.RestoreOriginal(installDir);
        Assert.True(restore.Success);
        Assert.Equal(originalCss, File.ReadAllText(cssPath));
    }

    [Fact]
    public void BuildBackgroundCss_DoesNotBreakFixedPortalsOrModalDialogs()
    {
        string css = AntigravityPatcher.BuildBackgroundCss(
            "data:image/png;base64,AAAA",
            new BackgroundSettings { OpacityPercent = 80, BlurPx = 6, FitMode = BackgroundFitMode.Cover });

        // Must never override position/z-index on generic body children (breaks React portals)
        Assert.DoesNotContain("body > *", css);
        Assert.DoesNotContain("body > div", css);
        Assert.DoesNotContain("position: relative", css);
        Assert.DoesNotContain("backdrop-filter:", css);

        // Wallpaper and scrim must be isolated inside fixed negative-z pseudo-elements
        Assert.Contains("z-index: -2 !important;", css);
        Assert.Contains("z-index: -1 !important;", css);
        Assert.Contains("pointer-events: none !important;", css);

        // html, body rule itself must never set transform/filter/perspective (which break position: fixed)
        int htmlBodyEnd = css.IndexOf('}');
        string htmlBodyRule = css[..htmlBodyEnd];
        Assert.DoesNotContain("transform:", htmlBodyRule);
        Assert.DoesNotContain("filter:", htmlBodyRule);
        Assert.DoesNotContain("perspective:", htmlBodyRule);

        // Overlays/dialogs/menus/portals must be excluded from transparency leakage
        Assert.Contains("[role=\"dialog\"]", css);
        Assert.Contains("[role=\"alertdialog\"]", css);
        Assert.Contains("[aria-modal=\"true\"]", css);
        Assert.Contains("[role=\"menu\"]", css);
        Assert.Contains("[role=\"listbox\"]", css);
        Assert.Contains("[role=\"tooltip\"]", css);
        Assert.Contains("[data-radix-portal]", css);
        Assert.Contains("[data-radix-popper-content-wrapper]", css);
    }

    private string CreateSyntheticAntigravityHubInstall(string name, string fuseWire)
    {
        string installDir = Path.Combine(_tempRoot, name);
        string resourcesDir = Path.Combine(installDir, "resources");
        Directory.CreateDirectory(resourcesDir);
        File.WriteAllText(Path.Combine(installDir, "version"), "2.36.0");

        byte[] exeBytes = Encoding.ASCII.GetBytes("MZ...dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX\x01" + (char)fuseWire.Length + fuseWire);
        File.WriteAllBytes(Path.Combine(installDir, "Antigravity.exe"), exeBytes);

        string js = """
            function getHubWebContents(win) { return win.webContents; }
            function registerWindowWebContents(win, contents) {
                if (!win || !contents) { return; }
                win.registered = true;
            }
            """;
        RebuildAsarWithJsContent(Path.Combine(resourcesDir, "app.asar"), js);
        return installDir;
    }

    private void RebuildAsarWithJsContent(string asarPath, string jsContent)
    {
        string staging = Path.Combine(_tempRoot, "stage_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(staging, "dist"));
        File.WriteAllText(Path.Combine(staging, "package.json"), "{\"name\":\"antigravity\",\"version\":\"2.36.0\"}");
        File.WriteAllText(Path.Combine(staging, "dist", "utils.js"), jsContent);

        using var archive = AsarArchive.CreateFromDirectory(staging);
        archive.Save(asarPath);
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
