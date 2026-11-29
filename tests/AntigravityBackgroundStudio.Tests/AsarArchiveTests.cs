using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using AntigravityBackgroundStudio.Core.Asar;
using Xunit;

namespace AntigravityBackgroundStudio.Tests;

public sealed class AsarArchiveTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(
        Path.GetTempPath(),
        "ag_bg_asar_tests_" + Guid.NewGuid().ToString("N"));

    public AsarArchiveTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void CreateSaveAndUnpack_RoundTripsUtf8BinaryAndEmptyFiles()
    {
        string sourceDir = Path.Combine(_tempRoot, "src");
        Directory.CreateDirectory(Path.Combine(sourceDir, "nested", "dir"));
        File.WriteAllText(Path.Combine(sourceDir, "package.json"), "{\"name\":\"antigravity\",\"tr\":\"ŞĞÜİÖÇ\"}", new UTF8Encoding(false));
        byte[] binaryPayload = new byte[4096];
        Random.Shared.NextBytes(binaryPayload);
        File.WriteAllBytes(Path.Combine(sourceDir, "nested", "dir", "blob.bin"), binaryPayload);
        File.WriteAllBytes(Path.Combine(sourceDir, "empty.txt"), Array.Empty<byte>());

        string asarPath = Path.Combine(_tempRoot, "app.asar");
        using (var created = AsarArchive.CreateFromDirectory(sourceDir))
        {
            created.Save(asarPath);
        }

        using (var opened = AsarArchive.Open(asarPath))
        {
            var files = opened.ListFiles();
            Assert.Equal(3, files.Count);
            Assert.Equal("{\"name\":\"antigravity\",\"tr\":\"ŞĞÜİÖÇ\"}", opened.ReadFileText("package.json"));
            Assert.Equal(binaryPayload, opened.ReadFileBytes("nested/dir/blob.bin"));
            Assert.Empty(opened.ReadFileBytes("empty.txt"));

            string unpackDir = Path.Combine(_tempRoot, "unpacked");
            opened.UnpackAll(unpackDir);
            Assert.Equal(binaryPayload, File.ReadAllBytes(Path.Combine(unpackDir, "nested", "dir", "blob.bin")));
        }
    }

    [Fact]
    public void WriteFileAndSaveInPlace_RecomputesOffsetsAndIntegrityHashes()
    {
        string sourceDir = Path.Combine(_tempRoot, "src2");
        Directory.CreateDirectory(Path.Combine(sourceDir, "dist"));
        File.WriteAllText(Path.Combine(sourceDir, "dist", "a.js"), "console.log('a');");
        File.WriteAllText(Path.Combine(sourceDir, "dist", "b.js"), "console.log('b');");
        File.WriteAllText(Path.Combine(sourceDir, "dist", "c.js"), "console.log('c');");

        string asarPath = Path.Combine(_tempRoot, "inplace.asar");
        using (var created = AsarArchive.CreateFromDirectory(sourceDir))
        {
            created.Save(asarPath);
        }

        string updatedContent = "console.log('updated-longer-payload-with-utf8-ğüşiöç');";
        using (var opened = AsarArchive.Open(asarPath))
        {
            opened.WriteFileText("dist/b.js", updatedContent);
            opened.Save(asarPath);
        }

        using var verified = AsarArchive.Open(asarPath);
        Assert.Equal("console.log('a');", verified.ReadFileText("dist/a.js"));
        Assert.Equal(updatedContent, verified.ReadFileText("dist/b.js"));
        Assert.Equal("console.log('c');", verified.ReadFileText("dist/c.js"));

        // Verify raw Chromium pickle header alignment and JSON integrity block hash
        using var rawFs = File.OpenRead(asarPath);
        Span<byte> hdr = stackalloc byte[16];
        rawFs.ReadExactly(hdr);
        uint u0 = BinaryPrimitives.ReadUInt32LittleEndian(hdr[0..4]);
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(hdr[4..8]);
        uint u1 = BinaryPrimitives.ReadUInt32LittleEndian(hdr[8..12]);
        uint jsonLen = BinaryPrimitives.ReadUInt32LittleEndian(hdr[12..16]);

        Assert.Equal(4u, u0);
        Assert.Equal(u1 + 4u, headerSize);
        Assert.Equal(0u, (headerSize - 8u) % 4u);

        byte[] jsonBytes = new byte[jsonLen];
        rawFs.ReadExactly(jsonBytes);
        var root = JsonNode.Parse(jsonBytes)!.AsObject();
        var bNode = root["files"]!["dist"]!["files"]!["b.js"]!.AsObject();
        string expectedHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(updatedContent))).ToLowerInvariant();
        Assert.Equal(expectedHash, bNode["integrity"]!["hash"]!.GetValue<string>());
        Assert.Equal(expectedHash, bNode["integrity"]!["blocks"]![0]!.GetValue<string>());
    }

    [Fact]
    public void LargeFileGreaterThan4MiB_ProducesMultipleIntegrityBlocks()
    {
        byte[] large = new byte[(4 * 1024 * 1024) + 512];
        Random.Shared.NextBytes(large);

        string sourceDir = Path.Combine(_tempRoot, "large_src");
        Directory.CreateDirectory(sourceDir);
        File.WriteAllBytes(Path.Combine(sourceDir, "big.bin"), large);

        string asarPath = Path.Combine(_tempRoot, "large.asar");
        using (var created = AsarArchive.CreateFromDirectory(sourceDir))
        {
            created.Save(asarPath);
        }

        using var rawFs = File.OpenRead(asarPath);
        Span<byte> hdr = stackalloc byte[16];
        rawFs.ReadExactly(hdr);
        uint jsonLen = BinaryPrimitives.ReadUInt32LittleEndian(hdr[12..16]);
        byte[] jsonBytes = new byte[jsonLen];
        rawFs.ReadExactly(jsonBytes);
        var root = JsonNode.Parse(jsonBytes)!.AsObject();
        var blocks = root["files"]!["big.bin"]!["integrity"]!["blocks"]!.AsArray();
        Assert.Equal(2, blocks.Count);
    }

    [Fact]
    public void UnpackAll_RejectsPathTraversalEntries()
    {
        var json = """
            {"files":{"..":{"files":{"escape.txt":{"size":4,"offset":"0"}}}}}
            """;
        byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
        int pad = (4 - (jsonBytes.Length % 4)) % 4;
        uint pickle2 = (uint)(4 + jsonBytes.Length + pad);
        uint hdrSize = 4 + pickle2;

        using var ms = new MemoryStream();
        Span<byte> hdr = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[0..4], 4);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[4..8], hdrSize);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[8..12], pickle2);
        BinaryPrimitives.WriteUInt32LittleEndian(hdr[12..16], (uint)jsonBytes.Length);
        ms.Write(hdr);
        ms.Write(jsonBytes);
        ms.Write(new byte[pad]);
        ms.Write("evil"u8);
        ms.Position = 0;

        using var archive = AsarArchive.Open(ms);
        Assert.Throws<InvalidDataException>(() => archive.UnpackAll(Path.Combine(_tempRoot, "safe_out")));
    }

    [Fact]
    public void PreservesUnpackedAndExecutableMetadataAcrossSave()
    {
        var json = """
            {"files":{"native.node":{"size":12,"unpacked":true},"run.sh":{"size":5,"offset":"0","executable":true}}}
            """;
        byte[] jsonBytes = Encoding.UTF8.GetBytes(json);
        int pad = (4 - (jsonBytes.Length % 4)) % 4;
        uint pickle2 = (uint)(4 + jsonBytes.Length + pad);
        uint hdrSize = 4 + pickle2;

        string asarPath = Path.Combine(_tempRoot, "meta.asar");
        using (var fs = File.Create(asarPath))
        {
            Span<byte> hdr = stackalloc byte[16];
            BinaryPrimitives.WriteUInt32LittleEndian(hdr[0..4], 4);
            BinaryPrimitives.WriteUInt32LittleEndian(hdr[4..8], hdrSize);
            BinaryPrimitives.WriteUInt32LittleEndian(hdr[8..12], pickle2);
            BinaryPrimitives.WriteUInt32LittleEndian(hdr[12..16], (uint)jsonBytes.Length);
            fs.Write(hdr);
            fs.Write(jsonBytes);
            fs.Write(new byte[pad]);
            fs.Write("echo!"u8);
        }

        using (var archive = AsarArchive.Open(asarPath))
        {
            archive.WriteFileText("added.txt", "hello");
            archive.Save(asarPath);
        }

        using var verified = AsarArchive.Open(asarPath);
        Assert.True(verified.TryGetEntry("native.node", out var unpackedEntry));
        Assert.True(unpackedEntry.IsUnpacked);
        Assert.True(verified.TryGetEntry("run.sh", out var execEntry));
        Assert.True(execEntry.IsExecutable);
        Assert.Equal("hello", verified.ReadFileText("added.txt"));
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
