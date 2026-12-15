using System.Text.Json;
using System.Text.RegularExpressions;

namespace AmpAll.Ir.Dsp;

public sealed record PresetIrAssociation(
    int SchemaVersion,
    string AssociationId,
    string PresetId,
    string IrLibraryId,
    string IrId,
    string IrSha256,
    bool Enabled,
    string? Notes);

public enum PresetIrAssociationStatus
{
    Ready,
    Disabled,
    PresetMismatch,
    LibraryMismatch,
    MissingEntry,
    HashMismatch,
    IrNotValidated
}

public sealed record PresetIrAssociationResolution(
    PresetIrAssociationStatus Status,
    IrLibraryEntry? Entry,
    string? Message)
{
    public bool CanActivate => Status == PresetIrAssociationStatus.Ready;
}

/// <summary>
/// Strict reader and fail-closed resolver for local preset-to-IR associations.
/// It never accesses hardware and never resolves a filesystem path itself.
/// </summary>
public static class PresetIrAssociationReader
{
    public const int MaximumAssociationBytes = 64 * 1024;

    private static readonly Regex IdPattern = new("^[A-Za-z0-9._-]{1,80}$", RegexOptions.CultureInvariant);
    private static readonly Regex HashPattern = new("^[A-Fa-f0-9]{64}$", RegexOptions.CultureInvariant);

    public static PresetIrAssociation Read(ReadOnlySpan<byte> json)
    {
        if (json.Length > MaximumAssociationBytes)
            throw new InvalidDataException($"Preset-to-IR association exceeds the {MaximumAssociationBytes:N0}-byte limit.");

        using var document = JsonDocument.Parse(json.ToArray());
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Preset-to-IR association must be a JSON object.");

        EnsureOnlyProperties(root, "schemaVersion", "associationId", "presetId", "irLibraryId", "irId", "irSha256", "enabled", "notes");

        var version = RequiredInt(root, "schemaVersion");
        if (version != 1)
            throw new InvalidDataException($"Unsupported preset-to-IR association schema version: {version}.");

        var associationId = RequiredString(root, "associationId", 80);
        var presetId = RequiredString(root, "presetId", 160);
        var libraryId = RequiredString(root, "irLibraryId", 80);
        var irId = RequiredString(root, "irId", 80);
        var hash = RequiredString(root, "irSha256", 64);

        if (!IdPattern.IsMatch(associationId) || !IdPattern.IsMatch(libraryId) || !IdPattern.IsMatch(irId))
            throw new InvalidDataException("Association, library or IR ID contains invalid characters.");
        if (!HashPattern.IsMatch(hash))
            throw new InvalidDataException("Association IR SHA-256 must contain exactly 64 hexadecimal characters.");

        if (!root.TryGetProperty("enabled", out var enabledElement) ||
            enabledElement.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new InvalidDataException("Association property 'enabled' must be a boolean.");

        string? notes = null;
        if (root.TryGetProperty("notes", out var notesElement))
        {
            if (notesElement.ValueKind != JsonValueKind.String || notesElement.GetString()!.Length > 500)
                throw new InvalidDataException("Association property 'notes' must be a string no longer than 500 characters.");
            notes = notesElement.GetString();
        }

        return new PresetIrAssociation(version, associationId, presetId, libraryId, irId, hash,
            enabledElement.GetBoolean(), notes);
    }

    public static PresetIrAssociationResolution Resolve(
        PresetIrAssociation association,
        string currentPresetId,
        IrLibraryIndex library,
        IReadOnlyList<IrLibraryValidationResult> validationResults)
    {
        ArgumentNullException.ThrowIfNull(association);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentPresetId);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(validationResults);

        if (association.SchemaVersion != 1 || library.SchemaVersion != 1)
            return new(PresetIrAssociationStatus.IrNotValidated, null, "Association or IR library schema version is unsupported.");
        if (!association.Enabled)
            return new(PresetIrAssociationStatus.Disabled, null, "Association is disabled.");
        if (!association.PresetId.Equals(currentPresetId, StringComparison.Ordinal))
            return new(PresetIrAssociationStatus.PresetMismatch, null, "Association belongs to a different local preset.");
        if (!association.IrLibraryId.Equals(library.LibraryId, StringComparison.Ordinal))
            return new(PresetIrAssociationStatus.LibraryMismatch, null, "Association references a different IR library.");

        var entries = library.Entries.Where(entry =>
            entry.Id.Equals(association.IrId, StringComparison.Ordinal)).Take(2).ToArray();
        if (entries.Length != 1)
            return new(PresetIrAssociationStatus.MissingEntry, null, "Referenced IR entry is missing or ambiguous.");

        var entry = entries[0];
        if (!entry.Sha256.Equals(association.IrSha256, StringComparison.OrdinalIgnoreCase))
            return new(PresetIrAssociationStatus.HashMismatch, null, "Association hash differs from the IR library entry.");

        var validations = validationResults.Where(result =>
            result.Entry.Id.Equals(entry.Id, StringComparison.Ordinal)).Take(2).ToArray();
        if (validations.Length != 1 ||
            validations[0].Status != IrLibraryEntryStatus.Valid ||
            validations[0].Entry != entry ||
            string.IsNullOrWhiteSpace(validations[0].ResolvedPath))
            return new(PresetIrAssociationStatus.IrNotValidated, null, "Referenced IR has not passed file, hash, WAV and metadata validation for this exact library entry.");

        return new(PresetIrAssociationStatus.Ready, entry, null);
    }

    private static void EnsureOnlyProperties(JsonElement element, params string[] allowed)
    {
        var set = new HashSet<string>(allowed, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!set.Contains(property.Name))
                throw new InvalidDataException($"Unknown preset-to-IR association property: {property.Name}.");
            if (!seen.Add(property.Name))
                throw new InvalidDataException($"Duplicate preset-to-IR association property: {property.Name}.");
        }
    }

    private static string RequiredString(JsonElement element, string name, int maximumLength)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"Association property '{name}' must be a string.");
        var result = value.GetString()!;
        if (string.IsNullOrWhiteSpace(result) || result.Length > maximumLength)
            throw new InvalidDataException($"Association property '{name}' is empty or too long.");
        return result;
    }

    private static int RequiredInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value) || !value.TryGetInt32(out var result))
            throw new InvalidDataException($"Association property '{name}' must be an integer.");
        return result;
    }
}
