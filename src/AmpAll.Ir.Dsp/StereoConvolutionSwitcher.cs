using System.Threading;

namespace AmpAll.Ir.Dsp;

/// <summary>
/// Performs allocation-free, sample-wise transitions between convolution engines.
/// New engines are constructed by the caller (outside the audio callback) and
/// published atomically. The audio thread owns all active/transition state.
/// A null engine represents dry bypass.
/// </summary>
public sealed class StereoConvolutionSwitcher
{
    private sealed record SwapRequest(StereoPartitionedFftConvolver? Processor);

    private StereoPartitionedFftConvolver? _active;
    private StereoPartitionedFftConvolver? _transitionTarget;
    private SwapRequest? _pendingRequest;
    private readonly int _transitionFrames;
    private int _transitionPosition;
    private bool _isTransitioning;

    public StereoConvolutionSwitcher(
        StereoPartitionedFftConvolver? initialProcessor = null,
        int transitionFrames = 1_024)
    {
        if (transitionFrames < 1)
            throw new ArgumentOutOfRangeException(nameof(transitionFrames));
        _active = initialProcessor;
        _transitionFrames = transitionFrames;
    }

    public int LatencySamples =>
        _active?.LatencySamples ?? (_isTransitioning ? _transitionTarget?.LatencySamples : 0) ?? 0;

    public bool IsTransitioning => _isTransitioning;

    /// <summary>
    /// Queues an already-prepared processor. Passing null requests dry bypass.
    /// The most recent request replaces any request not yet consumed by audio.
    /// </summary>
    public void RequestSwap(StereoPartitionedFftConvolver? processor)
    {
        Interlocked.Exchange(ref _pendingRequest, new SwapRequest(processor));
    }

    public void Process(ReadOnlySpan<float> interleavedInput, Span<float> interleavedOutput)
    {
        if ((interleavedInput.Length & 1) != 0)
            throw new ArgumentException("Stereo input must contain complete interleaved frames.", nameof(interleavedInput));
        if (interleavedOutput.Length != interleavedInput.Length)
            throw new ArgumentException("Input and output spans must have the same length.", nameof(interleavedOutput));

        for (var i = 0; i < interleavedInput.Length; i += 2)
        {
            if (!_isTransitioning)
            {
                var request = Interlocked.Exchange(ref _pendingRequest, null);
                if (request is not null && !ReferenceEquals(request.Processor, _active))
                {
                    _transitionTarget = request.Processor;
                    _transitionPosition = 0;
                    _isTransitioning = true;
                }
            }

            var left = interleavedInput[i];
            var right = interleavedInput[i + 1];

            if (!_isTransitioning)
            {
                if (_active is null)
                {
                    interleavedOutput[i] = left;
                    interleavedOutput[i + 1] = right;
                }
                else
                {
                    interleavedOutput[i] = _active.ProcessSample(left, right, out var processedRight);
                    interleavedOutput[i + 1] = processedRight;
                }
                continue;
            }

            float oldLeft;
            float oldRight;
            if (_active is null)
            {
                oldLeft = left;
                oldRight = right;
            }
            else
            {
                oldLeft = _active.ProcessSample(left, right, out oldRight);
            }

            float newLeft;
            float newRight;
            if (_transitionTarget is null)
            {
                newLeft = left;
                newRight = right;
            }
            else
            {
                newLeft = _transitionTarget.ProcessSample(left, right, out newRight);
            }

            var blend = Math.Min(1f, (float)(++_transitionPosition) / _transitionFrames);
            var inverse = 1f - blend;
            interleavedOutput[i] = oldLeft * inverse + newLeft * blend;
            interleavedOutput[i + 1] = oldRight * inverse + newRight * blend;

            if (_transitionPosition >= _transitionFrames)
            {
                _active = _transitionTarget;
                _transitionTarget = null;
                _transitionPosition = 0;
                _isTransitioning = false;
            }
        }
    }
}
