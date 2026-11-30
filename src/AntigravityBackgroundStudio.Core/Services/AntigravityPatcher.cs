using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AntigravityBackgroundStudio.Core.Asar;
using AntigravityBackgroundStudio.Core.Models;

namespace AntigravityBackgroundStudio.Core.Services;

public enum PatchTargetKind
{
    Unknown = 0,
    AntigravityHubJs = 1,
    StylesheetCss = 2,
    DocumentHtml = 3,
}

public sealed record PatchInspectionReport(
    bool IsValidInstall,
    string InstallDirectory,
    string? AppVersion,
    PatchStatus Status,
    bool UsesUnpackedAppDirectory,
    bool BackupExists,
    bool BackupIsClean,
    string? TargetEntryPath,
    PatchTargetKind TargetKind,
    ElectronFuseReport FuseReport,
    bool CanPatchSafely,
    string? DiagnosticError);

public sealed record PatchOperationResult(
    bool Success,
    PatchStatus ResultingStatus,
    string? TargetEntryPath,
    bool UsedUnpackedFallback,
    string? AppAsarSha256,
    string? ErrorCode,
    string Message);

/// <summary>
/// Safely inspects, patches, restores, and verifies Antigravity's Electron bundle
/// (resources\app.asar with automatic fallback for unpacked resources\app).
/// </summary>
public sealed class AntigravityPatcher
{
    public const string CssStartMarker = "/* AG-BG-START */";
    public const string CssEndMarker = "/* AG-BG-END */";
    public const string HtmlStartMarker = "<!-- AG-BG-START -->";
    public const string HtmlEndMarker = "<!-- AG-BG-END -->";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private const string UnpackedFallbackSentinelFile = ".ag-bg-unpacked";
    private const string UnpackedFileBackupSuffix = ".ag-bak";

    private static readonly string[] PreferredCssTargets =
    [
        "out/vs/workbench/workbench.desktop.main.css",
        "workbench.desktop.main.css",
        "styles.css",
        "index.css",
    ];

    private static readonly string[] PreferredHtmlTargets =
    [
        "index.html",
        "out/vs/code/electron-sandbox/workbench/workbench.html",
    ];

    /// <summary>
    /// Performs a 100% read-only inspection of the Antigravity installation, Electron fuses,
    /// ASAR structure, target entry point, and current patch status.
    /// </summary>
    public PatchInspectionReport Inspect(string? installDirectory, AppConfig? config = null)
    {
        if (string.IsNullOrWhiteSpace(installDirectory) || !AntigravityLocator.IsValidInstallDirectory(installDirectory))
        {
            return new PatchInspectionReport(
                IsValidInstall: false,
                InstallDirectory: installDirectory ?? string.Empty,
                AppVersion: null,
                Status: PatchStatus.NotFound,
                UsesUnpackedAppDirectory: false,
                BackupExists: false,
                BackupIsClean: false,
                TargetEntryPath: null,
                TargetKind: PatchTargetKind.Unknown,
                FuseReport: new ElectronFuseReport(),
                CanPatchSafely: false,
                DiagnosticError: "Antigravity installation directory not found or missing resources\\app.asar.");
        }

        string fullDir = Path.GetFullPath(installDirectory);
        string exePath = Path.Combine(fullDir, AntigravityLocator.ExecutableFileName);
        string resourcesDir = Path.Combine(fullDir, "resources");
        string asarPath = Path.Combine(resourcesDir, "app.asar");
        string backupAsarPath = Path.Combine(resourcesDir, "app.asar.bak");
        string unpackedDir = Path.Combine(resourcesDir, "app");

        ElectronFuseReport fuses = ElectronFuseInspector.Inspect(exePath);
        string? appVersion = AntigravityLocator.TryReadAppVersion(fullDir);

        bool unpackedExists = Directory.Exists(unpackedDir);
        string? unpackedTargetRel = unpackedExists ? FindTargetInDirectory(unpackedDir, out _) : null;
        bool useUnpacked = unpackedExists && unpackedTargetRel is not null;

        bool backupExists = File.Exists(backupAsarPath);
        bool backupClean = backupExists && !DoesAsarContainMarker(backupAsarPath);

        string? targetPath = null;
        PatchTargetKind targetKind = PatchTargetKind.Unknown;
        bool hasMarker = false;
        string? diagnosticError = null;

        try
        {
            if (useUnpacked)
            {
                targetPath = FindTargetInDirectory(unpackedDir, out targetKind);
                if (targetPath is not null)
                {
                    string diskTarget = Path.Combine(unpackedDir, targetPath.Replace('/', Path.DirectorySeparatorChar));
                    string content = File.ReadAllText(diskTarget);
                    hasMarker = ContainsMarker(content);
                    string diskBak = diskTarget + UnpackedFileBackupSuffix;
                    if (!backupExists && File.Exists(diskBak))
                    {
                        backupExists = true;
                        backupClean = !ContainsMarker(File.ReadAllText(diskBak));
                    }
                }
            }
            else if (File.Exists(asarPath))
            {
                using var archive = AsarArchive.Open(asarPath);
                targetPath = FindTargetInAsar(archive, out targetKind);
                if (targetPath is not null)
                {
                    string content = archive.ReadFileText(targetPath);
                    hasMarker = ContainsMarker(content);
                }
                else
                {
                    diagnosticError = "No patchable entry point (dist/utils.js, CSS, or HTML) was found inside app.asar.";
                }
            }
        }
        catch (Exception ex)
        {
            diagnosticError = ex.Message;
        }

        PatchStatus status = hasMarker
            ? PatchStatus.Active
            : (config?.WasPatchEnabled == true ? PatchStatus.ResetAfterUpdate : PatchStatus.Original);

        bool canPatch = targetPath is not null &&
                        diagnosticError is null &&
                        (useUnpacked || !fuses.BlocksAsarModification || fuses.AllowsUnpackedAppFallback);

        if (targetPath is not null && !useUnpacked && fuses.BlocksAsarModification && !fuses.AllowsUnpackedAppFallback)
        {
            diagnosticError = "Electron EnableEmbeddedAsarIntegrityValidation and OnlyLoadAppFromAsar fuses are both enabled.";
        }

        return new PatchInspectionReport(
            IsValidInstall: true,
            InstallDirectory: fullDir,
            AppVersion: appVersion,
            Status: status,
            UsesUnpackedAppDirectory: useUnpacked,
            BackupExists: backupExists,
            BackupIsClean: backupClean,
            TargetEntryPath: targetPath,
            TargetKind: targetKind,
            FuseReport: fuses,
            CanPatchSafely: canPatch,
            DiagnosticError: diagnosticError);
    }

    /// <summary>
    /// Runs a non-destructive dry-run verification against the installation without modifying any files on disk.
    /// </summary>
    public PatchOperationResult DryRunPatch(
        string installDirectory,
        byte[] imageBytes,
        string imageExtension,
        BackgroundSettings settings)
    {
        var report = Inspect(installDirectory);
        if (!report.IsValidInstall || !report.CanPatchSafely || report.TargetEntryPath is null)
        {
            return new PatchOperationResult(
                Success: false,
                ResultingStatus: report.Status,
                TargetEntryPath: report.TargetEntryPath,
                UsedUnpackedFallback: report.UsesUnpackedAppDirectory,
                AppAsarSha256: null,
                ErrorCode: "DRY_RUN_INVALID",
                Message: report.DiagnosticError ?? "Installation cannot be patched.");
        }

        string dataUri = WallpaperLibraryService.BuildOptimizedDataUri(imageBytes, imageExtension);
        string css = BuildBackgroundCss(dataUri, settings);

        if (report.UsesUnpackedAppDirectory)
        {
            string diskTarget = Path.Combine(
                report.InstallDirectory,
                "resources",
                "app",
                report.TargetEntryPath.Replace('/', Path.DirectorySeparatorChar));
            string original = File.ReadAllText(diskTarget);
            string patched = PatchTargetContent(original, report.TargetKind, css);
            string restored = StripMarkers(patched);
            if (!ContainsMarker(patched) || ContainsMarker(restored))
            {
                return new PatchOperationResult(false, report.Status, report.TargetEntryPath, true, null, "MARKER_VERIFY_FAILED", "Dry-run patch/strip round-trip failed.");
            }
        }
        else
        {
            string asarPath = Path.Combine(report.InstallDirectory, "resources", "app.asar");
            using var archive = AsarArchive.Open(asarPath);
            string original = archive.ReadFileText(report.TargetEntryPath);
            string patched = PatchTargetContent(original, report.TargetKind, css);
            string restored = StripMarkers(patched);
            if (!ContainsMarker(patched) || ContainsMarker(restored))
            {
                return new PatchOperationResult(false, report.Status, report.TargetEntryPath, false, null, "MARKER_VERIFY_FAILED", "Dry-run patch/strip round-trip failed.");
            }

            archive.WriteFileText(report.TargetEntryPath, patched);
            using var mem = new MemoryStream();
            archive.Save(mem);
            mem.Position = 0;
            using var verified = AsarArchive.Open(mem);
            string roundTripped = verified.ReadFileText(report.TargetEntryPath);
            if (!string.Equals(patched, roundTripped, StringComparison.Ordinal))
            {
                return new PatchOperationResult(false, report.Status, report.TargetEntryPath, false, null, "ASAR_VERIFY_FAILED", "Repacked ASAR in-memory verification mismatch.");
            }
        }

        return new PatchOperationResult(
            Success: true,
            ResultingStatus: report.Status,
            TargetEntryPath: report.TargetEntryPath,
            UsedUnpackedFallback: report.UsesUnpackedAppDirectory || report.FuseReport.BlocksAsarModification,
            AppAsarSha256: null,
            ErrorCode: null,
            Message: $"Dry-run succeeded on '{report.TargetEntryPath}' ({report.TargetKind}) without touching disk.");
    }

    /// <summary>
    /// Applies the selected wallpaper and visual settings safely, creating or refreshing the clean
    /// permanent backup (app.asar.bak) before patching.
    /// </summary>
    public PatchOperationResult ApplyPatch(
        string installDirectory,
        byte[] imageBytes,
        string imageExtension,
        BackgroundSettings settings)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        ArgumentNullException.ThrowIfNull(settings);

        var report = Inspect(installDirectory);
        if (!report.IsValidInstall)
        {
            return new PatchOperationResult(false, PatchStatus.NotFound, null, false, null, "NOT_FOUND",
                report.DiagnosticError ?? "Antigravity not found.");
        }

        if (!report.CanPatchSafely || report.TargetEntryPath is null)
        {
            return new PatchOperationResult(false, report.Status, report.TargetEntryPath, report.UsesUnpackedAppDirectory, null,
                report.FuseReport.BlocksAsarModification ? "INTEGRITY_FUSE_BLOCKED" : "NO_TARGET",
                report.DiagnosticError ?? "Unable to patch Antigravity safely.");
        }

        string resourcesDir = Path.Combine(report.InstallDirectory, "resources");
        string asarPath = Path.Combine(resourcesDir, "app.asar");
        string backupAsarPath = Path.Combine(resourcesDir, "app.asar.bak");
        string unpackedDir = Path.Combine(resourcesDir, "app");

        string dataUri = WallpaperLibraryService.BuildOptimizedDataUri(imageBytes, imageExtension);
        string css = BuildBackgroundCss(dataUri, settings);

        if (report.UsesUnpackedAppDirectory)
        {
            string diskTarget = Path.Combine(unpackedDir, report.TargetEntryPath.Replace('/', Path.DirectorySeparatorChar));
            PatchUnpackedTargetFile(diskTarget, report.TargetKind, css);
            return new PatchOperationResult(
                Success: true,
                ResultingStatus: PatchStatus.Active,
                TargetEntryPath: report.TargetEntryPath,
                UsedUnpackedFallback: true,
                AppAsarSha256: null,
                ErrorCode: null,
                Message: "Unpacked Antigravity target patched successfully.");
        }

        // Integrity Fuse Safe Workaround: if embedded ASAR integrity validation is enabled
        // and OnlyLoadAppFromAsar is disabled, unpack app.asar into resources\app\ without altering app.asar.
        if (report.FuseReport.BlocksAsarModification && report.FuseReport.AllowsUnpackedAppFallback)
        {
            using (var archive = AsarArchive.Open(asarPath))
            {
                archive.UnpackAll(unpackedDir, overwrite: true);
            }

            CopyDirectoryContents(asarPath + ".unpacked", unpackedDir);
            File.WriteAllText(Path.Combine(unpackedDir, UnpackedFallbackSentinelFile), DateTimeOffset.UtcNow.ToString("O"));
            string diskTarget = Path.Combine(unpackedDir, report.TargetEntryPath.Replace('/', Path.DirectorySeparatorChar));
            PatchUnpackedTargetFile(diskTarget, report.TargetKind, css);

            return new PatchOperationResult(
                Success: true,
                ResultingStatus: PatchStatus.Active,
                TargetEntryPath: report.TargetEntryPath,
                UsedUnpackedFallback: true,
                AppAsarSha256: null,
                ErrorCode: null,
                Message: "Electron ASAR integrity validation detected; patched via safe unpacked resources\\app fallback.");
        }

        // Native app.asar patching
        bool currentlyPatched;
        string targetOriginalOrCurrent;
        using (var readArchive = AsarArchive.Open(asarPath))
        {
            targetOriginalOrCurrent = readArchive.ReadFileText(report.TargetEntryPath);
            currentlyPatched = ContainsMarker(targetOriginalOrCurrent);
        }

        // Only write app.asar.bak from an UNPATCHED app.asar (first patch or after an Antigravity update).
        // Never overwrite an untouched original backup with an already-patched app.asar.
        if (!currentlyPatched)
        {
            AtomicCopyFile(asarPath, backupAsarPath);
        }

        string patchedContent = PatchTargetContent(targetOriginalOrCurrent, report.TargetKind, css);
        using (var writeArchive = AsarArchive.Open(asarPath))
        {
            writeArchive.WriteFileText(report.TargetEntryPath, patchedContent);
            writeArchive.Save(asarPath);
        }

        string newHash = ComputeFileSha256(asarPath);
        return new PatchOperationResult(
            Success: true,
            ResultingStatus: PatchStatus.Active,
            TargetEntryPath: report.TargetEntryPath,
            UsedUnpackedFallback: false,
            AppAsarSha256: newHash,
            ErrorCode: null,
            Message: "Antigravity app.asar patched successfully.");
    }

    /// <summary>
    /// Restores the original unpatched Antigravity files from app.asar.bak or strips markers natively.
    /// </summary>
    public PatchOperationResult RestoreOriginal(string installDirectory)
    {
        var report = Inspect(installDirectory);
        if (!report.IsValidInstall)
        {
            return new PatchOperationResult(false, PatchStatus.NotFound, null, false, null, "NOT_FOUND",
                report.DiagnosticError ?? "Antigravity installation not found.");
        }

        string resourcesDir = Path.Combine(report.InstallDirectory, "resources");
        string asarPath = Path.Combine(resourcesDir, "app.asar");
        string backupAsarPath = Path.Combine(resourcesDir, "app.asar.bak");
        string unpackedDir = Path.Combine(resourcesDir, "app");

        if (Directory.Exists(unpackedDir))
        {
            string sentinelPath = Path.Combine(unpackedDir, UnpackedFallbackSentinelFile);
            if (File.Exists(sentinelPath))
            {
                Directory.Delete(unpackedDir, recursive: true);
                return new PatchOperationResult(true, PatchStatus.Original, report.TargetEntryPath, true, null, null,
                    "Removed unpacked fallback directory; Antigravity restored to original app.asar.");
            }

            if (report.TargetEntryPath is not null)
            {
                string diskTarget = Path.Combine(unpackedDir, report.TargetEntryPath.Replace('/', Path.DirectorySeparatorChar));
                string diskBak = diskTarget + UnpackedFileBackupSuffix;
                if (File.Exists(diskBak) && !ContainsMarker(File.ReadAllText(diskBak)))
                {
                    AtomicCopyFile(diskBak, diskTarget);
                }
                else if (File.Exists(diskTarget))
                {
                    string stripped = StripMarkers(File.ReadAllText(diskTarget));
                    File.WriteAllText(diskTarget, stripped, Utf8NoBom);
                }
            }

            return new PatchOperationResult(true, PatchStatus.Original, report.TargetEntryPath, true, null, null,
                "Restored original unpacked files.");
        }

        if (File.Exists(backupAsarPath) && !DoesAsarContainMarker(backupAsarPath))
        {
            AtomicCopyFile(backupAsarPath, asarPath);
            return new PatchOperationResult(true, PatchStatus.Original, report.TargetEntryPath, false, ComputeFileSha256(asarPath), null,
                "Restored original app.asar from permanent app.asar.bak backup.");
        }

        if (File.Exists(asarPath) && report.TargetEntryPath is not null)
        {
            using var archive = AsarArchive.Open(asarPath);
            string current = archive.ReadFileText(report.TargetEntryPath);
            if (ContainsMarker(current))
            {
                archive.WriteFileText(report.TargetEntryPath, StripMarkers(current));
                archive.Save(asarPath);
            }

            return new PatchOperationResult(true, PatchStatus.Original, report.TargetEntryPath, false, ComputeFileSha256(asarPath), null,
                "Stripped background patch markers from app.asar.");
        }

        return new PatchOperationResult(true, PatchStatus.Original, report.TargetEntryPath, false, null, null,
            "Antigravity is already in original state.");
    }

    public static string BuildBackgroundCss(string imageDataUri, BackgroundSettings rawSettings)
    {
        var settings = rawSettings.Clone();
        string sizeRule = settings.FitMode switch
        {
            BackgroundFitMode.Contain => "contain",
            BackgroundFitMode.Center => "auto",
            _ => "cover",
        };

        string opacityAlpha = (settings.OpacityPercent / 100.0).ToString("0.###", CultureInfo.InvariantCulture);
        string blurFilter = settings.BlurPx > 0 ? $"blur({settings.BlurPx}px)" : "none";
        string blurScale = settings.BlurPx > 0 ? "scale(1.04)" : "none";

        return $$"""
html, body {
  background-color: transparent !important;
  background-image: none !important;
}
#root:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]),
.theme-standalone:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]),
.agy-shell:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]),
.agy-shell.bg-background:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]),
body[data-agy-theme] .agy-shell:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]),
body[data-agy-theme] .agy-sheet:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *):not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]),
.agy-inset-shell:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *),
.dark .agy-inset-shell:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *),
body[data-agy-theme] .agy-inset-shell:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *) {
  --shell-canvas: transparent !important;
  background-color: transparent !important;
  background-image: none !important;
}
.agy-shell > .bg-sidebar:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([role="menu"]):not([role="listbox"]):not([role="tooltip"]):not([data-radix-portal]):not([data-radix-popper-content-wrapper]) {
  --color-sidebar: transparent !important;
  background-color: transparent !important;
  background-image: none !important;
}
[role="navigation"][aria-label="Sidebar"],
[role="navigation"][aria-label="Sidebar"].bg-sidebar,
.agy-inset-shell [data-testid="sidebar-split"] > :first-child:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]) {
  --color-sidebar: transparent !important;
  background-color: rgba(16, 18, 26, 0.14) !important;
  background-image: none !important;
}
[data-peek-surface="open"] [role="navigation"][aria-label="Sidebar"] {
  background-color: rgba(16, 18, 26, 0.82) !important;
}
body[data-agy-theme]:not(.dark) [role="navigation"][aria-label="Sidebar"],
body[data-agy-theme]:not(.dark) [role="navigation"][aria-label="Sidebar"].bg-sidebar,
body[data-agy-theme]:not(.dark) .agy-inset-shell [data-testid="sidebar-split"] > :first-child:not([role="dialog"]):not([role="alertdialog"]):not([aria-modal="true"]):not([data-radix-portal]) {
  background-color: rgba(255, 255, 255, 0.22) !important;
}
[role="navigation"][aria-label="Sidebar"] .agy-sidebar-raised,
[role="navigation"][aria-label="Sidebar"] .agy-sidebar-row[data-selected="true"] {
  --row-bg: transparent !important;
  background-color: rgba(255, 255, 255, 0.08) !important;
}
body[data-agy-theme]:not(.dark) [role="navigation"][aria-label="Sidebar"] .agy-sidebar-raised,
body[data-agy-theme]:not(.dark) [role="navigation"][aria-label="Sidebar"] .agy-sidebar-row[data-selected="true"] {
  background-color: rgba(15, 23, 42, 0.08) !important;
}
.agy-sheet[data-sheet-inset] [data-main-content-body]:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *),
.agy-inset-shell [data-side-panel-body]:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *) {
  background-color: rgba(16, 18, 26, 0.24) !important;
}
body[data-agy-theme]:not(.dark) .agy-sheet[data-sheet-inset] [data-main-content-body]:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *),
body[data-agy-theme]:not(.dark) .agy-inset-shell [data-side-panel-body]:not([role="dialog"] *):not([role="alertdialog"] *):not([aria-modal="true"] *):not([data-radix-portal] *):not([data-radix-popper-content-wrapper] *) {
  background-color: rgba(255, 255, 255, 0.28) !important;
}
[role="dialog"],
[role="alertdialog"],
[aria-modal="true"],
[role="menu"],
[role="listbox"],
[role="tooltip"],
[data-radix-portal],
[data-radix-popper-content-wrapper],
.surface-opaque {
  --shell-canvas: var(--sidebar, var(--background, #141720));
}
body::before {
  content: "" !important;
  position: fixed !important;
  inset: 0 !important;
  z-index: -2 !important;
  pointer-events: none !important;
  background-image: url("{{imageDataUri}}") !important;
  background-size: {{sizeRule}} !important;
  background-position: center center !important;
  background-repeat: no-repeat !important;
  filter: {{blurFilter}} !important;
  transform: {{blurScale}} !important;
}
body::after {
  content: "" !important;
  position: fixed !important;
  inset: 0 !important;
  z-index: -1 !important;
  pointer-events: none !important;
  background: rgba(12, 14, 20, {{opacityAlpha}}) !important;
}
body[data-agy-theme]:not(.dark)::after {
  background: rgba(248, 250, 252, {{opacityAlpha}}) !important;
}
body:has([data-browser-hole]:not([data-browser-hole="false"]))::before,
body:has([data-browser-hole]:not([data-browser-hole="false"]))::after {
  opacity: 0 !important;
}
""";
    }

    public static string PatchTargetContent(string content, PatchTargetKind targetKind, string css)
    {
        string clean = StripMarkers(content);

        return targetKind switch
        {
            PatchTargetKind.AntigravityHubJs => InjectIntoHubUtilsJs(clean, css),
            PatchTargetKind.StylesheetCss => $"{clean.TrimEnd()}\n\n{CssStartMarker}\n{css.TrimEnd()}\n{CssEndMarker}\n",
            PatchTargetKind.DocumentHtml => InjectIntoHtmlDocument(clean, css),
            _ => throw new NotSupportedException($"Unsupported patch target kind: {targetKind}."),
        };
    }

    public static string StripMarkers(string content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return content;
        }

        string result = StripMarkerPair(content, CssStartMarker, CssEndMarker);
        result = StripMarkerPair(result, HtmlStartMarker, HtmlEndMarker);
        return result;
    }

    public static bool ContainsMarker(string content) =>
        !string.IsNullOrEmpty(content) &&
        (content.Contains(CssStartMarker, StringComparison.Ordinal) ||
         content.Contains(HtmlStartMarker, StringComparison.Ordinal));

    private static string InjectIntoHubUtilsJs(string cleanJs, string css)
    {
        string serializedCss = JsonSerializer.Serialize(css);
        string block =
            "\n    " + CssStartMarker + "\n" +
            "    try {\n" +
            $"        const __agBgCss = {serializedCss};\n" +
            "        const __agHubContents = getHubWebContents(win);\n" +
            "        if (__agHubContents && contents === __agHubContents && !contents.__agBgAttached) {\n" +
            "            contents.__agBgAttached = true;\n" +
            "            let __agBgCssKey;\n" +
            "            const __agApplyBgCss = () => {\n" +
            "                if (contents.isDestroyed?.()) { return; }\n" +
            "                Promise.resolve(contents.insertCSS(__agBgCss, { cssOrigin: 'user' }))\n" +
            "                    .then((key) => {\n" +
            "                        if (__agBgCssKey && __agBgCssKey !== key) {\n" +
            "                            Promise.resolve(contents.removeInsertedCSS?.(__agBgCssKey)).catch(() => {});\n" +
            "                        }\n" +
            "                        __agBgCssKey = key;\n" +
            "                    })\n" +
            "                    .catch(() => {});\n" +
            "            };\n" +
            "            contents.on?.('dom-ready', __agApplyBgCss);\n" +
            "            contents.on?.('did-finish-load', __agApplyBgCss);\n" +
            "            if (contents.getURL?.()) { __agApplyBgCss(); }\n" +
            "        }\n" +
            "    } catch {}\n" +
            "    " + CssEndMarker + "\n";

        int fnIdx = cleanJs.IndexOf("function registerWindowWebContents(", StringComparison.Ordinal);
        if (fnIdx >= 0)
        {
            int bodyEndIdx = FindMatchingFunctionClosingBrace(cleanJs, fnIdx);
            if (bodyEndIdx > fnIdx)
            {
                return cleanJs.Insert(bodyEndIdx, block);
            }
        }

        throw new InvalidOperationException("Could not locate 'function registerWindowWebContents' anchor in dist/utils.js.");
    }

    private static string InjectIntoHtmlDocument(string cleanHtml, string css)
    {
        string styleBlock = $"\n{HtmlStartMarker}\n<style id=\"ag-bg-studio\">\n{css.TrimEnd()}\n</style>\n{HtmlEndMarker}\n";
        int headClose = cleanHtml.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        if (headClose >= 0)
        {
            return cleanHtml.Insert(headClose, styleBlock);
        }

        return cleanHtml.TrimEnd() + styleBlock;
    }

    private static string StripMarkerPair(string input, string startMarker, string endMarker)
    {
        string current = input;
        while (true)
        {
            int startIdx = current.IndexOf(startMarker, StringComparison.Ordinal);
            if (startIdx < 0)
            {
                break;
            }

            int endIdx = current.IndexOf(endMarker, startIdx + startMarker.Length, StringComparison.Ordinal);
            if (endIdx < 0)
            {
                break;
            }

            int removeStart = startIdx;
            while (removeStart > 0 && current[removeStart - 1] is ' ' or '\t')
            {
                removeStart--;
            }

            if (removeStart > 0 && current[removeStart - 1] == '\n')
            {
                removeStart--;
                if (removeStart > 0 && current[removeStart - 1] == '\r')
                {
                    removeStart--;
                }
            }

            int removeEnd = endIdx + endMarker.Length;
            if (removeEnd < current.Length && current[removeEnd] == '\r')
            {
                removeEnd++;
            }

            if (removeEnd < current.Length && current[removeEnd] == '\n')
            {
                removeEnd++;
            }

            current = current.Remove(removeStart, removeEnd - removeStart);
        }

        return current;
    }

    private static int FindMatchingFunctionClosingBrace(string js, int functionStartIndex)
    {
        int openBrace = js.IndexOf('{', functionStartIndex);
        if (openBrace < 0)
        {
            return -1;
        }

        int depth = 0;
        for (int i = openBrace; i < js.Length; i++)
        {
            char c = js[i];
            if (c is '\'' or '"' or '`')
            {
                i = SkipJsString(js, i, c);
                continue;
            }

            if (c == '/' && i + 1 < js.Length)
            {
                if (js[i + 1] == '/')
                {
                    int nl = js.IndexOf('\n', i + 2);
                    i = nl < 0 ? js.Length - 1 : nl;
                    continue;
                }

                if (js[i + 1] == '*')
                {
                    int endComment = js.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    i = endComment < 0 ? js.Length - 1 : endComment + 1;
                    continue;
                }
            }

            if (c == '{')
            {
                depth++;
            }
            else if (c == '}')
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static int SkipJsString(string js, int startQuoteIdx, char quote)
    {
        for (int i = startQuoteIdx + 1; i < js.Length; i++)
        {
            char c = js[i];
            if (c == '\\')
            {
                i++;
                continue;
            }

            if (quote == '`' && c == '$' && i + 1 < js.Length && js[i + 1] == '{')
            {
                // Keep scanning inside template literal safely.
                i++;
                continue;
            }

            if (c == quote)
            {
                return i;
            }
        }

        return js.Length - 1;
    }

    private static string? FindTargetInAsar(AsarArchive archive, out PatchTargetKind kind)
    {
        var entries = archive.ListFiles()
            .Where(e => !e.IsUnpacked && !e.IsSymlink && !e.Path.StartsWith("node_modules/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return SelectBestTarget(
            entries.Select(e => (e.Path, e.Size)),
            path => archive.ReadFileText(path),
            out kind);
    }

    private static string? FindTargetInDirectory(string rootDir, out PatchTargetKind kind)
    {
        var files = Directory.EnumerateFiles(rootDir, "*", SearchOption.AllDirectories)
            .Select(full => (
                Path: AsarArchive.NormalizePath(Path.GetRelativePath(rootDir, full)),
                Size: new FileInfo(full).Length,
                Full: full))
            .Where(f => !f.Path.StartsWith("node_modules/", StringComparison.OrdinalIgnoreCase))
            .ToList();

        return SelectBestTarget(
            files.Select(f => (f.Path, f.Size)),
            rel => File.ReadAllText(Path.Combine(rootDir, rel.Replace('/', Path.DirectorySeparatorChar))),
            out kind);
    }

    private static string? SelectBestTarget(
        IEnumerable<(string Path, long Size)> candidates,
        Func<string, string> readContent,
        out PatchTargetKind kind)
    {
        var list = candidates.ToList();
        var pathSet = new HashSet<string>(list.Select(c => c.Path), StringComparer.OrdinalIgnoreCase);

        if (pathSet.Contains("dist/utils.js"))
        {
            string actual = list.First(c => c.Path.Equals("dist/utils.js", StringComparison.OrdinalIgnoreCase)).Path;
            if (readContent(actual).Contains("function registerWindowWebContents(", StringComparison.Ordinal))
            {
                kind = PatchTargetKind.AntigravityHubJs;
                return actual;
            }
        }

        foreach (string preferredCss in PreferredCssTargets)
        {
            if (pathSet.Contains(preferredCss))
            {
                kind = PatchTargetKind.StylesheetCss;
                return list.First(c => c.Path.Equals(preferredCss, StringComparison.OrdinalIgnoreCase)).Path;
            }
        }

        var largestCss = list
            .Where(c => c.Path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.Size)
            .FirstOrDefault();
        if (!string.IsNullOrEmpty(largestCss.Path))
        {
            kind = PatchTargetKind.StylesheetCss;
            return largestCss.Path;
        }

        foreach (string preferredHtml in PreferredHtmlTargets)
        {
            if (pathSet.Contains(preferredHtml))
            {
                kind = PatchTargetKind.DocumentHtml;
                return list.First(c => c.Path.Equals(preferredHtml, StringComparison.OrdinalIgnoreCase)).Path;
            }
        }

        var firstHtml = list
            .Where(c => c.Path.EndsWith(".html", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(c => c.Size)
            .FirstOrDefault();
        if (!string.IsNullOrEmpty(firstHtml.Path))
        {
            kind = PatchTargetKind.DocumentHtml;
            return firstHtml.Path;
        }

        kind = PatchTargetKind.Unknown;
        return null;
    }

    private static void PatchUnpackedTargetFile(string diskTargetPath, PatchTargetKind kind, string css)
    {
        string current = File.ReadAllText(diskTargetPath, Encoding.UTF8);
        string backupPath = diskTargetPath + UnpackedFileBackupSuffix;
        if (!ContainsMarker(current) && !File.Exists(backupPath))
        {
            AtomicCopyFile(diskTargetPath, backupPath);
        }

        string patched = PatchTargetContent(current, kind, css);
        string tmp = $"{diskTargetPath}.{Guid.NewGuid():N}.tmp";
        File.WriteAllText(tmp, patched, Utf8NoBom);
        File.Move(tmp, diskTargetPath, overwrite: true);
    }

    private static bool DoesAsarContainMarker(string asarPath)
    {
        try
        {
            using var archive = AsarArchive.Open(asarPath);
            var target = FindTargetInAsar(archive, out _);
            if (target is null)
            {
                return false;
            }

            return ContainsMarker(archive.ReadFileText(target));
        }
        catch
        {
            return false;
        }
    }

    private static void CopyDirectoryContents(string sourceDir, string destinationDir)
    {
        if (!Directory.Exists(sourceDir))
        {
            return;
        }

        foreach (string file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            string rel = Path.GetRelativePath(sourceDir, file);
            string target = Path.Combine(destinationDir, rel);
            string? parent = Path.GetDirectoryName(target);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            File.Copy(file, target, overwrite: true);
        }
    }

    private static void AtomicCopyFile(string sourcePath, string destinationPath)
    {
        string? destDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrEmpty(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        string tempPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
        File.Copy(sourcePath, tempPath, overwrite: true);
        File.Move(tempPath, destinationPath, overwrite: true);
    }

    private static string ComputeFileSha256(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }
}
