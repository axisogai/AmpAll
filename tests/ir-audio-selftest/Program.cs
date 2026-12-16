using System.Runtime.InteropServices;
using AmpAll.Ir.Audio.Windows;

var passed = 0;

Run("ring buffer preserves interleaved stereo frame order", () =>
{
    var ring = new StereoFloatFrameRingBuffer(4);
    float[] input = [0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f];
    AssertEqual(3, ring.Write(input));
    var output = new float[6];
    AssertEqual(3, ring.Read(output));
    AssertSequence(input, output);
    AssertEqual(0, ring.AvailableFrames);
});

Run("ring buffer drops newest frames on overflow and reports underflow", () =>
{
    var ring = new StereoFloatFrameRingBuffer(2);
    float[] input = [1f, -1f, 2f, -2f, 3f, -3f];
    AssertEqual(2, ring.Write(input));
    AssertEqual(1L, ring.DroppedFrames);
    var output = new float[6];
    AssertEqual(2, ring.Read(output));
    AssertSequence([1f, -1f, 2f, -2f, 0f, 0f], output);
    AssertEqual(1L, ring.UnderrunFrames);
});

Run("ring buffer preserves frame order across wraparound and batch overflow", () =>
{
    var ring = new StereoFloatFrameRingBuffer(4);
    AssertEqual(3, ring.Write([1f, -1f, 2f, -2f, 3f, -3f]));

    var first = new float[4];
    AssertEqual(2, ring.Read(first));
    AssertSequence([1f, -1f, 2f, -2f], first);

    AssertEqual(3, ring.Write([4f, -4f, 5f, -5f, 6f, -6f, 7f, -7f]));
    AssertEqual(1L, ring.DroppedFrames);

    var wrapped = new float[8];
    AssertEqual(4, ring.Read(wrapped));
    AssertSequence([3f, -3f, 4f, -4f, 5f, -5f, 6f, -6f], wrapped);
    AssertEqual(0, ring.AvailableFrames);
});

Run("ring buffer preserves ordered frames under concurrent producer and consumer", () =>
{
    const int totalFrames = 65_536;
    const int batchFrames = 32;
    var ring = new StereoFloatFrameRingBuffer(64);
    var producer = Task.Run(() =>
    {
        var batch = new float[batchFrames * 2];
        for (var first = 0; first < totalFrames; first += batchFrames)
        {
            var frames = Math.Min(batchFrames, totalFrames - first);
            for (var i = 0; i < frames; i++)
            {
                var sequence = first + i + 1;
                batch[i * 2] = sequence;
                batch[i * 2 + 1] = -sequence;
            }

            // Wait until the entire batch fits. Write intentionally counts any
            // rejected newest frames as dropped, so retrying a partial write would
            // count frames that the stress harness later submits again.
            while (ring.CapacityFrames - ring.AvailableFrames < frames)
                Thread.SpinWait(64);

            AssertEqual(frames, ring.Write(batch.AsSpan(0, frames * 2)));
        }
    });

    var consumer = Task.Run(() =>
    {
        var batch = new float[batchFrames * 2];
        for (var first = 0; first < totalFrames; first += batchFrames)
        {
            var frames = Math.Min(batchFrames, totalFrames - first);
            while (ring.AvailableFrames < frames)
                Thread.SpinWait(64);

            AssertEqual(frames, ring.Read(batch.AsSpan(0, frames * 2)));
            for (var i = 0; i < frames; i++)
            {
                var expected = first + i + 1;
                AssertEqual((float)expected, batch[i * 2]);
                AssertEqual(-(float)expected, batch[i * 2 + 1]);
            }
        }
    });

    Task.WaitAll(producer, consumer);
    AssertEqual(0, ring.AvailableFrames);
    AssertEqual(0L, ring.DroppedFrames);
    AssertEqual(0L, ring.UnderrunFrames);
});

Run("ring buffer reset clears samples and counters", () =>
{
    var ring = new StereoFloatFrameRingBuffer(2);
    ring.Write([1f, 1f, 2f, 2f, 3f, 3f]);
    var ignored = new float[2];
    ring.Read(ignored);
    ring.Reset();
    AssertEqual(0, ring.AvailableFrames);
    AssertEqual(0L, ring.DroppedFrames);
    AssertEqual(0L, ring.UnderrunFrames);
});

Run("ring buffer rejects invalid capacities and partial frames", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() => _ = new StereoFloatFrameRingBuffer(3));
    var ring = new StereoFloatFrameRingBuffer(4);
    AssertThrows<ArgumentException>(() => ring.Write([1f]));
    AssertThrows<ArgumentException>(() => ring.Read(new float[1]));
});

Run("render provider starts muted and drains input to avoid stale playback", () =>
{
    var ring = new StereoFloatFrameRingBuffer(4);
    var provider = new StereoFloatWaveProvider(ring, 48_000);
    AssertEqual(true, provider.IsMuted);
    AssertEqual(0f, provider.OutputPeak);
    ring.Write([0.25f, -0.25f, 0.5f, -0.5f]);
    var bytes = new byte[16];
    AssertEqual(16, provider.Read(bytes.AsSpan()));
    AssertSequence(new float[4], MemoryMarshal.Cast<byte, float>(bytes));
    AssertEqual(0, ring.AvailableFrames);
    AssertEqual(0L, ring.UnderrunFrames);
});

Run("render provider emits queued samples only after explicit unmute", () =>
{
    var ring = new StereoFloatFrameRingBuffer(4);
    var provider = new StereoFloatWaveProvider(ring, 48_000);
    provider.SetMuted(false);
    ring.Write([0.25f, -0.25f, 0.5f, -0.5f]);
    var bytes = new byte[16];
    AssertEqual(16, provider.Read(bytes.AsSpan()));
    AssertSequence([0.125f, -0.125f, 0.25f, -0.25f], MemoryMarshal.Cast<byte, float>(bytes));
    AssertEqual(0.25f, provider.OutputPeak);
});


Run("render provider applies output gain and clamps unsafe peaks", () =>
{
    var ring = new StereoFloatFrameRingBuffer(4);
    var provider = new StereoFloatWaveProvider(ring, 48_000);
    provider.SetMuted(false);
    provider.SetOutputGain(1f);
    ring.Write([2f, -2f, 0.5f, -0.5f]);
    var bytes = new byte[16];
    provider.Read(bytes.AsSpan());
    AssertSequence([0.98f, -0.98f, 0.5f, -0.5f], MemoryMarshal.Cast<byte, float>(bytes));
    AssertEqual(0.98f, provider.OutputPeak);
    AssertThrows<ArgumentOutOfRangeException>(() => provider.SetOutputGain(float.NaN));
    AssertThrows<ArgumentOutOfRangeException>(() => provider.SetOutputGain(1.1f));
});


Run("WASAPI capture diagnostics count discontinuity and timestamp flags per packet", () =>
{
    var diagnostics = new WasapiCaptureDiagnostics();
    diagnostics.Record(NAudio.CoreAudioApi.AudioClientBufferFlags.None);
    diagnostics.Record(NAudio.CoreAudioApi.AudioClientBufferFlags.Silent);
    diagnostics.Record(NAudio.CoreAudioApi.AudioClientBufferFlags.DataDiscontinuity);
    diagnostics.Record(NAudio.CoreAudioApi.AudioClientBufferFlags.TimestampError);
    diagnostics.Record(NAudio.CoreAudioApi.AudioClientBufferFlags.DataDiscontinuity | NAudio.CoreAudioApi.AudioClientBufferFlags.TimestampError);
    AssertEqual(2L, diagnostics.DataDiscontinuityPackets);
    AssertEqual(2L, diagnostics.TimestampErrorPackets);
});

Run("WASAPI host validates FFT block size even when starting in dry bypass", () =>
{
    AssertThrows<ArgumentOutOfRangeException>(() =>
        _ = new WasapiAudioHost("explicit-capture-id", "explicit-render-id", fftBlockSize: 0));
    AssertThrows<ArgumentOutOfRangeException>(() =>
        _ = new WasapiAudioHost("explicit-capture-id", "explicit-render-id", fftBlockSize: 300));
    AssertThrows<ArgumentOutOfRangeException>(() =>
        _ = new WasapiAudioHost("explicit-capture-id", "explicit-render-id", fftBlockSize: 4_096));
});

Run("WASAPI host construction is muted and does not start devices", () =>
{
    var ir = new AmpAll.Ir.Dsp.WaveAudioData(48_000, 1, [1f, 0.5f]);
    var host = new WasapiAudioHost("explicit-capture-id", "explicit-render-id", impulseResponse: ir);
    AssertEqual(true, host.IsMuted);
    AssertEqual(false, host.IsStarted);
    AssertEqual(256, host.DspLatencySamples);
    host.SetOutputGain(0.4f);
    host.DisposeAsync().AsTask().GetAwaiter().GetResult();
});

Run("WASAPI host disposal is idempotent and rejects IR changes afterward", () =>
{
    var ir = new AmpAll.Ir.Dsp.WaveAudioData(48_000, 1, [1f]);
    var host = new WasapiAudioHost("explicit-capture-id", "explicit-render-id");
    host.DisposeAsync().AsTask().GetAwaiter().GetResult();
    AssertThrows<ObjectDisposedException>(() => host.SetImpulseResponse(ir));
    host.DisposeAsync().AsTask().GetAwaiter().GetResult();
    AssertEqual(false, host.IsStarted);
});

Console.WriteLine($"\n{passed} offline audio self-tests passed.");

void Run(string name, Action test)
{
    test();
    passed++;
    Console.WriteLine($"PASS {name}");
}

static void AssertSequence(ReadOnlySpan<float> expected, ReadOnlySpan<float> actual)
{
    if (expected.Length != actual.Length)
        throw new InvalidOperationException("Sequence length mismatch.");
    for (var i = 0; i < expected.Length; i++)
        if (MathF.Abs(expected[i] - actual[i]) > 1e-6f)
            throw new InvalidOperationException($"Expected {expected[i]}, got {actual[i]} at {i}.");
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
