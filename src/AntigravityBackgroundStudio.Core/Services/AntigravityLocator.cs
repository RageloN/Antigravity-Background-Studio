using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AntigravityBackgroundStudio.Core.Services;

/// <summary>
/// Locates the local Antigravity desktop installation and manages process lifecycle checks.
/// </summary>
public static class AntigravityLocator
{
    public const string ExecutableFileName = "Antigravity.exe";

    /// <summary>
    /// Attempts to auto-detect the installed Antigravity root directory.
    /// </summary>
    public static string? FindInstallDirectory()
    {
        foreach (var candidate in EnumerateCandidateDirectories())
        {
            if (IsValidInstallDirectory(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    /// <summary>
    /// Checks whether a directory looks like a valid Antigravity desktop installation.
    /// </summary>
    public static bool IsValidInstallDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return false;
        }

        string resourcesDir = Path.Combine(directory, "resources");
        if (!Directory.Exists(resourcesDir))
        {
            return false;
        }

        return File.Exists(Path.Combine(resourcesDir, "app.asar")) ||
               Directory.Exists(Path.Combine(resourcesDir, "app"));
    }

    /// <summary>
    /// Reads the Antigravity version string from package.json or the root version file if present.
    /// </summary>
    public static string? TryReadAppVersion(string installDirectory)
    {
        if (string.IsNullOrWhiteSpace(installDirectory))
        {
            return null;
        }

        string versionFile = Path.Combine(installDirectory, "version");
        if (File.Exists(versionFile))
        {
            try
            {
                string raw = File.ReadAllText(versionFile).Trim();
                if (!string.IsNullOrWhiteSpace(raw))
                {
                    return raw;
                }
            }
            catch
            {
                // Best-effort read.
            }
        }

        return null;
    }

    /// <summary>
    /// Returns all currently running Antigravity desktop processes matching the installation path (if provided).
    /// </summary>
    public static IReadOnlyList<Process> GetRunningAntigravityProcesses(string? installDirectory = null)
    {
        string? normalizedInstallDir = string.IsNullOrWhiteSpace(installDirectory)
            ? null
            : Path.GetFullPath(installDirectory).TrimEnd(Path.DirectorySeparatorChar);

        var matches = new List<Process>();
        foreach (var proc in Process.GetProcessesByName("Antigravity"))
        {
            try
            {
                if (normalizedInstallDir is not null)
                {
                    string? procPath = proc.MainModule?.FileName;
                    if (string.IsNullOrEmpty(procPath) ||
                        !Path.GetFullPath(procPath).StartsWith(normalizedInstallDir, StringComparison.OrdinalIgnoreCase))
                    {
                        proc.Dispose();
                        continue;
                    }
                }

                matches.Add(proc);
            }
            catch
            {
                // Access denied or exited mid-enumeration; include if no install filter, else ignore safely.
                if (normalizedInstallDir is null)
                {
                    matches.Add(proc);
                }
                else
                {
                    proc.Dispose();
                }
            }
        }

        return matches;
    }

    public static bool IsAntigravityRunning(string? installDirectory = null)
    {
        var procs = GetRunningAntigravityProcesses(installDirectory);
        bool running = procs.Count > 0;
        foreach (var proc in procs)
        {
            proc.Dispose();
        }

        return running;
    }

    /// <summary>
    /// Gracefully asks Antigravity windows to close first, then terminates remaining child processes cleanly.
    /// </summary>
    public static async Task<bool> CloseAntigravityAsync(string? installDirectory, TimeSpan gracefulWait)
    {
        var processes = GetRunningAntigravityProcesses(installDirectory);
        if (processes.Count == 0)
        {
            return true;
        }

        try
        {
            foreach (var proc in processes)
            {
                try
                {
                    if (!proc.HasExited && proc.MainWindowHandle != IntPtr.Zero)
                    {
                        proc.CloseMainWindow();
                    }
                }
                catch
                {
                    // Ignore already exiting processes.
                }
            }

            var deadline = DateTime.UtcNow + gracefulWait;
            while (DateTime.UtcNow < deadline)
            {
                if (processes.All(IsExitedSafe))
                {
                    return true;
                }

                await Task.Delay(150).ConfigureAwait(false);
            }

            foreach (var proc in processes)
            {
                try
                {
                    if (!proc.HasExited)
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
                catch
                {
                    // Process may have closed concurrently.
                }
            }

            await Task.Delay(350).ConfigureAwait(false);
            return !IsAntigravityRunning(installDirectory);
        }
        finally
        {
            foreach (var proc in processes)
            {
                proc.Dispose();
            }
        }
    }

    /// <summary>
    /// Launches Antigravity.exe from the given installation directory.
    /// </summary>
    public static bool LaunchAntigravity(string installDirectory)
    {
        string exePath = Path.Combine(installDirectory, ExecutableFileName);
        if (!File.Exists(exePath))
        {
            return false;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = exePath,
            WorkingDirectory = installDirectory,
            UseShellExecute = true,
        });
        return true;
    }

    private static bool IsExitedSafe(Process proc)
    {
        try
        {
            return proc.HasExited;
        }
        catch
        {
            return true;
        }
    }

    private static IEnumerable<string> EnumerateCandidateDirectories()
    {
        // 1. Running process executable path (highest signal if running)
        foreach (var proc in Process.GetProcessesByName("Antigravity"))
        {
            string? dir = null;
            try
            {
                dir = Path.GetDirectoryName(proc.MainModule?.FileName);
            }
            catch
            {
                // Ignore restricted process modules.
            }
            finally
            {
                proc.Dispose();
            }

            if (!string.IsNullOrWhiteSpace(dir))
            {
                yield return dir;
            }
        }

        // 2. Standard per-user and machine-wide Windows install locations
        string localPrograms = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localPrograms))
        {
            yield return Path.Combine(localPrograms, "Programs", "antigravity");
            yield return Path.Combine(localPrograms, "Programs", "Antigravity");
            yield return Path.Combine(localPrograms, "Antigravity");
        }

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            yield return Path.Combine(programFiles, "Antigravity");
        }

        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFilesX86))
        {
            yield return Path.Combine(programFilesX86, "Antigravity");
        }

        // 3. Windows Uninstall registry keys (covers custom install directories)
        foreach (var regDir in ReadUninstallInstallLocations())
        {
            yield return regDir;
        }
    }

    private static IEnumerable<string> ReadUninstallInstallLocations()
    {
        var results = new List<string>();
        ReadUninstallHive(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Uninstall", results);
        ReadUninstallHive(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Uninstall", results);
        ReadUninstallHive(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall", results);
        return results;
    }

    private static void ReadUninstallHive(RegistryKey root, string subKeyPath, List<string> results)
    {
        try
        {
            using var uninstall = root.OpenSubKey(subKeyPath);
            if (uninstall is null)
            {
                return;
            }

            foreach (var name in uninstall.GetSubKeyNames())
            {
                using var appKey = uninstall.OpenSubKey(name);
                if (appKey is null)
                {
                    continue;
                }

                string? displayName = appKey.GetValue("DisplayName") as string;
                if (string.IsNullOrWhiteSpace(displayName) ||
                    !displayName.Contains("Antigravity", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (appKey.GetValue("InstallLocation") is string installLoc && !string.IsNullOrWhiteSpace(installLoc))
                {
                    results.Add(installLoc.Trim('"'));
                }

                if (appKey.GetValue("DisplayIcon") is string iconPath && !string.IsNullOrWhiteSpace(iconPath))
                {
                    string cleaned = iconPath.Split(',')[0].Trim().Trim('"');
                    string? dir = Path.GetDirectoryName(cleaned);
                    if (!string.IsNullOrWhiteSpace(dir))
                    {
                        results.Add(dir);
                    }
                }
            }
        }
        catch
        {
            // Registry access can be restricted in sandboxed environments.
        }
    }
}
