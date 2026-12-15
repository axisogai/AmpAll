using System.Security.Cryptography;

namespace AmpAll.Ir.Dsp;

/// <summary>
/// Creates a deterministic local identity for a preset from its exact file bytes.
/// The identity is content-addressed: byte-identical copies share an ID, and any
/// byte change produces a different ID. It is not a hardware slot or device ID.
/// </summary>
public static class LocalPresetIdentity
{
    public static string FromBytes(ReadOnlySpan<byte> presetBytes)
    {
        if (presetBytes.IsEmpty)
            throw new ArgumentException("A local preset identity cannot be created from an empty file.", nameof(presetBytes));

        return "sha256-" + Convert.ToHexString(SHA256.HashData(presetBytes)).ToLowerInvariant();
    }
}
