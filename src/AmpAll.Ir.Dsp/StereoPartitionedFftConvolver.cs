namespace AmpAll.Ir.Dsp;

/// <summary>
/// Interleaved stereo wrapper around two independent partitioned FFT engines.
/// Mono IRs are duplicated to left/right; stereo IR channels are kept separate.
/// This is dual-mono processing, not a 2x2 crossfeed convolution matrix.
/// </summary>
public sealed class StereoPartitionedFftConvolver
{
    private readonly PartitionedFftConvolver _left;
    private readonly PartitionedFftConvolver _right;

    public StereoPartitionedFftConvolver(WaveAudioData impulseResponse, int blockSize = 256)
    {
        ArgumentNullException.ThrowIfNull(impulseResponse);
        if (impulseResponse.Channels is not (1 or 2))
            throw new ArgumentException("IR must contain one or two channels.", nameof(impulseResponse));
        if (impulseResponse.Samples.Length == 0 ||
            impulseResponse.Samples.Length % impulseResponse.Channels != 0)
            throw new ArgumentException("IR sample data is invalid.", nameof(impulseResponse));
        if (impulseResponse.FrameCount > PartitionedFftConvolver.MaximumImpulseTaps)
            throw new ArgumentOutOfRangeException(nameof(impulseResponse),
                $"IR length cannot exceed {PartitionedFftConvolver.MaximumImpulseTaps:N0} frames per channel.");

        if (impulseResponse.Channels == 1)
        {
            _left = new PartitionedFftConvolver(impulseResponse.Samples, blockSize);
            _right = new PartitionedFftConvolver(impulseResponse.Samples, blockSize);
        }
        else
        {
            var frames = impulseResponse.FrameCount;
            var left = new float[frames];
            var right = new float[frames];
            for (var frame = 0; frame < frames; frame++)
            {
                left[frame] = impulseResponse.Samples[frame * 2];
                right[frame] = impulseResponse.Samples[frame * 2 + 1];
            }

            _left = new PartitionedFftConvolver(left, blockSize);
            _right = new PartitionedFftConvolver(right, blockSize);
        }
    }

    public int LatencySamples => _left.LatencySamples;
    public int BlockSize => _left.BlockSize;

    public void Process(ReadOnlySpan<float> interleavedInput, Span<float> interleavedOutput)
    {
        if ((interleavedInput.Length & 1) != 0)
            throw new ArgumentException("Stereo input must contain complete interleaved frames.", nameof(interleavedInput));
        if (interleavedOutput.Length != interleavedInput.Length)
            throw new ArgumentException("Input and output spans must have the same length.", nameof(interleavedOutput));

        for (var i = 0; i < interleavedInput.Length; i += 2)
            interleavedOutput[i] = ProcessSample(interleavedInput[i], interleavedInput[i + 1], out interleavedOutput[i + 1]);
    }

    /// <summary>Processes one interleaved stereo frame without allocating.</summary>
    public float ProcessSample(float left, float right, out float processedRight)
    {
        var processedLeft = _left.ProcessSample(left);
        processedRight = _right.ProcessSample(right);
        return processedLeft;
    }

    public void Reset()
    {
        _left.Reset();
        _right.Reset();
    }
}
