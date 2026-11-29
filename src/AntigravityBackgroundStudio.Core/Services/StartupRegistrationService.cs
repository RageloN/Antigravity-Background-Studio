using Microsoft.Win32;

namespace AntigravityBackgroundStudio.Core.Services;

/// <summary>
/// Manages optional Windows startup registration for silent background re-application
/// after Antigravity auto-updates (--reapply-silent).
/// </summary>
public static class StartupRegistrationService
{
    private const string RunSubKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RegistryValueName = "AntigravityBackgroundStudio";

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunSubKeyPath, writable: false);
            return key?.GetValue(RegistryValueName) is string value && !string.IsNullOrWhiteSpace(value);
        }
        catch
        {
            return false;
        }
    }

    public static void SetEnabled(bool enabled, string? executablePath = null)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunSubKeyPath, writable: true)
            ?? Registry.CurrentUser.CreateSubKey(RunSubKeyPath, writable: true);

        if (key is null)
        {
            return;
        }

        if (!enabled)
        {
            key.DeleteValue(RegistryValueName, throwOnMissingValue: false);
            return;
        }

        string exe = executablePath ?? Environment.ProcessPath ?? string.Empty;
        if (string.IsNullOrWhiteSpace(exe))
        {
            return;
        }

        key.SetValue(RegistryValueName, $"\"{exe}\" --reapply-silent", RegistryValueKind.String);
    }
}
