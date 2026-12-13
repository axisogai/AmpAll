using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using AmpAll.Ir.Dsp;

var passed = 0;

Run("delta IR reproduces input", () =>
{
    var convolver = new FirConvolver([1f]);
    float[] input = [0.25f, -0.5f, 1f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    AssertSequence(input, output);
});

Run("two-tap IR produces expected impulse response", () =>
{
    var convolver = new FirConvolver([1f, 0.5f]);
    float[] input = [1f, 0f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    AssertSequence([1f, 0.5f, 0f], output);
});

Run("state is preserved across blocks", () =>
{
    var convolver = new FirConvolver([1f, 0.25f, -0.125f]);
    float[] first = [1f, 0f];
    float[] second = [0f, 0f];
    float[] firstOutput = new float[first.Length];
    float[] secondOutput = new float[second.Length];
    convolver.Process(first, firstOutput);
    convolver.Process(second, secondOutput);
    AssertSequence([1f, 0.25f], firstOutput);
    AssertSequence([-0.125f, 0f], secondOutput);
});

Run("reset clears convolution history", () =>
{
    var convolver = new FirConvolver([1f, 0.5f]);
    float[] output = new float[1];
    convolver.Process([1f], output);
    convolver.Reset();
    convolver.Process([0f], output);
    AssertNear(0f, output[0]);
});

Run("empty IR is rejected", () =>
    AssertThrows<ArgumentException>(() => _ = new FirConvolver([])));

Run("non-finite IR coefficient is rejected", () =>
    AssertThrows<ArgumentException>(() => _ = new FirConvolver([float.NaN])));

Run("IR above configured maximum is rejected", () =>
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new FirConvolver([1f, 0.5f], maximumTaps: 1)));

Run("short output buffer is rejected", () =>
{
    var convolver = new FirConvolver([1f]);
    AssertThrows<ArgumentException>(() => convolver.Process([1f, 0f], new float[1]));
});

Run("stereo processor applies mono IR to both channels", () =>
{
    var ir = new WaveAudioData(44_100, 1, [1f, 0.5f]);
    var convolver = new StereoFirConvolver(ir);
    float[] input = [1f, -1f, 0f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    AssertSequence([1f, -1f, 0.5f, -0.5f], output);
});

Run("stereo processor keeps separate left and right IR channels", () =>
{
    var ir = new WaveAudioData(44_100, 2, [1f, 0f, 0f, 0.5f]);
    var convolver = new StereoFirConvolver(ir);
    float[] input = [1f, 1f, 0f, 0f];
    float[] output = new float[input.Length];
    convolver.Process(input, output);
    // The right IR's first tap is zero and its second tap is 0.5.
    AssertSequence([1f, 0f, 0f, 0.5f], output);
});

Run("stereo processor rejects incomplete frames", () =>
{
    var convolver = new StereoFirConvolver(new WaveAudioData(44_100, 1, [1f]));
    AssertThrows<ArgumentException>(() => convolver.Process([1f], new float[1]));
});

Run("WAV PCM16 mono is decoded and normalized", () =>
{
    var wav = BuildWave(1, 16, 48_000, [0x00, 0x40, 0x00, 0xC0]);
    var audio = WaveReader.Read(wav);
    AssertEqual(1, audio.Channels);
    AssertEqual(48_000, audio.SampleRate);
    AssertSequence([0.5f, -0.5f], audio.Samples);
});

Run("WAV PCM24 stereo is decoded", () =>
{
    byte[] samples = [0x00, 0x00, 0x40, 0x00, 0x00, 0xC0];
    var audio = WaveReader.Read(BuildWave(2, 24, 44_100, samples));
    AssertEqual(2, audio.Channels);
    AssertEqual(1, audio.FrameCount);
    AssertSequence([0.5f, -0.5f], audio.Samples);
});

Run("WAV IEEE float32 is decoded", () =>
{
    byte[] samples = new byte[8];
    BinaryPrimitives.WriteInt32LittleEndian(samples.AsSpan(0, 4), BitConverter.SingleToInt32Bits(0.25f));
    BinaryPrimitives.WriteInt32LittleEndian(samples.AsSpan(4, 4), BitConverter.SingleToInt32Bits(-0.75f));
    var audio = WaveReader.Read(BuildWave(1, 32, 96_000, samples, formatTag: 3));
    AssertSequence([0.25f, -0.75f], audio.Samples);
});

Run("truncated WAV is rejected", () =>
{
    var wav = BuildWave(1, 16, 44_100, [0, 0]);
    AssertThrows<InvalidDataException>(() => WaveReader.Read(wav.AsSpan(0, wav.Length - 1)));
});

Run("unsupported WAV encoding is rejected", () =>
    AssertThrows<InvalidDataException>(() => WaveReader.Read(BuildWave(1, 16, 44_100, [0, 0], formatTag: 6))));

Run("non-finite float WAV sample is rejected", () =>
{
    byte[] samples = new byte[4];
    BinaryPrimitives.WriteInt32LittleEndian(samples, BitConverter.SingleToInt32Bits(float.NaN));
    AssertThrows<InvalidDataException>(() => WaveReader.Read(BuildWave(1, 32, 44_100, samples, formatTag: 3)));
});

Run("WAV data size limit is enforced", () =>
    AssertThrows<InvalidDataException>(() => WaveReader.Read(BuildWave(1, 16, 44_100, [0, 0]), maximumDataBytes: 1)));


Run("IR library accepts a WAV with matching SHA-256 and metadata", () =>
{
    WithTempDirectory(root =>
    {
        var wav = BuildWave(1, 16, 44_100, [0, 0]);
        File.WriteAllBytes(Path.Combine(root, "cab.wav"), wav);
        var index = ReadSingleEntryIndex("cab.wav", Convert.ToHexString(SHA256.HashData(wav)), frames: 1);
        AssertEqual(IrLibraryEntryStatus.Valid, IrLibraryIndexReader.ValidateFiles(index, root).Single().Status);
    });
});
Run("IR library rejects path traversal", () =>
{
    WithTempDirectory(root =>
    {
        var index = ReadSingleEntryIndex("../outside.wav", new string('A', 64), frames: 1);
        AssertEqual(IrLibraryEntryStatus.UnsafePath, IrLibraryIndexReader.ValidateFiles(index, root).Single().Status);
    });
});
Run("IR library reports missing WAV without creating files", () =>
{
    WithTempDirectory(root =>
    {
        var index = ReadSingleEntryIndex("missing.wav", new string('A', 64), frames: 1);
        AssertEqual(IrLibraryEntryStatus.MissingFile, IrLibraryIndexReader.ValidateFiles(index, root).Single().Status);
        AssertEqual(false, File.Exists(Path.Combine(root, "missing.wav")));
    });
});
Run("IR library rejects a modified WAV by SHA-256", () =>
{
    WithTempDirectory(root =>
    {
        var wav = BuildWave(1, 16, 44_100, [0, 0]);
        File.WriteAllBytes(Path.Combine(root, "cab.wav"), wav);
        var index = ReadSingleEntryIndex("cab.wav", new string('A', 64), frames: 1);
        AssertEqual(IrLibraryEntryStatus.HashMismatch, IrLibraryIndexReader.ValidateFiles(index, root).Single().Status);
    });
});
Run("IR library rejects unsupported schema version", () =>
{
    var json = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 2, libraryId = "local", entries = Array.Empty<object>() });
    AssertThrows<InvalidDataException>(() => IrLibraryIndexReader.Read(json));
});
Run("IR library rejects duplicate entry IDs", () =>
{
    var entry = new { id = "same", name = "Cab", relativePath = "cab.wav", sha256 = new string('A', 64), sampleRate = 44_100, channels = 1, frames = 1 };
    var json = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, libraryId = "local", entries = new[] { entry, entry } });
    AssertThrows<InvalidDataException>(() => IrLibraryIndexReader.Read(json));
});
Run("IR library reports WAV metadata mismatch", () =>
{
    WithTempDirectory(root =>
    {
        var wav = BuildWave(1, 16, 44_100, [0, 0]);
        File.WriteAllBytes(Path.Combine(root, "cab.wav"), wav);
        var index = ReadSingleEntryIndex("cab.wav", Convert.ToHexString(SHA256.HashData(wav)), frames: 2);
        AssertEqual(IrLibraryEntryStatus.MetadataMismatch, IrLibraryIndexReader.ValidateFiles(index, root).Single().Status);
    });
});
Run("IR library rejects malformed JSON", () =>
    AssertThrows<JsonException>(() => IrLibraryIndexReader.Read("{not-json"u8)));

Console.WriteLine($"\n{passed} offline self-tests passed.");

void Run(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static byte[] BuildWave(ushort channels, ushort bits, uint sampleRate, byte[] samples, ushort formatTag = 1)
{
    var bytesPerSample = bits / 8;
    var blockAlign = checked((ushort)(channels * bytesPerSample));
    var fmt = new byte[16];
    BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(0, 2), formatTag);
    BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(2, 2), channels);
    BinaryPrimitives.WriteUInt32LittleEndian(fmt.AsSpan(4, 4), sampleRate);
    BinaryPrimitives.WriteUInt32LittleEndian(fmt.AsSpan(8, 4), sampleRate * blockAlign);
    BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(12, 2), blockAlign);
    BinaryPrimitives.WriteUInt16LittleEndian(fmt.AsSpan(14, 2), bits);

    var paddedDataLength = samples.Length + (samples.Length & 1);
    var riffSize = 4 + 8 + fmt.Length + 8 + paddedDataLength;
    var result = new byte[8 + riffSize];
    "RIFF"u8.CopyTo(result);
    BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(4, 4), (uint)riffSize);
    "WAVE"u8.CopyTo(result.AsSpan(8, 4));
    "fmt "u8.CopyTo(result.AsSpan(12, 4));
    BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(16, 4), (uint)fmt.Length);
    fmt.CopyTo(result, 20);
    var dataHeader = 20 + fmt.Length;
    "data"u8.CopyTo(result.AsSpan(dataHeader, 4));
    BinaryPrimitives.WriteUInt32LittleEndian(result.AsSpan(dataHeader + 4, 4), (uint)samples.Length);
    samples.CopyTo(result, dataHeader + 8);
    return result;
}


static IrLibraryIndex ReadSingleEntryIndex(string relativePath, string sha256, int frames)
{
    var json = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 1,
        libraryId = "local-library",
        entries = new[]
        {
            new { id = "cab-1", name = "Test Cab", relativePath, sha256, sampleRate = 44_100, channels = 1, frames }
        }
    });
    return IrLibraryIndexReader.Read(json);
}

static void WithTempDirectory(Action<string> action)
{
    var root = Path.Combine(Path.GetTempPath(), "AmpAll-IrTests-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);
    try { action(root); }
    finally { Directory.Delete(root, recursive: true); }
}

static void AssertSequence(ReadOnlySpan<float> expected, ReadOnlySpan<float> actual)
{
    if (expected.Length != actual.Length)
        throw new InvalidOperationException($"Length mismatch: expected {expected.Length}, actual {actual.Length}.");

    for (var i = 0; i < expected.Length; i++)
        AssertNear(expected[i], actual[i]);
}

static void AssertNear(float expected, float actual)
{
    if (MathF.Abs(expected - actual) > 1e-6f)
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void AssertEqual<T>(T expected, T actual) where T : IEquatable<T>
{
    if (!expected.Equals(actual))
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void AssertThrows<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return; }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
