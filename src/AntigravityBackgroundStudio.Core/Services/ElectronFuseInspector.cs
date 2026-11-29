using System.IO;
using System.Text;
using AntigravityBackgroundStudio.Core.Models;

namespace AntigravityBackgroundStudio.Core.Services;

/// <summary>
/// Inspects Electron Fuses embedded inside an Electron host executable (e.g. Antigravity.exe)
/// without loading or executing the binary.
/// </summary>
public static class ElectronFuseInspector
{
    // Both standard Electron sentinel ("dL7pKGdnNz796PjyvQQOPRgVSJ3zW0Pf") and newer
    // Antigravity/Electron builds ("dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX") share this 14-byte prefix
    // followed by 18 printable ASCII characters, version byte (0x01), fuse count, and wire bytes.
    private static readonly byte[] SentinelPrefix = "dL7pKGdnNz796P"u8.ToArray();
    private const int SentinelTotalLength = 32;
    private const int MaxWirePayloadLength = 64;

    public static ElectronFuseReport Inspect(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            return new ElectronFuseReport { ExecutableExists = false };
        }

        using var fs = new FileStream(executablePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return InspectStream(fs);
    }

    public static ElectronFuseReport InspectStream(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        const int chunkSize = 4 * 1024 * 1024;
        const int overlap = SentinelTotalLength + 2 + MaxWirePayloadLength;
        byte[] buffer = new byte[chunkSize + overlap];
        int carry = 0;

        while (true)
        {
            int read = stream.Read(buffer, carry, chunkSize);
            if (read <= 0)
            {
                break;
            }

            int total = carry + read;
            if (TryFindFuseWire(buffer.AsSpan(0, total), out var report))
            {
                return report;
            }

            if (total >= overlap)
            {
                Buffer.BlockCopy(buffer, total - overlap, buffer, 0, overlap);
                carry = overlap;
            }
            else
            {
                carry = total;
            }
        }

        return new ElectronFuseReport
        {
            ExecutableExists = true,
            SentinelFound = false,
        };
    }

    private static bool TryFindFuseWire(ReadOnlySpan<byte> span, out ElectronFuseReport report)
    {
        int searchStart = 0;
        while (searchStart <= span.Length - (SentinelTotalLength + 3))
        {
            int idx = span[searchStart..].IndexOf(SentinelPrefix);
            if (idx < 0)
            {
                break;
            }

            int pos = searchStart + idx;
            if (pos + SentinelTotalLength + 3 > span.Length)
            {
                break;
            }

            ReadOnlySpan<byte> sentinel = span.Slice(pos, SentinelTotalLength);
            byte version = span[pos + SentinelTotalLength];
            byte count = span[pos + SentinelTotalLength + 1];

            if (IsPrintableAscii(sentinel) &&
                version == 1 &&
                count is >= 1 and <= MaxWirePayloadLength &&
                pos + SentinelTotalLength + 2 + count <= span.Length)
            {
                ReadOnlySpan<byte> wire = span.Slice(pos + SentinelTotalLength + 2, count);
                if (AreValidFuseWireBytes(wire))
                {
                    report = new ElectronFuseReport
                    {
                        ExecutableExists = true,
                        SentinelFound = true,
                        SentinelText = Encoding.ASCII.GetString(sentinel),
                        FuseVersion = version,
                        FuseCount = count,
                        RunAsNode = DecodeState(wire, 0),
                        EnableCookieEncryption = DecodeState(wire, 1),
                        EnableNodeOptionsEnvironmentVariable = DecodeState(wire, 2),
                        EnableNodeCliInspectArguments = DecodeState(wire, 3),
                        EnableEmbeddedAsarIntegrityValidation = DecodeState(wire, 4),
                        OnlyLoadAppFromAsar = DecodeState(wire, 5),
                        LoadBrowserProcessSpecificV8Snapshot = DecodeState(wire, 6),
                        GrantFileProtocolExtraPrivileges = DecodeState(wire, 7),
                    };
                    return true;
                }
            }

            searchStart = pos + 1;
        }

        report = default!;
        return false;
    }

    private static bool IsPrintableAscii(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is < 0x21 or > 0x7E)
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreValidFuseWireBytes(ReadOnlySpan<byte> wire)
    {
        foreach (byte b in wire)
        {
            if (b is not ((byte)'0' or (byte)'1' or (byte)'r'))
            {
                return false;
            }
        }

        return true;
    }

    private static ElectronFuseState DecodeState(ReadOnlySpan<byte> wire, int index)
    {
        if (index >= wire.Length)
        {
            return ElectronFuseState.Unknown;
        }

        return wire[index] switch
        {
            (byte)'0' => ElectronFuseState.Disabled,
            (byte)'1' => ElectronFuseState.Enabled,
            (byte)'r' => ElectronFuseState.Removed,
            _ => ElectronFuseState.Unknown,
        };
    }
}
