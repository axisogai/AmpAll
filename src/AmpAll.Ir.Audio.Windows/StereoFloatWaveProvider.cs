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
    private int _outputGainBits = BitConverter.SingleToInt32Bits(0.5f);
    private int _outputPeakBits;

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
    public float OutputGain => BitConverter.Int32BitsToSingle(Volatile.Read(ref _outputGainBits));
    public float OutputPeak => BitConverter.Int32BitsToSingle(Volatile.Read(ref _outputPeakBits));
    public void SetMuted(bool muted) => Volatile.Write(ref _muted, muted ? 1 : 0);

    public void SetOutputGain(float gain)
    {
        if (!float.IsFinite(gain) || gain is < 0f or > 1f)
            throw new ArgumentOutOfRangeException(nameof(gain), "Output gain must be finite and between 0 and 1.");
        Volatile.Write(ref _outputGainBits, BitConverter.SingleToInt32Bits(gain));
    }

    public int Read(Span<byte> bytes)
    {
        if (bytes.Length % WaveFormat.BlockAlign != 0)
            throw new ArgumentException("Render request must contain complete stereo frames.", nameof(bytes));

        var samples = MemoryMarshal.Cast<byte, float>(bytes);
        _ringBuffer.Read(samples);
        _processor?.Process(samples, samples);
        if (IsMuted)
        {
            bytes.Clear();
            Volatile.Write(ref _outputPeakBits, 0);
        }
        else
        {
            var gain = OutputGain;
            var peak = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var sample = samples[i] * gain;
                samples[i] = !float.IsFinite(sample) ? 0f : Math.Clamp(sample, -0.98f, 0.98f);
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            Volatile.Write(ref _outputPeakBits, BitConverter.SingleToInt32Bits(peak));
        }
        return bytes.Length;
    }
}
