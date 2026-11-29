namespace AntigravityBackgroundStudio.Core.Models;

/// <summary>
/// Decoded Electron fuse wire state.
/// </summary>
public enum ElectronFuseState
{
    Unknown = 0,
    Disabled = 1,
    Enabled = 2,
    Removed = 3,
}

/// <summary>
/// Result of inspecting Electron Fuses inside an Antigravity executable.
/// </summary>
public sealed class ElectronFuseReport
{
    public bool ExecutableExists { get; init; }
    public bool SentinelFound { get; init; }
    public string? SentinelText { get; init; }
    public byte FuseVersion { get; init; }
    public byte FuseCount { get; init; }

    public ElectronFuseState RunAsNode { get; init; }
    public ElectronFuseState EnableCookieEncryption { get; init; }
    public ElectronFuseState EnableNodeOptionsEnvironmentVariable { get; init; }
    public ElectronFuseState EnableNodeCliInspectArguments { get; init; }
    public ElectronFuseState EnableEmbeddedAsarIntegrityValidation { get; init; }
    public ElectronFuseState OnlyLoadAppFromAsar { get; init; }
    public ElectronFuseState LoadBrowserProcessSpecificV8Snapshot { get; init; }
    public ElectronFuseState GrantFileProtocolExtraPrivileges { get; init; }

    public bool BlocksAsarModification =>
        EnableEmbeddedAsarIntegrityValidation == ElectronFuseState.Enabled;

    public bool AllowsUnpackedAppFallback =>
        OnlyLoadAppFromAsar != ElectronFuseState.Enabled;
}
