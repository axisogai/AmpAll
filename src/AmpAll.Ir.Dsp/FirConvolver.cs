namespace AmpAll.Ir.Dsp;

/// <summary>
/// Streaming single-channel FIR convolution reference implementation.
/// The instance owns its delay line and performs no allocations in Process.
/// It is intended as a deterministic DSP baseline, not yet as the production
/// low-latency engine for long cabinet IRs.
/// </summary>
public sealed class FirConvolver
{
    public const int DefaultMaximumTaps = 65_536;

    private readonly float[] _impulse;
    private readonly float[] _history;
    private int _writeIndex;

    public FirConvolver(ReadOnlySpan<float> impulse, int maximumTaps = DefaultMaximumTaps)
    {
        if (impulse.IsEmpty)
            throw new ArgumentException("The impulse response cannot be empty.", nameof(impulse));

        if (maximumTaps <= 0 || impulse.Length > maximumTaps)
            throw new ArgumentOutOfRangeException(nameof(impulse), $"IR length must be between 1 and {maximumTaps} taps.");

        for (var i = 0; i < impulse.Length; i++)
        {
            if (!float.IsFinite(impulse[i]))
                throw new ArgumentException("IR coefficients must be finite.", nameof(impulse));
        }

        _impulse = impulse.ToArray();
        _history = new float[_impulse.Length];
    }

    public int TapCount => _impulse.Length;

    /// <summary>Processes one block. Input and output may have different lengths, but output must fit input.</summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        if (output.Length < input.Length)
            throw new ArgumentException("Output span is shorter than input span.", nameof(output));

        for (var sampleIndex = 0; sampleIndex < input.Length; sampleIndex++)
        {
            var sample = input[sampleIndex];
            if (!float.IsFinite(sample))
                throw new ArgumentException("Input samples must be finite.", nameof(input));

            _history[_writeIndex] = sample;

            double accumulator = 0;
            var historyIndex = _writeIndex;

            for (var tap = 0; tap < _impulse.Length; tap++)
            {
                accumulator += (double)_impulse[tap] * _history[historyIndex];
                historyIndex--;
                if (historyIndex < 0)
                    historyIndex = _history.Length - 1;
            }

            output[sampleIndex] = (float)accumulator;

            _writeIndex++;
            if (_writeIndex == _history.Length)
                _writeIndex = 0;
        }
    }

    public void Reset()
    {
        Array.Clear(_history);
        _writeIndex = 0;
    }
}
