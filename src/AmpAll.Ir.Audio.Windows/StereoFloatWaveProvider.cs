using System.Runtime.InteropServices;
using System.Threading;
using AmpAll.Ir.Dsp;
using NAudio.Wave;

namespace AmpAll.Ir.Audio.Windows;

/// <summary>
/// NAudio render provider backed by the SPSC stereo ring buffer.
/// Starts muted; callers must explicitly unmute after validating the selected route.
/// </summary>
public sealed class StereoFloatWaveProvider : IWaveProvider
{
    private readonly StereoFloatFrameRingBuffer _ringBuffer;
    private readonly StereoPartitionedFftConvolver? _processor;
    private int _muted = 1;

    public StereoFloatWaveProvider(StereoFloatFrameRingBuffer ringBuffer, int sampleRate, StereoPartitionedFftConvolver? processor = null)
    {
        ArgumentNullException.ThrowIfNull(ringBuffer);
        if (sampleRate is < 8_000 or > 384_000)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        _ringBuffer = ringBuffer;
        _processor = processor;
        WaveFormat = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
    }

    public WaveFormat WaveFormat { get; }
    public bool IsMuted => Volatile.Read(ref _muted) != 0;
    public void SetMuted(bool muted) => Volatile.Write(ref _muted, muted ? 1 : 0);

    public int Read(Span<byte> bytes)
    {
        if (bytes.Length % WaveFormat.BlockAlign != 0)
            throw new ArgumentException("Render request must contain complete stereo frames.", nameof(bytes));

        var samples = MemoryMarshal.Cast<byte, float>(bytes);
        _ringBuffer.Read(samples);
        _processor?.Process(samples, samples);
        if (IsMuted)
            bytes.Clear();
        return bytes.Length;
    }
}
