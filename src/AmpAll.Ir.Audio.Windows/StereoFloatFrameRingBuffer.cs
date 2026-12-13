using System.Threading;

namespace AmpAll.Ir.Audio.Windows;

/// <summary>
/// Single-producer/single-consumer lock-free ring buffer for interleaved stereo float frames.
/// The capture callback is the sole writer and the render callback is the sole reader.
/// Overflow drops newest frames; underflow returns silence. Reset only while both sides are stopped.
/// </summary>
public sealed class StereoFloatFrameRingBuffer
{
    private readonly float[] _samples;
    private readonly int _capacityFrames;
    private readonly int _mask;
    private long _writeFrame;
    private long _readFrame;
    private long _droppedFrames;
    private long _underrunFrames;

    public StereoFloatFrameRingBuffer(int capacityFrames = 16_384)
    {
        if (capacityFrames < 2 || (capacityFrames & (capacityFrames - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(capacityFrames), "Capacity must be a power of two and at least two frames.");
        _capacityFrames = capacityFrames;
        _mask = capacityFrames - 1;
        _samples = new float[checked(capacityFrames * 2)];
    }

    public int CapacityFrames => _capacityFrames;
    public long DroppedFrames => Interlocked.Read(ref _droppedFrames);
    public long UnderrunFrames => Interlocked.Read(ref _underrunFrames);
    public int AvailableFrames
    {
        get
        {
            var available = Volatile.Read(ref _writeFrame) - Volatile.Read(ref _readFrame);
            return (int)Math.Clamp(available, 0, _capacityFrames);
        }
    }

    /// <summary>Writes complete L/R frames and returns the number accepted.</summary>
    public int Write(ReadOnlySpan<float> interleaved)
    {
        if ((interleaved.Length & 1) != 0)
            throw new ArgumentException("Stereo data must contain complete interleaved frames.", nameof(interleaved));

        var accepted = 0;
        var write = Volatile.Read(ref _writeFrame);
        for (var i = 0; i < interleaved.Length; i += 2)
        {
            var read = Volatile.Read(ref _readFrame);
            if (write - read >= _capacityFrames)
            {
                Interlocked.Increment(ref _droppedFrames);
                continue;
            }

            var slot = (int)(write & _mask) * 2;
            _samples[slot] = interleaved[i];
            _samples[slot + 1] = interleaved[i + 1];
            write++;
            Volatile.Write(ref _writeFrame, write);
            accepted++;
        }

        return accepted;
    }

    /// <summary>Reads complete L/R frames; missing frames are filled with silence.</summary>
    public int Read(Span<float> interleaved)
    {
        if ((interleaved.Length & 1) != 0)
            throw new ArgumentException("Stereo destination must contain complete interleaved frames.", nameof(interleaved));

        var read = Volatile.Read(ref _readFrame);
        var copied = 0;
        for (var i = 0; i < interleaved.Length; i += 2)
        {
            var write = Volatile.Read(ref _writeFrame);
            if (read >= write)
            {
                interleaved[i] = 0f;
                interleaved[i + 1] = 0f;
                Interlocked.Increment(ref _underrunFrames);
                continue;
            }

            var slot = (int)(read & _mask) * 2;
            interleaved[i] = _samples[slot];
            interleaved[i + 1] = _samples[slot + 1];
            read++;
            Volatile.Write(ref _readFrame, read);
            copied++;
        }

        return copied;
    }

    /// <summary>Call only after capture and render have stopped.</summary>
    public void Reset()
    {
        Array.Clear(_samples);
        Volatile.Write(ref _writeFrame, 0);
        Volatile.Write(ref _readFrame, 0);
        Interlocked.Exchange(ref _droppedFrames, 0);
        Interlocked.Exchange(ref _underrunFrames, 0);
    }
}
