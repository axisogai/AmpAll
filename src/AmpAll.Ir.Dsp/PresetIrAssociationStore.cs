using System.Text.Json;

namespace AmpAll.Ir.Dsp;

/// <summary>
/// Local-only persistence for preset-to-IR association documents.
/// Files are stored separately from presets and hardware state.
/// </summary>
public static class PresetIrAssociationStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true
    };

    public static IReadOnlyList<PresetIrAssociation> ReadDirectory(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        var root = Path.GetFullPath(directoryPath);
        if (!Directory.Exists(root))
            return Array.Empty<PresetIrAssociation>();
        EnsureDirectoryIsNotReparsePoint(root);

        var associations = new List<PresetIrAssociation>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(root, "*.json", SearchOption.TopDirectoryOnly)
                     .OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            var info = new FileInfo(path);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget is not null)
                throw new InvalidDataException($"Association file '{info.Name}' must not be a symbolic link or reparse point.");
            if (info.Length <= 0 || info.Length > PresetIrAssociationReader.MaximumAssociationBytes)
                throw new InvalidDataException($"Association file '{info.Name}' is empty or exceeds the permitted size.");

            var association = PresetIrAssociationReader.Read(File.ReadAllBytes(path));
            var expectedName = association.AssociationId + ".json";
            if (!info.Name.Equals(expectedName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Association file '{info.Name}' does not match its association ID.");
            if (!ids.Add(association.AssociationId))
                throw new InvalidDataException($"Duplicate association ID '{association.AssociationId}'.");

            associations.Add(association);
        }

        return associations;
    }

    /// <summary>
    /// Atomically creates or replaces one association file. The input is validated before
    /// touching the destination; a failed write leaves the previous file intact.
    /// </summary>
    public static string WriteAtomic(string directoryPath, PresetIrAssociation association)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);
        ArgumentNullException.ThrowIfNull(association);

        var json = JsonSerializer.SerializeToUtf8Bytes(association, JsonOptions);
        var validated = PresetIrAssociationReader.Read(json);
        var root = Path.GetFullPath(directoryPath);
        Directory.CreateDirectory(root);
        EnsureDirectoryIsNotReparsePoint(root);

        // Read the existing catalog first so malformed files and duplicate IDs cannot be
        // silently hidden by writing a new association.
        var existing = ReadDirectory(root);
        if (existing.Any(item =>
                item.AssociationId.Equals(validated.AssociationId, StringComparison.OrdinalIgnoreCase)))
        {
            // Updating the file with the same ID is allowed; ReadDirectory already guarantees
            // that its filename is the canonical <associationId>.json name.
        }

        var destination = Path.Combine(root, validated.AssociationId + ".json");
        var temporary = Path.Combine(root, "." + validated.AssociationId + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                       bufferSize: 4096, options: FileOptions.WriteThrough))
            {
                stream.Write(json);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporary, destination, overwrite: true);
            return destination;
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static void EnsureDirectoryIsNotReparsePoint(string path)
    {
        var info = new DirectoryInfo(path);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.LinkTarget is not null)
            throw new InvalidDataException("Association directory must not be a symbolic link or reparse point.");
    }
}
