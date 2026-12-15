using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AmpAll.Ir.Dsp;

var passed = 0;

Run("local preset identity is deterministic, content-addressed and rejects empty files", () =>
{
    byte[] original = [0x41, 0x6d, 0x70, 0x41, 0x6c, 0x6c];
    var first = LocalPresetIdentity.FromBytes(original);
    var identicalCopy = LocalPresetIdentity.FromBytes(original.ToArray());
    var changed = LocalPresetIdentity.FromBytes([0x41, 0x6d, 0x70, 0x41, 0x6c, 0x4c]);
    AssertEqual(first, identicalCopy);
    AssertEqual(true, first.StartsWith("sha256-", StringComparison.Ordinal));
    AssertEqual(71, first.Length);
    AssertEqual(true, first.AsSpan(7).ToString().All(char.IsAsciiHexDigit));
    AssertEqual(false, String.Equals(first, changed, StringComparison.Ordinal));
    AssertThrows<ArgumentException>(() => LocalPresetIdentity.FromBytes(ReadOnlySpan<byte>.Empty));
});


Run("IR Studio launch arguments accept local preset paths and reject ambiguity", () =>
{
    var noPreset = IrStudioLaunchOptions.Parse(Array.Empty<string>());
    AssertEqual<string?>(null, noPreset.PresetFilePath);

    var separated = IrStudioLaunchOptions.Parse(["--preset-file", Path.Combine("presets", "clean.bin")]);
    AssertEqual(Path.GetFullPath(Path.Combine("presets", "clean.bin")), separated.PresetFilePath);

    var combined = IrStudioLaunchOptions.Parse(["--preset-file=" + Path.Combine("presets", "lead.bin")]);
    AssertEqual(Path.GetFullPath(Path.Combine("presets", "lead.bin")), combined.PresetFilePath);

    AssertThrows<ArgumentException>(() => IrStudioLaunchOptions.Parse(["--preset-file"]));
    AssertThrows<ArgumentException>(() => IrStudioLaunchOptions.Parse(["--preset-file", "--unknown"]));
    AssertThrows<ArgumentException>(() => IrStudioLaunchOptions.Parse(["--preset-file", ""]));
    AssertThrows<ArgumentException>(() => IrStudioLaunchOptions.Parse(["--preset-file", "one.bin", "--preset-file", "two.bin"]));
    AssertThrows<ArgumentException>(() => IrStudioLaunchOptions.Parse(["--unknown"]));
});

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
{
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new FirConvolver([1f, 0.5f], maximumTaps: 1));
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new PartitionedFftConvolver(
        [1f], maximumTaps: PartitionedFftConvolver.MaximumImpulseTaps + 1));
});

Run("stereo FFT rejects IR above the maximum supported frame count", () =>
{
    var oversized = new WaveAudioData(48_000, 1, new float[PartitionedFftConvolver.MaximumImpulseTaps + 1]);
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new StereoPartitionedFftConvolver(oversized));
});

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

Run("IR library rejects frame counts above the DSP limit", () =>
    AssertThrows<InvalidDataException>(() => ReadSingleEntryIndex(
        "long.wav", new string('A', 64), PartitionedFftConvolver.MaximumImpulseTaps + 1)));

Run("IR library rejects an index above the byte limit", () =>
{
    var oversized = new byte[IrLibraryIndexReader.MaximumIndexBytes + 1];
    AssertThrows<InvalidDataException>(() => IrLibraryIndexReader.Read(oversized));
});

Run("IR library rejects too many entries before validating their contents", () =>
{
    var entries = Enumerable.Repeat(new { id = "x" }, IrLibraryIndexReader.MaximumEntries + 1).ToArray();
    var json = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = 1, libraryId = "local", entries });
    AssertThrows<InvalidDataException>(() => IrLibraryIndexReader.Read(json));
});


Run("preset-to-IR association reader accepts a valid v1 document", () =>
{
    var association = ReadAssociation();
    AssertEqual(1, association.SchemaVersion);
    AssertEqual("preset-1", association.PresetId);
    AssertEqual(true, association.Enabled);
});

Run("preset-to-IR association rejects unsupported versions and unknown properties", () =>
{
    var unsupported = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 2, associationId = "assoc-1", presetId = "preset-1",
        irLibraryId = "local-library", irId = "cab-1", irSha256 = new string('A', 64), enabled = true
    });
    AssertThrows<InvalidDataException>(() => PresetIrAssociationReader.Read(unsupported));

    var unknown = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 1, associationId = "assoc-1", presetId = "preset-1",
        irLibraryId = "local-library", irId = "cab-1", irSha256 = new string('A', 64),
        enabled = true, filePath = "C:/outside.wav"
    });
    AssertThrows<InvalidDataException>(() => PresetIrAssociationReader.Read(unknown));

    var duplicateProperty = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
    {
        schemaVersion = 1,
        associationId = "assoc-1",
        presetId = "preset-1",
        irLibraryId = "local-library",
        irId = "cab-1",
        irSha256 = new string('A', 64),
        enabled = true
    }).Replace("""enabled":true""", """enabled":true,"enabled":false""", StringComparison.Ordinal));
    AssertThrows<InvalidDataException>(() => PresetIrAssociationReader.Read(duplicateProperty));
});

Run("preset-to-IR association rejects an oversized document", () =>
{
    var oversized = new byte[PresetIrAssociationReader.MaximumAssociationBytes + 1];
    AssertThrows<InvalidDataException>(() => PresetIrAssociationReader.Read(oversized));
});

Run("preset-to-IR association resolves only a validated matching IR", () =>
{
    WithTempDirectory(root =>
    {
        var wav = BuildWave(1, 16, 44_100, [0, 0]);
        File.WriteAllBytes(Path.Combine(root, "cab.wav"), wav);
        var index = ReadSingleEntryIndex("cab.wav", Convert.ToHexString(SHA256.HashData(wav)), frames: 1);
        var validation = IrLibraryIndexReader.ValidateFiles(index, root);
        var association = ReadAssociation(hash: index.Entries.Single().Sha256);
        var result = PresetIrAssociationReader.Resolve(association, "preset-1", index, validation);
        AssertEqual(PresetIrAssociationStatus.Ready, result.Status);
        AssertEqual(true, result.CanActivate);
        AssertEqual("cab-1", result.Entry?.Id);
    });
});

Run("preset-to-IR association remains inactive when disabled or preset mismatches", () =>
{
    var index = new IrLibraryIndex(1, "local-library",
        [new IrLibraryEntry("cab-1", "Cab", "cab.wav", new string('A', 64), 44_100, 1, 1)]);
    var valid = new[] { new IrLibraryValidationResult(index.Entries[0], IrLibraryEntryStatus.Valid, "cab.wav", null) };

    var disabled = PresetIrAssociationReader.Resolve(ReadAssociation(enabled: false), "preset-1", index, valid);
    AssertEqual(PresetIrAssociationStatus.Disabled, disabled.Status);
    AssertEqual(false, disabled.CanActivate);

    var wrongPreset = PresetIrAssociationReader.Resolve(ReadAssociation(), "another-preset", index, valid);
    AssertEqual(PresetIrAssociationStatus.PresetMismatch, wrongPreset.Status);
});

Run("preset-to-IR association rejects a different library, missing entry and hash mismatch", () =>
{
    var entry = new IrLibraryEntry("cab-1", "Cab", "cab.wav", new string('A', 64), 44_100, 1, 1);
    var index = new IrLibraryIndex(1, "local-library", [entry]);
    var valid = new[] { new IrLibraryValidationResult(entry, IrLibraryEntryStatus.Valid, "cab.wav", null) };

    var wrongLibrary = PresetIrAssociationReader.Resolve(ReadAssociation(libraryId: "other-library"), "preset-1", index, valid);
    AssertEqual(PresetIrAssociationStatus.LibraryMismatch, wrongLibrary.Status);

    var missing = PresetIrAssociationReader.Resolve(ReadAssociation(irId: "missing"), "preset-1", index, valid);
    AssertEqual(PresetIrAssociationStatus.MissingEntry, missing.Status);

    var wrongHash = PresetIrAssociationReader.Resolve(ReadAssociation(hash: new string('B', 64)), "preset-1", index, valid);
    AssertEqual(PresetIrAssociationStatus.HashMismatch, wrongHash.Status);
});

Run("preset-to-IR association rejects an IR that has not passed library validation", () =>
{
    var entry = new IrLibraryEntry("cab-1", "Cab", "cab.wav", new string('A', 64), 44_100, 1, 1);
    var index = new IrLibraryIndex(1, "local-library", [entry]);
    var invalid = new[] { new IrLibraryValidationResult(entry, IrLibraryEntryStatus.HashMismatch, "cab.wav", "hash mismatch") };
    var result = PresetIrAssociationReader.Resolve(ReadAssociation(), "preset-1", index, invalid);
    AssertEqual(PresetIrAssociationStatus.IrNotValidated, result.Status);
    AssertEqual(false, result.CanActivate);
});

Run("preset-to-IR association rejects forged or mismatched validation records", () =>
{
    var entry = new IrLibraryEntry("cab-1", "Cab", "cab.wav", new string('A', 64), 44_100, 1, 1);
    var index = new IrLibraryIndex(1, "local-library", [entry]);
    var differentEntry = entry with { Sha256 = new string('B', 64) };
    var forged = new[] { new IrLibraryValidationResult(differentEntry, IrLibraryEntryStatus.Valid, "cab.wav", null) };
    var result = PresetIrAssociationReader.Resolve(ReadAssociation(), "preset-1", index, forged);
    AssertEqual(PresetIrAssociationStatus.IrNotValidated, result.Status);

    var unsupportedAssociation = ReadAssociation() with { SchemaVersion = 2 };
    result = PresetIrAssociationReader.Resolve(unsupportedAssociation, "preset-1", index,
        [new IrLibraryValidationResult(entry, IrLibraryEntryStatus.Valid, "cab.wav", null)]);
    AssertEqual(PresetIrAssociationStatus.IrNotValidated, result.Status);
});

Run("preset-to-IR association store writes and replaces atomically", () =>
{
    WithTempDirectory(root =>
    {
        var first = ReadAssociation();
        var path = PresetIrAssociationStore.WriteAtomic(root, first);
        AssertEqual(true, File.Exists(path));
        AssertEqual(1, PresetIrAssociationStore.ReadDirectory(root).Count);

        var updated = first with { Notes = "updated locally" };
        PresetIrAssociationStore.WriteAtomic(root, updated);
        var loaded = PresetIrAssociationStore.ReadDirectory(root).Single();
        AssertEqual("updated locally", loaded.Notes);
        AssertEqual("assoc-1.json", Path.GetFileName(path));
    });
});

Run("preset-to-IR association store preserves the last valid file after rejected input", () =>
{
    WithTempDirectory(root =>
    {
        var original = ReadAssociation();
        var path = PresetIrAssociationStore.WriteAtomic(root, original);
        var before = File.ReadAllBytes(path);
        AssertThrows<InvalidDataException>(() =>
            PresetIrAssociationStore.WriteAtomic(root, original with { SchemaVersion = 2 }));
        AssertSequence(before.Select(value => (float)value).ToArray(),
            File.ReadAllBytes(path).Select(value => (float)value).ToArray());
        AssertEqual("assoc-1", PresetIrAssociationStore.ReadDirectory(root).Single().AssociationId);
    });
});

Run("preset-to-IR association store rejects noncanonical filenames and duplicate IDs", () =>
{
    WithTempDirectory(root =>
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(ReadAssociation(), new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });
        File.WriteAllBytes(Path.Combine(root, "wrong-name.json"), json);
        AssertThrows<InvalidDataException>(() => PresetIrAssociationStore.ReadDirectory(root));
    });

    WithTempDirectory(root =>
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };
        var json = JsonSerializer.SerializeToUtf8Bytes(ReadAssociation(), options);
        File.WriteAllBytes(Path.Combine(root, "assoc-1.json"), json);
        var uppercase = JsonSerializer.SerializeToUtf8Bytes(ReadAssociation() with { AssociationId = "ASSOC-1" }, options);
        File.WriteAllBytes(Path.Combine(root, "ASSOC-1.json"), uppercase);
        AssertThrows<InvalidDataException>(() => PresetIrAssociationStore.ReadDirectory(root));
    });
});

Run("partitioned FFT matches direct FIR across partitions and irregular chunks", () =>
{
    const int blockSize = 64;
    var random = new Random(7319);
    var impulse = new float[317];
    var input = new float[2_113];
    for (var i = 0; i < impulse.Length; i++)
        impulse[i] = (float)(random.NextDouble() * 0.2 - 0.1);
    for (var i = 0; i < input.Length; i++)
        input[i] = (float)(random.NextDouble() * 2.0 - 1.0);

    var reference = new FirConvolver(impulse);
    var expected = new float[input.Length];
    reference.Process(input, expected);

    var fft = new PartitionedFftConvolver(impulse, blockSize);
    var actual = new float[input.Length];
    var chunkSizes = new[] { 13, 97, 64, 211, 5, 128, 333, 64, 512, 686 };
    var position = 0;
    var chunkIndex = 0;
    while (position < input.Length)
    {
        var count = Math.Min(chunkSizes[chunkIndex++ % chunkSizes.Length], input.Length - position);
        fft.Process(input.AsSpan(position, count), actual.AsSpan(position, count));
        position += count;
    }

    for (var i = 0; i < actual.Length; i++)
    {
        var delayedExpected = i < blockSize ? 0f : expected[i - blockSize];
        if (MathF.Abs(delayedExpected - actual[i]) > 2e-4f)
            throw new InvalidOperationException($"FFT mismatch at {i}: expected {delayedExpected}, got {actual[i]}.");
    }
});

Run("partitioned FFT reset clears pending input and convolution history", () =>
{
    var fft = new PartitionedFftConvolver([1f, 0.5f, 0.25f], blockSize: 32);
    var first = new float[32];
    first[0] = 1f;
    var output = new float[32];
    fft.Process(first, output);
    fft.Reset();

    var zeros = new float[96];
    var afterReset = new float[96];
    fft.Process(zeros, afterReset);
    AssertSequence(new float[96], afterReset);
});

Run("partitioned FFT validates block size and finite input", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new PartitionedFftConvolver([1f], blockSize: 48));
    var fft = new PartitionedFftConvolver([1f], blockSize: 32);
    AssertThrows<ArgumentException>(() => fft.Process([float.NaN], new float[1]));
});


Run("partitioned FFT matches FIR at partition boundary lengths", () =>
{
    foreach (var blockSize in new[] { 32, 128, 256 })
    {
        foreach (var tapCount in new[] { blockSize - 1, blockSize, blockSize + 1, blockSize * 2 + 3 })
        {
            var impulse = new float[tapCount];
            impulse[0] = 0.75f;
            if (tapCount > 1) impulse[^1] = -0.125f;
            var input = new float[blockSize * 4 + 7];
            input[0] = 1f;
            input[blockSize + 2] = -0.5f;
            var expected = new float[input.Length];
            new FirConvolver(impulse).Process(input, expected);
            var actual = new float[input.Length];
            new PartitionedFftConvolver(impulse, blockSize).Process(input, actual);
            for (var i = 0; i < actual.Length; i++)
            {
                var reference = i < blockSize ? 0f : expected[i - blockSize];
                if (MathF.Abs(reference - actual[i]) > 2e-4f)
                    throw new InvalidOperationException($"Boundary mismatch (B={blockSize}, taps={tapCount}, sample={i}).");
            }
        }
    }
});

Run("partitioned FFT Process performs no managed allocations after warm-up", () =>
{
    var fft = new PartitionedFftConvolver(new float[1_024], blockSize: 256);
    var input = new float[256];
    var output = new float[256];
    fft.Process(input, output);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < 32; i++)
        fft.Process(input, output);
    var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    AssertEqual(0L, allocated);
});


Run("stereo partitioned FFT matches direct stereo FIR with dual-mono and stereo IRs", () =>
{
    foreach (var ir in new[]
    {
        new WaveAudioData(44_100, 1, [1f, 0.25f, -0.125f]),
        new WaveAudioData(44_100, 2, [1f, 0.5f, 0.25f, -0.25f, -0.125f, 0.125f])
    })
    {
        var input = new float[512];
        var random = new Random(ir.Channels);
        for (var i = 0; i < input.Length; i++)
            input[i] = (float)(random.NextDouble() * 2.0 - 1.0);
        var expected = new float[input.Length];
        new StereoFirConvolver(ir).Process(input, expected);
        var actual = new float[input.Length];
        var fft = new StereoPartitionedFftConvolver(ir, blockSize: 32);
        fft.Process(input, actual);
        for (var i = 0; i < actual.Length; i++)
        {
            var delayed = i < 64 ? 0f : expected[i - 64];
            if (MathF.Abs(delayed - actual[i]) > 2e-4f)
                throw new InvalidOperationException($"Stereo FFT mismatch at interleaved sample {i}.");
        }
    }
});


Run("live convolution swap crossfades from dry to a prepared IR", () =>
{
    var switcher = new StereoConvolutionSwitcher(transitionFrames: 4, dryDelayFrames: 32);
    switcher.RequestSwap(new StereoPartitionedFftConvolver(
        new WaveAudioData(48_000, 1, [0f]), blockSize: 32));

    var input = new float[64 * 2];
    Array.Fill(input, 1f);
    var output = new float[input.Length];
    switcher.Process(input, output);

    AssertSequence(new float[8], output.AsSpan(0, 8));
    AssertSequence([0.75f, 0.75f, 0.5f, 0.5f, 0.25f, 0.25f, 0f, 0f], output.AsSpan(64, 8));
    AssertEqual(false, switcher.IsTransitioning);
});

Run("live convolution swap crossfades from IR to dry bypass", () =>
{
    var switcher = new StereoConvolutionSwitcher(
        new StereoPartitionedFftConvolver(new WaveAudioData(48_000, 1, [1f]), blockSize: 32),
        transitionFrames: 4, dryDelayFrames: 32);
    var warmup = new float[64 * 2];
    Array.Fill(warmup, 1f);
    var warmupOutput = new float[warmup.Length];
    switcher.Process(warmup, warmupOutput);
    AssertNear(1f, warmupOutput[64]);

    switcher.RequestSwap(null);
    var input = new float[8];
    Array.Fill(input, 1f);
    var output = new float[8];
    switcher.Process(input, output);
    AssertSequence([1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f], output);
    AssertEqual(false, switcher.IsTransitioning);
});

Run("live convolution processing performs no managed allocations", () =>
{
    var switcher = new StereoConvolutionSwitcher(
        new StereoPartitionedFftConvolver(new WaveAudioData(48_000, 1, [1f, 0.25f]), blockSize: 32),
        dryDelayFrames: 32);
    var input = new float[256];
    var output = new float[256];
    switcher.Process(input, output);
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < 32; i++)
        switcher.Process(input, output);
    AssertEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
});

Run("offline FIR versus partitioned FFT benchmark (informational)", () =>
{
    const int sampleCount = 4_096;
    const int blockSize = 256;
    var random = new Random(20261213);
    var input = new float[sampleCount];
    for (var i = 0; i < input.Length; i++)
        input[i] = (float)(random.NextDouble() * 2.0 - 1.0);

    foreach (var tapCount in new[] { 256, 1_024, 4_096 })
    {
        var impulse = new float[tapCount];
        impulse[0] = 1f;
        for (var i = 1; i < impulse.Length; i++)
            impulse[i] = (float)(random.NextDouble() * 0.001 - 0.0005);
        var output = new float[sampleCount];

        var fir = new FirConvolver(impulse);
        fir.Process(input.AsSpan(0, 256), output.AsSpan(0, 256));
        fir.Reset();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        fir.Process(input, output);
        timer.Stop();
        var firMilliseconds = timer.Elapsed.TotalMilliseconds;

        var fft = new PartitionedFftConvolver(impulse, blockSize);
        fft.Process(input.AsSpan(0, 256), output.AsSpan(0, 256));
        fft.Reset();
        timer.Restart();
        fft.Process(input, output);
        timer.Stop();
        var fftMilliseconds = timer.Elapsed.TotalMilliseconds;
        var speedup = fftMilliseconds > 0 ? firMilliseconds / fftMilliseconds : double.PositiveInfinity;
        Console.WriteLine($"BENCH taps={tapCount} samples={sampleCount} block={blockSize} FIR={firMilliseconds:F3}ms FFT={fftMilliseconds:F3}ms ratio={speedup:F2}x");
    }
});


Run("resampler preserves samples when sample rates already match", () =>
{
    var source = new WaveAudioData(48_000, 1, [0.25f, -0.5f, 0.75f]);
    var result = WaveResampler.Resample(source, 48_000);
    AssertSequence(source.Samples, result.Samples);
    AssertEqual(false, ReferenceEquals(source.Samples, result.Samples));
});

Run("resampler rejects an oversized source even when sample rates match", () =>
{
    var source = new WaveAudioData(48_000, 1,
        new float[WaveResampler.MaximumOutputFrames + 1]);
    AssertThrows<InvalidDataException>(() => WaveResampler.Resample(source, 48_000));
});

Run("resampler preserves low-frequency energy while downsampling", () =>
{
    const int sourceRate = 48_000;
    const int targetRate = 16_000;
    const int frames = 4_800;
    var samples = new float[frames];
    for (var i = 0; i < frames; i++)
        samples[i] = MathF.Sin(2f * MathF.PI * 1_000f * i / sourceRate);
    var result = WaveResampler.Resample(new WaveAudioData(sourceRate, 1, samples), targetRate);
    AssertEqual(1_600, result.FrameCount);
    double sumSquares = 0;
    for (var i = 50; i < result.FrameCount - 50; i++)
        sumSquares += result.Samples[i] * result.Samples[i];
    var rms = Math.Sqrt(sumSquares / (result.FrameCount - 100));
    if (rms < 0.6 || rms > 0.8)
        throw new InvalidOperationException($"Unexpected 1 kHz RMS after resampling: {rms}.");
});

Run("resampler attenuates frequencies above the new Nyquist limit", () =>
{
    const int sourceRate = 48_000;
    const int targetRate = 16_000;
    const int frames = 4_800;
    var samples = new float[frames];
    for (var i = 0; i < frames; i++)
        samples[i] = MathF.Sin(2f * MathF.PI * 20_000f * i / sourceRate);
    var result = WaveResampler.Resample(new WaveAudioData(sourceRate, 1, samples), targetRate);
    double sumSquares = 0;
    for (var i = 50; i < result.FrameCount - 50; i++)
        sumSquares += result.Samples[i] * result.Samples[i];
    var rms = Math.Sqrt(sumSquares / (result.FrameCount - 100));
    if (rms > 0.03)
        throw new InvalidOperationException($"Aliased high-frequency RMS is too high: {rms}.");
});

Run("resampler preserves stereo channel separation", () =>
{
    var samples = new float[200 * 2];
    for (var i = 0; i < 200; i++)
    {
        samples[i * 2] = 0.75f;
        samples[i * 2 + 1] = -0.25f;
    }
    var result = WaveResampler.Resample(new WaveAudioData(44_100, 2, samples), 48_000);
    AssertEqual(2, result.Channels);
    for (var i = 20; i < result.FrameCount - 20; i++)
    {
        AssertNear(0.75f, result.Samples[i * 2]);
        AssertNear(-0.25f, result.Samples[i * 2 + 1]);
    }
});

Run("resampler rejects invalid sample rates, radius and non-finite samples", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() => WaveResampler.Resample(new WaveAudioData(48_000, 1, [1f]), 7_999));
    AssertThrows<ArgumentOutOfRangeException>(() => WaveResampler.Resample(new WaveAudioData(48_000, 1, [1f]), 44_100, radius: 4));
    AssertThrows<ArgumentException>(() => WaveResampler.Resample(new WaveAudioData(48_000, 1, [float.NaN]), 44_100));
});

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

static PresetIrAssociation ReadAssociation(
    bool enabled = true,
    string presetId = "preset-1",
    string libraryId = "local-library",
    string irId = "cab-1",
    string? hash = null)
{
    var json = JsonSerializer.SerializeToUtf8Bytes(new
    {
        schemaVersion = 1,
        associationId = "assoc-1",
        presetId,
        irLibraryId = libraryId,
        irId,
        irSha256 = hash ?? new string('A', 64),
        enabled
    });
    return PresetIrAssociationReader.Read(json);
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

static void AssertEqual<T>(T expected, T actual)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual))
        throw new InvalidOperationException($"Expected {expected}, got {actual}.");
}

static void AssertThrows<TException>(Action action) where TException : Exception
{
    try { action(); }
    catch (TException) { return; }
    throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
}
