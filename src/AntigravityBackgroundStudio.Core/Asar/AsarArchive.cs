using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AntigravityBackgroundStudio.Core.Asar;

/// <summary>
/// Metadata describing an entry inside an Electron ASAR archive.
/// </summary>
public sealed record AsarFileEntry(
    string Path,
    long Size,
    long Offset,
    bool IsUnpacked,
    bool IsSymlink,
    bool IsExecutable);

/// <summary>
/// Pure managed .NET reader, modifier, unpacker, and repacker for Electron ASAR archives
/// (Chromium Pickle header + JSON file table + contiguous payload stream).
/// </summary>
public sealed class AsarArchive : IDisposable
{
    private const int IntegrityBlockSize = 4 * 1024 * 1024; // 4 MiB standard Electron ASAR block size
    private const int MaxHeaderSize = 64 * 1024 * 1024;

    private readonly Stream _sourceStream;
    private readonly bool _ownsStream;
    private readonly string? _sourcePath;
    private readonly long _payloadStart;
    private readonly JsonObject _root;
    private readonly Dictionary<string, byte[]> _modifiedFiles = new(StringComparer.Ordinal);
    private bool _disposed;

    private AsarArchive(
        Stream sourceStream,
        bool ownsStream,
        string? sourcePath,
        long payloadStart,
        JsonObject root)
    {
        _sourceStream = sourceStream;
        _ownsStream = ownsStream;
        _sourcePath = sourcePath;
        _payloadStart = payloadStart;
        _root = root;
    }

    /// <summary>
    /// Opens an existing ASAR archive from disk for reading and modification.
    /// </summary>
    public static AsarArchive Open(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        try
        {
            return ReadCore(stream, ownsStream: true, sourcePath: fullPath);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Opens an ASAR archive from an arbitrary readable seekable stream.
    /// </summary>
    public static AsarArchive Open(Stream stream, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead || !stream.CanSeek)
        {
            throw new ArgumentException("ASAR stream must be readable and seekable.", nameof(stream));
        }

        return ReadCore(stream, ownsStream: !leaveOpen, sourcePath: null);
    }

    /// <summary>
    /// Creates an ASAR archive in memory from a directory on disk.
    /// </summary>
    public static AsarArchive CreateFromDirectory(string sourceDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        var baseDir = Path.GetFullPath(sourceDirectory);
        if (!Directory.Exists(baseDir))
        {
            throw new DirectoryNotFoundException($"Directory not found: {baseDir}");
        }

        var root = new JsonObject { ["files"] = new JsonObject() };
        var overrides = new Dictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var file in Directory.EnumerateFiles(baseDir, "*", SearchOption.AllDirectories)
                     .OrderBy(p => p, StringComparer.Ordinal))
        {
            var rel = NormalizePath(Path.GetRelativePath(baseDir, file));
            var bytes = File.ReadAllBytes(file);
            AddNodeForPath(root, rel, bytes.Length);
            overrides[rel] = bytes;
        }

        var archive = new AsarArchive(new MemoryStream(), ownsStream: true, sourcePath: null, payloadStart: 0, root);
        foreach (var kvp in overrides)
        {
            archive._modifiedFiles[kvp.Key] = kvp.Value;
        }

        return archive;
    }

    private static AsarArchive ReadCore(Stream stream, bool ownsStream, string? sourcePath)
    {
        stream.Position = 0;
        Span<byte> headerPrefix = stackalloc byte[16];
        ReadExactly(stream, headerPrefix);

        uint pickle1PayloadSize = BinaryPrimitives.ReadUInt32LittleEndian(headerPrefix[0..4]);
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(headerPrefix[4..8]);
        uint pickle2PayloadSize = BinaryPrimitives.ReadUInt32LittleEndian(headerPrefix[8..12]);
        uint jsonLength = BinaryPrimitives.ReadUInt32LittleEndian(headerPrefix[12..16]);

        if (pickle1PayloadSize != 4)
        {
            throw new InvalidDataException($"Invalid ASAR pickle1 header size: {pickle1PayloadSize}.");
        }

        if (headerSize < 8 || headerSize > MaxHeaderSize)
        {
            throw new InvalidDataException($"Invalid ASAR header size: {headerSize}.");
        }

        if (pickle2PayloadSize < 4 || jsonLength > pickle2PayloadSize - 4)
        {
            throw new InvalidDataException("Invalid ASAR JSON payload length.");
        }

        long payloadStart = 8L + headerSize;
        if (payloadStart > stream.Length || 16L + jsonLength > payloadStart)
        {
            throw new InvalidDataException("ASAR header exceeds stream bounds.");
        }

        byte[] jsonBytes = new byte[jsonLength];
        ReadExactly(stream, jsonBytes);

        var parsed = JsonNode.Parse(jsonBytes) as JsonObject
            ?? throw new InvalidDataException("ASAR header JSON root must be an object.");

        if (!parsed.ContainsKey("files"))
        {
            throw new InvalidDataException("ASAR header JSON is missing 'files' root table.");
        }

        return new AsarArchive(stream, ownsStream, sourcePath, payloadStart, parsed);
    }

    /// <summary>
    /// Lists all file entries in the archive in deterministic sorted path order.
    /// </summary>
    public IReadOnlyList<AsarFileEntry> ListFiles()
    {
        ThrowIfDisposed();
        var results = new List<AsarFileEntry>();
        WalkEntries(_root, string.Empty, results);
        return results;
    }

    /// <summary>
    /// Attempts to look up metadata for a normalized relative archive path.
    /// </summary>
    public bool TryGetEntry(string relativePath, out AsarFileEntry entry)
    {
        ThrowIfDisposed();
        var normalized = NormalizePath(relativePath);
        if (TryFindNode(_root, normalized, out var node) && !IsDirectoryNode(node))
        {
            entry = BuildEntry(normalized, node);
            return true;
        }

        entry = default!;
        return false;
    }

    /// <summary>
    /// Reads the raw bytes of a packed file inside the ASAR archive (including pending updates).
    /// </summary>
    public byte[] ReadFileBytes(string relativePath)
    {
        ThrowIfDisposed();
        var normalized = NormalizePath(relativePath);

        if (_modifiedFiles.TryGetValue(normalized, out var updatedBytes))
        {
            return updatedBytes.ToArray();
        }

        if (!TryFindNode(_root, normalized, out var node) || IsDirectoryNode(node))
        {
            throw new FileNotFoundException($"Entry not found in ASAR archive: {normalized}", normalized);
        }

        var entry = BuildEntry(normalized, node);
        if (entry.IsSymlink)
        {
            throw new NotSupportedException($"ASAR entry '{normalized}' is a symlink.");
        }

        if (entry.IsUnpacked)
        {
            if (_sourcePath is not null)
            {
                var unpackedPath = Path.Combine(
                    _sourcePath + ".unpacked",
                    normalized.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(unpackedPath))
                {
                    return File.ReadAllBytes(unpackedPath);
                }
            }

            throw new FileNotFoundException($"Unpacked ASAR entry is not available on disk: {normalized}", normalized);
        }

        if (entry.Size < 0 || entry.Size > int.MaxValue)
        {
            throw new InvalidDataException($"ASAR entry '{normalized}' has unsupported size {entry.Size}.");
        }

        long absOffset = _payloadStart + entry.Offset;
        if (absOffset < _payloadStart || absOffset + entry.Size > _sourceStream.Length)
        {
            throw new InvalidDataException($"ASAR entry '{normalized}' exceeds archive bounds.");
        }

        var buffer = new byte[(int)entry.Size];
        _sourceStream.Position = absOffset;
        ReadExactly(_sourceStream, buffer);
        return buffer;
    }

    /// <summary>
    /// Reads a packed archive file as UTF-8 text.
    /// </summary>
    public string ReadFileText(string relativePath) =>
        Encoding.UTF8.GetString(ReadFileBytes(relativePath));

    /// <summary>
    /// Replaces or inserts a packed file's bytes in memory until Save() is called.
    /// </summary>
    public void WriteFileBytes(string relativePath, byte[] bytes)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(bytes);
        var normalized = NormalizePath(relativePath);

        if (TryFindNode(_root, normalized, out var existing))
        {
            if (IsDirectoryNode(existing))
            {
                throw new InvalidOperationException($"Cannot overwrite directory '{normalized}' with a file.");
            }

            existing.Remove("unpacked");
            existing.Remove("link");
            existing["size"] = bytes.Length;
        }
        else
        {
            AddNodeForPath(_root, normalized, bytes.Length);
        }

        _modifiedFiles[normalized] = bytes.ToArray();
    }

    /// <summary>
    /// Replaces or inserts a packed archive file with UTF-8 text.
    /// </summary>
    public void WriteFileText(string relativePath, string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        WriteFileBytes(relativePath, Encoding.UTF8.GetBytes(content));
    }

    /// <summary>
    /// Extracts all packed entries from the archive into a destination directory.
    /// </summary>
    public void UnpackAll(string destinationDirectory, bool overwrite = true)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        var destRoot = Path.GetFullPath(destinationDirectory);
        Directory.CreateDirectory(destRoot);

        foreach (var entry in ListFiles())
        {
            if (entry.IsSymlink || entry.IsUnpacked)
            {
                continue;
            }

            var targetPath = ResolveSafeChildPath(destRoot, entry.Path);
            var parent = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            if (!overwrite && File.Exists(targetPath))
            {
                continue;
            }

            File.WriteAllBytes(targetPath, ReadFileBytes(entry.Path));
        }
    }

    /// <summary>
    /// Checks whether any packed file inside the archive contains the given ASCII/UTF-8 marker.
    /// Useful for fast non-destructive patch detection.
    /// </summary>
    public bool ContainsMarkerInCandidateFiles(string marker, Func<string, bool>? pathFilter = null)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrEmpty(marker);

        foreach (var entry in ListFiles())
        {
            if (entry.IsUnpacked || entry.IsSymlink)
            {
                continue;
            }

            if (pathFilter is not null && !pathFilter(entry.Path))
            {
                continue;
            }

            var text = ReadFileText(entry.Path);
            if (text.Contains(marker, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Repacks and writes the ASAR archive safely to <paramref name="outputPath"/> using atomic replacement.
    /// Note: if <paramref name="outputPath"/> matches the currently open archive, the source stream is closed
    /// after staging into a temporary file so Windows file locks are avoided.
    /// </summary>
    public void Save(string outputPath)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var fullOutputPath = Path.GetFullPath(outputPath);
        var outputDir = Path.GetDirectoryName(fullOutputPath);
        if (!string.IsNullOrEmpty(outputDir))
        {
            Directory.CreateDirectory(outputDir);
        }

        var tempPath = $"{fullOutputPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                Save(fs);
                fs.Flush(flushToDisk: true);
            }

            if (_ownsStream &&
                _sourcePath is not null &&
                string.Equals(_sourcePath, fullOutputPath, StringComparison.OrdinalIgnoreCase))
            {
                _sourceStream.Dispose();
                _disposed = true;
            }

            File.Move(tempPath, fullOutputPath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best-effort temp cleanup.
            }

            throw;
        }
    }

    /// <summary>
    /// Serializes the ASAR archive (Chromium Pickle header + rebuilt JSON table + payload stream)
    /// into <paramref name="destination"/>.
    /// </summary>
    public void Save(Stream destination)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(destination);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("Destination stream must be writable.", nameof(destination));
        }

        // Clone the JSON tree so Save() stays pure and repeatable.
        var clonedRoot = JsonNode.Parse(_root.ToJsonString())!.AsObject();
        var packedWritePlan = new List<(string Path, long OriginalOffset, long OriginalSize)>();
        long runningOffset = 0;

        RebuildTreeMetadata(clonedRoot, string.Empty, ref runningOffset, packedWritePlan);

        byte[] jsonBytes = JsonSerializer.SerializeToUtf8Bytes(clonedRoot);
        int paddingBytes = (4 - (jsonBytes.Length % 4)) % 4;
        uint alignedJsonLen = checked((uint)(jsonBytes.Length + paddingBytes));
        uint pickle2PayloadSize = checked(4u + alignedJsonLen);
        uint headerSize = checked(4u + pickle2PayloadSize);

        Span<byte> header = stackalloc byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(header[0..4], 4u);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..8], headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[8..12], pickle2PayloadSize);
        BinaryPrimitives.WriteUInt32LittleEndian(header[12..16], (uint)jsonBytes.Length);

        destination.Write(header);
        destination.Write(jsonBytes);
        if (paddingBytes > 0)
        {
            Span<byte> zeros = stackalloc byte[3];
            zeros.Clear();
            destination.Write(zeros[..paddingBytes]);
        }

        byte[] copyBuffer = new byte[81920];
        foreach (var item in packedWritePlan)
        {
            if (_modifiedFiles.TryGetValue(item.Path, out var modifiedBytes))
            {
                destination.Write(modifiedBytes, 0, modifiedBytes.Length);
                continue;
            }

            if (item.OriginalSize == 0)
            {
                continue;
            }

            _sourceStream.Position = _payloadStart + item.OriginalOffset;
            CopyExact(_sourceStream, destination, item.OriginalSize, copyBuffer);
        }
    }

    private void RebuildTreeMetadata(
        JsonObject node,
        string prefix,
        ref long runningOffset,
        List<(string Path, long OriginalOffset, long OriginalSize)> packedWritePlan)
    {
        if (node["files"] is not JsonObject filesObj)
        {
            return;
        }

        foreach (var kvp in filesObj.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (kvp.Value is not JsonObject child)
            {
                continue;
            }

            string path = string.IsNullOrEmpty(prefix) ? kvp.Key : $"{prefix}/{kvp.Key}";
            if (IsDirectoryNode(child))
            {
                RebuildTreeMetadata(child, path, ref runningOffset, packedWritePlan);
                continue;
            }

            if (child["link"] is not null || child["unpacked"]?.GetValue<bool>() == true)
            {
                continue;
            }

            long originalOffset = ParseOffset(child["offset"]);
            long originalSize = child["size"]?.GetValue<long>() ?? 0;

            long actualSize;
            JsonObject integrity;
            if (_modifiedFiles.TryGetValue(path, out var modifiedBytes))
            {
                actualSize = modifiedBytes.Length;
                integrity = ComputeIntegrity(modifiedBytes);
            }
            else
            {
                actualSize = originalSize;
                integrity = ComputeIntegrityFromSource(originalOffset, originalSize);
            }

            child["size"] = actualSize;
            child["offset"] = runningOffset.ToString(System.Globalization.CultureInfo.InvariantCulture);
            child["integrity"] = integrity;

            packedWritePlan.Add((path, originalOffset, originalSize));
            runningOffset += actualSize;
        }
    }

    private JsonObject ComputeIntegrityFromSource(long offset, long size)
    {
        if (size == 0)
        {
            return ComputeIntegrity(Array.Empty<byte>());
        }

        long absOffset = _payloadStart + offset;
        if (absOffset < _payloadStart || absOffset + size > _sourceStream.Length)
        {
            throw new InvalidDataException($"ASAR entry slice ({offset}+{size}) exceeds stream bounds.");
        }

        _sourceStream.Position = absOffset;
        using var wholeHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var blocks = new JsonArray();

        long remaining = size;
        byte[] buffer = new byte[Math.Min(IntegrityBlockSize, (int)Math.Min(size, 65536))];
        using var blockHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long blockRead = 0;

        while (remaining > 0)
        {
            int toRead = (int)Math.Min(buffer.Length, Math.Min(remaining, IntegrityBlockSize - blockRead));
            int read = _sourceStream.Read(buffer, 0, toRead);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of ASAR stream while hashing.");
            }

            wholeHash.AppendData(buffer, 0, read);
            blockHash.AppendData(buffer, 0, read);
            remaining -= read;
            blockRead += read;

            if (blockRead == IntegrityBlockSize || remaining == 0)
            {
                blocks.Add(Convert.ToHexString(blockHash.GetHashAndReset()).ToLowerInvariant());
                blockRead = 0;
            }
        }

        return new JsonObject
        {
            ["algorithm"] = "SHA256",
            ["hash"] = Convert.ToHexString(wholeHash.GetCurrentHash()).ToLowerInvariant(),
            ["blockSize"] = IntegrityBlockSize,
            ["blocks"] = blocks,
        };
    }

    private static JsonObject ComputeIntegrity(byte[] data)
    {
        string fullHash = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        var blocks = new JsonArray();

        if (data.Length == 0)
        {
            blocks.Add(fullHash);
        }
        else
        {
            for (int offset = 0; offset < data.Length; offset += IntegrityBlockSize)
            {
                int len = Math.Min(IntegrityBlockSize, data.Length - offset);
                string blockHex = Convert.ToHexString(SHA256.HashData(data.AsSpan(offset, len))).ToLowerInvariant();
                blocks.Add(blockHex);
            }
        }

        return new JsonObject
        {
            ["algorithm"] = "SHA256",
            ["hash"] = fullHash,
            ["blockSize"] = IntegrityBlockSize,
            ["blocks"] = blocks,
        };
    }

    private static void WalkEntries(JsonObject node, string prefix, List<AsarFileEntry> results)
    {
        if (node["files"] is not JsonObject filesObj)
        {
            return;
        }

        foreach (var kvp in filesObj.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            if (kvp.Value is not JsonObject child)
            {
                continue;
            }

            string path = string.IsNullOrEmpty(prefix) ? kvp.Key : $"{prefix}/{kvp.Key}";
            if (IsDirectoryNode(child))
            {
                WalkEntries(child, path, results);
            }
            else
            {
                results.Add(BuildEntry(path, child));
            }
        }
    }

    private static AsarFileEntry BuildEntry(string normalizedPath, JsonObject node) => new(
        Path: normalizedPath,
        Size: node["size"]?.GetValue<long>() ?? 0,
        Offset: ParseOffset(node["offset"]),
        IsUnpacked: node["unpacked"]?.GetValue<bool>() == true,
        IsSymlink: node["link"] is not null,
        IsExecutable: node["executable"]?.GetValue<bool>() == true);

    private static bool IsDirectoryNode(JsonObject node) => node["files"] is JsonObject;

    private static bool TryFindNode(JsonObject root, string normalizedPath, out JsonObject found)
    {
        found = root;
        if (string.IsNullOrEmpty(normalizedPath))
        {
            return false;
        }

        var parts = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        JsonObject current = root;
        foreach (var part in parts)
        {
            if (current["files"] is not JsonObject filesObj ||
                filesObj[part] is not JsonObject next)
            {
                return false;
            }

            current = next;
        }

        found = current;
        return true;
    }

    private static void AddNodeForPath(JsonObject root, string normalizedPath, long size)
    {
        var parts = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            throw new ArgumentException("Archive entry path cannot be empty.", nameof(normalizedPath));
        }

        JsonObject current = root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            var filesObj = current["files"] as JsonObject ?? (JsonObject)(current["files"] = new JsonObject());
            if (filesObj[parts[i]] is not JsonObject dirNode)
            {
                dirNode = new JsonObject { ["files"] = new JsonObject() };
                filesObj[parts[i]] = dirNode;
            }
            else if (dirNode["files"] is not JsonObject)
            {
                throw new InvalidOperationException($"Path segment '{parts[i]}' is already a file.");
            }

            current = dirNode;
        }

        var parentFiles = current["files"] as JsonObject ?? (JsonObject)(current["files"] = new JsonObject());
        parentFiles[parts[^1]] = new JsonObject
        {
            ["size"] = size,
            ["offset"] = "0",
        };
    }

    private static string ResolveSafeChildPath(string rootDirectory, string normalizedArchivePath)
    {
        var candidate = Path.GetFullPath(
            Path.Combine(rootDirectory, normalizedArchivePath.Replace('/', Path.DirectorySeparatorChar)));
        var rootWithSep = rootDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? rootDirectory
            : rootDirectory + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(rootWithSep, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"Unsafe ASAR path traversal detected: '{normalizedArchivePath}'.");
        }

        return candidate;
    }

    private static long ParseOffset(JsonNode? node)
    {
        if (node is null)
        {
            return 0;
        }

        if (node is JsonValue val)
        {
            if (val.TryGetValue<long>(out long num))
            {
                return num;
            }

            if (val.TryGetValue<string>(out string? str) &&
                long.TryParse(str, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long parsed))
            {
                return parsed;
            }
        }

        return 0;
    }

    public static string NormalizePath(string path) =>
        path.Replace('\\', '/').TrimStart('/');

    private static void ReadExactly(Stream stream, Span<byte> destination)
    {
        int totalRead = 0;
        while (totalRead < destination.Length)
        {
            int read = stream.Read(destination[totalRead..]);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of ASAR stream.");
            }

            totalRead += read;
        }
    }

    private static void CopyExact(Stream source, Stream destination, long count, byte[] buffer)
    {
        long remaining = count;
        while (remaining > 0)
        {
            int toRead = (int)Math.Min(buffer.Length, remaining);
            int read = source.Read(buffer, 0, toRead);
            if (read <= 0)
            {
                throw new EndOfStreamException("Unexpected end of source ASAR payload.");
            }

            destination.Write(buffer, 0, read);
            remaining -= read;
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsStream)
        {
            _sourceStream.Dispose();
        }
    }
}
