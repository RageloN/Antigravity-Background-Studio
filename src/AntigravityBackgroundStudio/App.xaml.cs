using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using AntigravityBackgroundStudio.Controls;
using AntigravityBackgroundStudio.Core.Models;
using AntigravityBackgroundStudio.Core.Services;
using AntigravityBackgroundStudio.Localization;

namespace AntigravityBackgroundStudio;

public partial class App : Application
{
    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    private const int AttachParentProcess = -1;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Any(a => string.Equals(a, "--reapply-silent", StringComparison.OrdinalIgnoreCase)))
        {
            int code = RunSilentReapply();
            Shutdown(code);
            return;
        }

        if (e.Args.Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase)))
        {
            AttachConsole(AttachParentProcess);
            int code = RunDryRunCli(e.Args);
            Shutdown(code);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            var strings = UiStrings.ForLanguage(new WallpaperLibraryService().LoadConfig().Language);
            var dialog = new ModernCrashDialog(
                $"{strings.AppTitle} - {strings.ErrorTitle}",
                args.Exception.ToString(),
                strings.OkButton);
            dialog.ShowDialog();
            Shutdown(1);
        };

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    private static int RunSilentReapply()
    {
        try
        {
            var library = new WallpaperLibraryService();
            var config = library.LoadConfig();
            if (!config.WasPatchEnabled)
            {
                return 0;
            }

            string? installDir = !string.IsNullOrWhiteSpace(config.AntigravityInstallPath) &&
                                 AntigravityLocator.IsValidInstallDirectory(config.AntigravityInstallPath)
                ? config.AntigravityInstallPath
                : AntigravityLocator.FindInstallDirectory();

            if (installDir is null)
            {
                return 0;
            }

            var patcher = new AntigravityPatcher();
            var report = patcher.Inspect(installDir, config);
            if (report.Status != PatchStatus.ResetAfterUpdate || !report.CanPatchSafely)
            {
                return 0;
            }

            // Do not fight file locks if Antigravity is already running during startup race.
            if (AntigravityLocator.IsAntigravityRunning(installDir))
            {
                return 0;
            }

            var active = library.ResolveActiveWallpaperBytes(config, typeof(App).Assembly);
            if (active is null)
            {
                return 0;
            }

            var result = patcher.ApplyPatch(installDir, active.Value.Bytes, active.Value.Extension, config.CurrentSettings);
            if (result.Success)
            {
                config.AntigravityInstallPath = installDir;
                config.LastPatchedAppVersion = report.AppVersion;
                config.LastPatchedAsarSha256 = result.AppAsarSha256;
                library.SaveConfig(config);
            }

            return result.Success ? 0 : 1;
        }
        catch
        {
            return 1;
        }
    }

    private static int RunDryRunCli(string[] args)
    {
        try
        {
            string? explicitPath = null;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--path", StringComparison.OrdinalIgnoreCase))
                {
                    explicitPath = args[i + 1];
                    break;
                }
            }

            string? installDir = explicitPath ?? AntigravityLocator.FindInstallDirectory();
            var library = new WallpaperLibraryService();
            var config = library.LoadConfig();
            var patcher = new AntigravityPatcher();
            var inspection = patcher.Inspect(installDir, config);

            PatchOperationResult? dryRunResult = null;
            if (inspection.IsValidInstall && inspection.CanPatchSafely)
            {
                var presets = WallpaperLibraryService.LoadEmbeddedPresets(typeof(App).Assembly);
                byte[] sampleBytes = presets.Count > 0 ? presets[0].ImageBytes : [137, 80, 78, 71];
                string sampleExt = presets.Count > 0 ? Path.GetExtension(presets[0].FileName) : ".png";
                dryRunResult = patcher.DryRunPatch(inspection.InstallDirectory, sampleBytes, sampleExt, config.CurrentSettings);
            }

            var summary = new
            {
                inspection.IsValidInstall,
                inspection.InstallDirectory,
                inspection.AppVersion,
                Status = inspection.Status.ToString(),
                inspection.UsesUnpackedAppDirectory,
                inspection.BackupExists,
                inspection.BackupIsClean,
                inspection.TargetEntryPath,
                TargetKind = inspection.TargetKind.ToString(),
                inspection.CanPatchSafely,
                inspection.DiagnosticError,
                Fuses = new
                {
                    inspection.FuseReport.SentinelFound,
                    inspection.FuseReport.SentinelText,
                    EnableEmbeddedAsarIntegrityValidation = inspection.FuseReport.EnableEmbeddedAsarIntegrityValidation.ToString(),
                    OnlyLoadAppFromAsar = inspection.FuseReport.OnlyLoadAppFromAsar.ToString(),
                    inspection.FuseReport.BlocksAsarModification,
                    inspection.FuseReport.AllowsUnpackedAppFallback,
                },
                DryRun = dryRunResult is null ? null : new
                {
                    dryRunResult.Success,
                    dryRunResult.Message,
                    dryRunResult.ErrorCode,
                },
            };

            Console.WriteLine(JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
            return dryRunResult?.Success == true ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Dry-run failed: {ex.Message}");
            return 1;
        }
    }
}
