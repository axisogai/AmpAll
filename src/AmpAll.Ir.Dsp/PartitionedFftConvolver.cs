using System.Numerics;

namespace AmpAll.Ir.Dsp;

/// <summary>
/// Uniform partitioned overlap-save FIR convolver.
/// Processes mono float streams with a fixed block latency equal to BlockSize.
/// All work buffers are allocated by the constructor; Process performs no allocations.
/// </summary>
public sealed class PartitionedFftConvolver
{
    public const int MaximumImpulseTaps = 1_048_576;

    private readonly int _blockSize;
    private readonly int _fftSize;
    private readonly int _partitionCount;
    private readonly Complex[][] _impulseSpectra;
    private readonly Complex[][] _inputSpectra;
    private readonly Complex[] _work;
    private readonly Complex[] _sum;
    private readonly float[] _previousBlock;
    private readonly float[] _inputBlock;
    private readonly float[] _outputBlock;
    private int _inputCount;
    private int _outputRead;
    private int _spectrumHead = -1;

    public PartitionedFftConvolver(ReadOnlySpan<float> impulse, int blockSize = 256, int maximumTaps = MaximumImpulseTaps)
    {
        if (impulse.IsEmpty)
            throw new ArgumentException("The impulse response cannot be empty.", nameof(impulse));
        if (maximumTaps is <= 0 or > MaximumImpulseTaps)
            throw new ArgumentOutOfRangeException(nameof(maximumTaps),
                $"Maximum taps must be between 1 and {MaximumImpulseTaps}.");
        if (impulse.Length > maximumTaps)
            throw new ArgumentOutOfRangeException(nameof(impulse), $"IR length must be between 1 and {maximumTaps} taps.");
        if (blockSize is < 32 or > 2048 || (blockSize & (blockSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(blockSize), "Block size must be a power of two between 32 and 2048.");

        for (var i = 0; i < impulse.Length; i++)
            if (!float.IsFinite(impulse[i]))
                throw new ArgumentException("IR coefficients must be finite.", nameof(impulse));

        _blockSize = blockSize;
        _fftSize = blockSize * 2;
        _partitionCount = (impulse.Length + blockSize - 1) / blockSize;
        _impulseSpectra = new Complex[_partitionCount][];
        _inputSpectra = new Complex[_partitionCount][];
        _work = new Complex[_fftSize];
        _sum = new Complex[_fftSize];
        _previousBlock = new float[blockSize];
        _inputBlock = new float[blockSize];
        _outputBlock = new float[blockSize];

        for (var partition = 0; partition < _partitionCount; partition++)
        {
            var spectrum = new Complex[_fftSize];
            var start = partition * blockSize;
            var count = Math.Min(blockSize, impulse.Length - start);
            for (var i = 0; i < count; i++)
                spectrum[i] = new Complex(impulse[start + i], 0);
            Transform(spectrum, inverse: false);
            _impulseSpectra[partition] = spectrum;
            _inputSpectra[partition] = new Complex[_fftSize];
        }

        // The first block of output is silence, making the algorithm's fixed latency explicit.
        _outputRead = 0;
    }

    public int BlockSize => _blockSize;
    public int LatencySamples => _blockSize;
    public int PartitionCount => _partitionCount;

    /// <summary>
    /// Processes an arbitrary number of mono samples. Input and output lengths must match.
    /// The stream has a fixed BlockSize-sample latency. No allocations occur in this method.
    /// </summary>
    public void Process(ReadOnlySpan<float> input, Span<float> output)
    {
        if (output.Length != input.Length)
            throw new ArgumentException("Input and output spans must have the same length.", nameof(output));

        for (var i = 0; i < input.Length; i++)
            output[i] = ProcessSample(input[i]);
    }

    /// <summary>Processes one sample without allocating; useful for interleaved stereo wrappers.</summary>
    public float ProcessSample(float sample)
    {
        if (!float.IsFinite(sample))
            throw new ArgumentException("Input samples must be finite.", nameof(sample));

        var output = _outputBlock[_outputRead++];
        _inputBlock[_inputCount++] = sample;
        if (_inputCount == _blockSize)
        {
            ComputeOutputBlock();
            _inputCount = 0;
            _outputRead = 0;
        }

        return output;
    }

    public void Reset()
    {
        Array.Clear(_previousBlock);
        Array.Clear(_inputBlock);
        Array.Clear(_outputBlock);
        foreach (var spectrum in _inputSpectra)
            Array.Clear(spectrum);
        Array.Clear(_work);
        Array.Clear(_sum);
        _inputCount = 0;
        _outputRead = 0;
        _spectrumHead = -1;
    }

    private void ComputeOutputBlock()
    {
        _spectrumHead = (_spectrumHead + 1) % _partitionCount;

        Array.Clear(_work);
        for (var i = 0; i < _blockSize; i++)
        {
            _work[i] = new Complex(_previousBlock[i], 0);
            _work[i + _blockSize] = new Complex(_inputBlock[i], 0);
        }
        Transform(_work, inverse: false);
        Array.Copy(_work, _inputSpectra[_spectrumHead], _fftSize);

        Array.Clear(_sum);
        for (var partition = 0; partition < _partitionCount; partition++)
        {
            var inputIndex = _spectrumHead - partition;
            if (inputIndex < 0)
                inputIndex += _partitionCount;

            var h = _impulseSpectra[partition];
            var x = _inputSpectra[inputIndex];
            for (var bin = 0; bin < _fftSize; bin++)
                _sum[bin] += h[bin] * x[bin];
        }

        Transform(_sum, inverse: true);
        for (var i = 0; i < _blockSize; i++)
            _outputBlock[i] = (float)_sum[i + _blockSize].Real;

        Array.Copy(_inputBlock, _previousBlock, _blockSize);
    }

    private static void Transform(Complex[] values, bool inverse)
    {
        var length = values.Length;
        for (int i = 1, j = 0; i < length; i++)
        {
            var bit = length >> 1;
            for (; (j & bit) != 0; bit >>= 1)
                j ^= bit;
            j ^= bit;
            if (i < j)
                (values[i], values[j]) = (values[j], values[i]);
        }

        for (var size = 2; size <= length; size <<= 1)
        {
            var angle = (inverse ? 2.0 : -2.0) * Math.PI / size;
            var root = new Complex(Math.Cos(angle), Math.Sin(angle));
            var half = size >> 1;
            for (var start = 0; start < length; start += size)
            {
                var twiddle = Complex.One;
                for (var offset = 0; offset < half; offset++)
                {
                    var even = values[start + offset];
                    var odd = values[start + offset + half] * twiddle;
                    values[start + offset] = even + odd;
                    values[start + offset + half] = even - odd;
                    twiddle *= root;
                }
            }
        }

        if (inverse)
        {
            var scale = 1.0 / length;
            for (var i = 0; i < length; i++)
                values[i] *= scale;
        }
    }
}
