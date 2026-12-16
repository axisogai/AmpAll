namespace AmpAll.Ir.Dsp;

/// <summary>
/// Stereo interleaved processor. A mono IR is applied independently to both
/// channels; a two-channel IR uses channel 0 for left and channel 1 for right.
/// This is dual-mono channel processing, not a 2x2 crossfeed convolution matrix.
/// </summary>
public sealed class StereoFirConvolver
{
    private readonly FirConvolver _left;
    private readonly FirConvolver _right;

    public StereoFirConvolver(WaveAudioData impulseResponse)
    {
        ArgumentNullException.ThrowIfNull(impulseResponse);
        if (impulseResponse.Channels is not (1 or 2))
            throw new ArgumentException("IR must contain one or two channels.", nameof(impulseResponse));
        if (impulseResponse.Samples.Length == 0 ||
            impulseResponse.Samples.Length % impulseResponse.Channels != 0)
            throw new ArgumentException("IR sample data is invalid.", nameof(impulseResponse));

        if (impulseResponse.Channels == 1)
        {
            _left = new FirConvolver(impulseResponse.Samples);
            _right = new FirConvolver(impulseResponse.Samples);
        }
        else
        {
            var left = new float[impulseResponse.FrameCount];
            var right = new float[impulseResponse.FrameCount];
            for (var frame = 0; frame < impulseResponse.FrameCount; frame++)
            {
                left[frame] = impulseResponse.Samples[frame * 2];
                right[frame] = impulseResponse.Samples[frame * 2 + 1];
            }

            _left = new FirConvolver(left);
            _right = new FirConvolver(right);
        }
    }

    public void Process(ReadOnlySpan<float> interleavedInput, Span<float> interleavedOutput)
    {
        if ((interleavedInput.Length & 1) != 0)
            throw new ArgumentException("Stereo input must contain complete interleaved frames.", nameof(interleavedInput));
        if (interleavedOutput.Length < interleavedInput.Length)
            throw new ArgumentException("Output span is shorter than input span.", nameof(interleavedOutput));

        for (var i = 0; i < interleavedInput.Length; i += 2)
        {
            _left.Process(interleavedInput.Slice(i, 1), interleavedOutput.Slice(i, 1));
            _right.Process(interleavedInput.Slice(i + 1, 1), interleavedOutput.Slice(i + 1, 1));
        }
    }

    public void Reset()
    {
        _left.Reset();
        _right.Reset();
    }
}
