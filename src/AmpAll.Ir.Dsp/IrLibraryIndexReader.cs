using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AmpAll.Ir.Dsp;

public sealed record IrLibraryEntry(
    string Id,
    string Name,
    string RelativePath,
    string Sha256,
    int SampleRate,
    int Channels,
    int Frames);

public sealed record IrLibraryIndex(int SchemaVersion, string LibraryId, IReadOnlyList<IrLibraryEntry> Entries);

public enum IrLibraryEntryStatus
{
    Valid,
    MissingFile,
    UnsafePath,
    HashMismatch,
    InvalidAudio,
    MetadataMismatch
}

public sealed record IrLibraryValidationResult(
    IrLibraryEntry Entry,
    IrLibraryEntryStatus Status,
    string? ResolvedPath,
    string? Message);

/// <summary>
/// Loads version-1 local IR metadata and verifies each referenced WAV before use.
/// No file is modified. Invalid/missing entries are reported and must remain bypassed.
/// </summary>
public static class IrLibraryIndexReader
{
    public const int MaximumIndexBytes = 8 * 1024 * 1024;
    public const int MaximumEntries = 10_000;

    private static readonly Regex IdPattern = new("^[A-Za-z0-9._-]{1,80}$", RegexOptions.CultureInvariant);
    private static readonly Regex HashPattern = new("^[A-Fa-f0-9]{64}$", RegexOptions.CultureInvariant);

    public static IrLibraryIndex Read(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaximumIndexBytes)
            throw new InvalidDataException($"IR library index exceeds the {MaximumIndexBytes:N0}-byte limit.");

        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        RequireObject(root, "index");
        EnsureOnlyProperties(root, "schemaVersion", "libraryId", "entries");

        var version = RequiredInt(root, "schemaVersion");
        if (version != 1)
            throw new InvalidDataException($"Unsupported IR library schema version: {version}.");

        var libraryId = RequiredString(root, "libraryId", 80);
        if (!IdPattern.IsMatch(libraryId))
            throw new InvalidDataException("Library ID contains invalid characters.");

        if (!root.TryGetProperty("entries", out var entriesElement) || entriesElement.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Index entries must be an array.");

        if (entriesElement.GetArrayLength() > MaximumEntries)
            throw new InvalidDataException($"IR library index exceeds the {MaximumEntries:N0}-entry limit.");

        var entries = new List<IrLibraryEntry>(entriesElement.GetArrayLength());
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in entriesElement.EnumerateArray())
        {
            RequireObject(item, "entry");
            EnsureOnlyProperties(item, "id", "name", "relativePath", "sha256", "sampleRate", "channels", "frames", "author", "license", "tags");

            var id = RequiredString(item, "id", 80);
            if (!IdPattern.IsMatch(id) || !ids.Add(id))
                throw new InvalidDataException("IR entry ID is invalid or duplicated.");

            var name = RequiredString(item, "name", 160);
            var relativePath = RequiredString(item, "relativePath", 240);
            var hash = RequiredString(item, "sha256", 64);
            if (!HashPattern.IsMatch(hash))
                throw new InvalidDataException($"IR '{id}' has an invalid SHA-256 value.");

            var sampleRate = RequiredInt(item, "sampleRate");
            var channels = RequiredInt(item, "channels");
            var frames = RequiredInt(item, "frames");
            if (sampleRate is < 8_000 or > 384_000 || channels is not (1 or 2) || frames is < 1 or > PartitionedFftConvolver.MaximumImpulseTaps)
                throw new InvalidDataException($"IR '{id}' has invalid audio metadata.");

            ValidateOptionalString(item, "author", 120);
            ValidateOptionalString(item, "license", 500);
            if (item.TryGetProperty("tags", out var tags))
            {
                if (tags.ValueKind != JsonValueKind.Array || tags.GetArrayLength() > 32)
                    throw new InvalidDataException($"IR '{id}' tags must be an array with at most 32 values.");

                var uniqueTags = new HashSet<string>(StringComparer.Ordinal);
                foreach (var tag in tags.EnumerateArray())
                {
                    if (tag.ValueKind != JsonValueKind.String)
                        throw new InvalidDataException($"IR '{id}' contains a non-string tag.");
                    var tagValue = tag.GetString()!;
                    if (string.IsNullOrWhiteSpace(tagValue) || tagValue.Length > 40 || !uniqueTags.Add(tagValue))
                        throw new InvalidDataException($"IR '{id}' contains an empty, oversized, or duplicated tag.");
                }
            }

            entries.Add(new IrLibraryEntry(id, name, relativePath, hash, sampleRate, channels, frames));
        }

        return new IrLibraryIndex(version, libraryId, entries);
    }

    public static IReadOnlyList<IrLibraryValidationResult> ValidateFiles(IrLibraryIndex index, string libraryRoot)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(libraryRoot);

        var root = Path.GetFullPath(libraryRoot);
        var rootPrefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!Directory.Exists(root))
            return index.Entries.Select(entry => new IrLibraryValidationResult(
                entry, IrLibraryEntryStatus.MissingFile, null, "Library directory is missing; keep this entry bypassed.")).ToArray();
        var results = new List<IrLibraryValidationResult>(index.Entries.Count);

        foreach (var entry in index.Entries)
        {
            if (!TryResolveSafePath(root, rootPrefix, entry.RelativePath, out var path))
            {
                results.Add(new(entry, IrLibraryEntryStatus.UnsafePath, null, "Only normalized relative WAV paths inside the library are allowed."));
                continue;
            }

            if (!File.Exists(path))
            {
                results.Add(new(entry, IrLibraryEntryStatus.MissingFile, path, "IR file is missing; keep this entry bypassed."));
                continue;
            }

            if (HasReparsePointInPath(root, path))
            {
                results.Add(new(entry, IrLibraryEntryStatus.UnsafePath, path, "Symbolic links and reparse points are not allowed in IR library paths."));
                continue;
            }

            try
            {
                var fileInfo = new FileInfo(path);
                if (fileInfo.Length <= 0 || fileInfo.Length > WaveReader.DefaultMaximumDataBytes + 1024 * 1024)
                {
                    results.Add(new(entry, IrLibraryEntryStatus.InvalidAudio, path, "WAV file exceeds the permitted size."));
                    continue;
                }

                var fileBytes = File.ReadAllBytes(path);
                var actualHash = Convert.ToHexString(SHA256.HashData(fileBytes));
                if (!actualHash.Equals(entry.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(new(entry, IrLibraryEntryStatus.HashMismatch, path, "SHA-256 does not match the index; keep this entry bypassed."));
                    continue;
                }

                var audio = WaveReader.Read(fileBytes);
                if (audio.SampleRate != entry.SampleRate || audio.Channels != entry.Channels || audio.FrameCount != entry.Frames)
                {
                    results.Add(new(entry, IrLibraryEntryStatus.MetadataMismatch, path, "WAV metadata differs from the index; keep this entry bypassed."));
                    continue;
                }

                results.Add(new(entry, IrLibraryEntryStatus.Valid, path, null));
            }
            catch (InvalidDataException ex)
            {
                results.Add(new(entry, IrLibraryEntryStatus.InvalidAudio, path, ex.Message));
            }
            catch (IOException ex)
            {
                results.Add(new(entry, IrLibraryEntryStatus.InvalidAudio, path, ex.Message));
            }
            catch (UnauthorizedAccessException ex)
            {
                results.Add(new(entry, IrLibraryEntryStatus.InvalidAudio, path, ex.Message));
            }
        }

        return results;
    }



    private static void ValidateOptionalString(JsonElement element, string name, int maximumLength)
    {
        if (!element.TryGetProperty(name, out var value))
            return;
        if (value.ValueKind != JsonValueKind.String || value.GetString()!.Length > maximumLength)
            throw new InvalidDataException($"IR library property '{name}' must be a string no longer than {maximumLength} characters.");
    }

    private static bool HasReparsePointInPath(string root, string fullPath)
    {
        var rootInfo = new DirectoryInfo(root);
        if ((rootInfo.Attributes & FileAttributes.ReparsePoint) != 0 || rootInfo.LinkTarget is not null)
            return true;

        var relative = Path.GetRelativePath(root, fullPath);
        var current = root;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
        {
            current = Path.Combine(current, segment);
            FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget is not null)
                return true;
        }

        return false;
    }

    private static bool TryResolveSafePath(string root, string rootPrefix, string relativePath, out string fullPath)
    {
        fullPath = string.Empty;
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 240 ||
            relativePath.Contains('\\') || relativePath.StartsWith('/') ||
            Path.IsPathRooted(relativePath) || !relativePath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
            return false;

        var segments = relativePath.Split('/');
        if (segments.Any(segment => segment.Length == 0 || segment is "." or ".."))
            return false;

        if (segments.Any(segment => segment.Any(ch => !(char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or '-' or ' '))))
            return false;

        fullPath = Path.GetFullPath(Path.Combine(root, Path.Combine(segments)));
        return fullPath.StartsWith(rootPrefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    private static void RequireObject(JsonElement element, string label)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"IR library {label} must be an object.");
    }

    private static void EnsureOnlyProperties(JsonElement element, params string[] allowed)
    {
        var set = new HashSet<string>(allowed, StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!set.Contains(property.Name))
                throw new InvalidDataException($"Unknown IR library property: {property.Name}.");
    }

    private static string RequiredString(JsonElement element, string name, int maximumLength)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"IR library property '{name}' must be a string.");
        var result = value.GetString()!;
        if (string.IsNullOrWhiteSpace(result) || result.Length > maximumLength)
            throw new InvalidDataException($"IR library property '{name}' is empty or too long.");
        return result;
    }

    private static int RequiredInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || !value.TryGetInt32(out var result))
            throw new InvalidDataException($"IR library property '{name}' must be an integer.");
        return result;
    }
}
