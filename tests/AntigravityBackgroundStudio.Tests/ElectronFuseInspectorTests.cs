using System.IO;
using System.Text;
using AntigravityBackgroundStudio.Core.Models;
using AntigravityBackgroundStudio.Core.Services;
using Xunit;

namespace AntigravityBackgroundStudio.Tests;

public sealed class ElectronFuseInspectorTests
{
    [Fact]
    public void InspectStream_DecodesStandardSentinelWithIntegrityEnabled()
    {
        byte[] wire = Encoding.ASCII.GetBytes("dL7pKGdnNz796PjyvQQOPRgVSJ3zW0Pf\x01\x08" + "10111101");
        using var ms = new MemoryStream(wire);

        var report = ElectronFuseInspector.InspectStream(ms);

        Assert.True(report.ExecutableExists);
        Assert.True(report.SentinelFound);
        Assert.Equal(ElectronFuseState.Enabled, report.EnableEmbeddedAsarIntegrityValidation);
        Assert.Equal(ElectronFuseState.Enabled, report.OnlyLoadAppFromAsar);
        Assert.True(report.BlocksAsarModification);
        Assert.False(report.AllowsUnpackedAppFallback);
    }

    [Fact]
    public void InspectStream_HandlesSentinelAcross4MiBChunkBoundary()
    {
        const int boundary = 4 * 1024 * 1024;
        byte[] payload = new byte[boundary + 256];
        byte[] fuseBlock = Encoding.ASCII.GetBytes("dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX\x01\x09" + "101100011");
        Buffer.BlockCopy(fuseBlock, 0, payload, boundary - 18, fuseBlock.Length);

        using var ms = new MemoryStream(payload);
        var report = ElectronFuseInspector.InspectStream(ms);

        Assert.True(report.SentinelFound);
        Assert.Equal("dL7pKGdnNz796PbbjQWNKmHXBZaB9tsX", report.SentinelText);
        Assert.Equal(ElectronFuseState.Disabled, report.EnableEmbeddedAsarIntegrityValidation);
        Assert.Equal(ElectronFuseState.Disabled, report.OnlyLoadAppFromAsar);
        Assert.False(report.BlocksAsarModification);
        Assert.True(report.AllowsUnpackedAppFallback);
    }
}
