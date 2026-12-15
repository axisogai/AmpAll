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

    public StereoFloatFrameRingBuffer(int capacityFrames = 4_096)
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

    /// <summary>
    /// Writes complete L/R frames and returns the number accepted. The producer publishes
    /// the new write index once per batch, after every accepted sample has been copied.
    /// </summary>
    public int Write(ReadOnlySpan<float> interleaved)
    {
        if ((interleaved.Length & 1) != 0)
            throw new ArgumentException("Stereo data must contain complete interleaved frames.", nameof(interleaved));

        var requestedFrames = interleaved.Length / 2;
        if (requestedFrames == 0)
            return 0;

        var write = Volatile.Read(ref _writeFrame);
        var read = Volatile.Read(ref _readFrame);
        var buffered = Math.Clamp(write - read, 0, _capacityFrames);
        var freeFrames = _capacityFrames - (int)buffered;
        var accepted = Math.Min(requestedFrames, freeFrames);

        for (var frame = 0; frame < accepted; frame++)
        {
            var slot = (int)((write + frame) & _mask) * 2;
            var source = frame * 2;
            _samples[slot] = interleaved[source];
            _samples[slot + 1] = interleaved[source + 1];
        }

        if (accepted > 0)
            Volatile.Write(ref _writeFrame, write + accepted);

        var dropped = requestedFrames - accepted;
        if (dropped > 0)
            Interlocked.Add(ref _droppedFrames, dropped);

        return accepted;
    }

    /// <summary>
    /// Reads complete L/R frames; missing frames are filled with silence. The consumer
    /// publishes the new read index once per batch, after copying the available samples.
    /// </summary>
    public int Read(Span<float> interleaved)
    {
        if ((interleaved.Length & 1) != 0)
            throw new ArgumentException("Stereo destination must contain complete interleaved frames.", nameof(interleaved));

        var requestedFrames = interleaved.Length / 2;
        if (requestedFrames == 0)
            return 0;

        var read = Volatile.Read(ref _readFrame);
        var write = Volatile.Read(ref _writeFrame);
        var available = (int)Math.Clamp(write - read, 0, _capacityFrames);
        var copied = Math.Min(requestedFrames, available);

        for (var frame = 0; frame < copied; frame++)
        {
            var slot = (int)((read + frame) & _mask) * 2;
            var destination = frame * 2;
            interleaved[destination] = _samples[slot];
            interleaved[destination + 1] = _samples[slot + 1];
        }

        interleaved[(copied * 2)..].Clear();
        if (copied > 0)
            Volatile.Write(ref _readFrame, read + copied);

        var underrun = requestedFrames - copied;
        if (underrun > 0)
            Interlocked.Add(ref _underrunFrames, underrun);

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
