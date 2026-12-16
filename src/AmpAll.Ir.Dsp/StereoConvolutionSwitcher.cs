using System.Threading;

namespace AmpAll.Ir.Dsp;

/// <summary>
/// Performs allocation-free transitions between convolution engines with matched latency.
/// New engines are constructed by the caller outside the audio callback, then warmed with
/// one block of live input before crossfading. A null engine represents delayed dry bypass.
/// </summary>
public sealed class StereoConvolutionSwitcher
{
    private sealed record SwapRequest(StereoPartitionedFftConvolver? Processor);

    private StereoPartitionedFftConvolver? _active;
    private StereoPartitionedFftConvolver? _transitionTarget;
    private SwapRequest? _pendingRequest;
    private readonly int _transitionFrames;
    private readonly int _dryDelayFrames;
    private readonly float[] _dryDelayLeft;
    private readonly float[] _dryDelayRight;
    private int _dryDelayPosition;
    private int _transitionPosition;
    private int _transitionWarmupRemaining;
    private volatile bool _isTransitioning;

    public StereoConvolutionSwitcher(
        StereoPartitionedFftConvolver? initialProcessor = null,
        int transitionFrames = 1_024,
        int dryDelayFrames = 256)
    {
        if (transitionFrames < 1)
            throw new ArgumentOutOfRangeException(nameof(transitionFrames));
        if (dryDelayFrames < 1)
            throw new ArgumentOutOfRangeException(nameof(dryDelayFrames));
        if (initialProcessor is not null && initialProcessor.BlockSize != dryDelayFrames)
            throw new ArgumentException("Initial processor block size must match the switcher's fixed latency.", nameof(initialProcessor));

        _active = initialProcessor;
        _transitionFrames = transitionFrames;
        _dryDelayFrames = dryDelayFrames;
        _dryDelayLeft = new float[dryDelayFrames];
        _dryDelayRight = new float[dryDelayFrames];
    }

    /// <summary>Fixed processing latency shared by convolution and dry bypass paths.</summary>
    public int LatencySamples => _dryDelayFrames;
    public bool IsTransitioning => _isTransitioning;

    /// <summary>
    /// Queues an already-prepared processor. Passing null requests dry bypass.
    /// The most recent request replaces any request not yet consumed by audio.
    /// </summary>
    public void RequestSwap(StereoPartitionedFftConvolver? processor)
    {
        if (processor is not null && processor.BlockSize != _dryDelayFrames)
            throw new ArgumentException("New processor block size must match the switcher's fixed latency.", nameof(processor));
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
            var left = interleavedInput[i];
            var right = interleavedInput[i + 1];

            var delayedLeft = _dryDelayLeft[_dryDelayPosition];
            var delayedRight = _dryDelayRight[_dryDelayPosition];
            _dryDelayLeft[_dryDelayPosition] = left;
            _dryDelayRight[_dryDelayPosition] = right;
            if (++_dryDelayPosition == _dryDelayFrames)
                _dryDelayPosition = 0;

            if (!_isTransitioning)
            {
                // Avoid an interlocked exchange on every audio frame when no IR swap is pending.
                // If a producer replaces the request between the read and CAS, leave the newer
                // request queued for the next frame rather than consuming or duplicating it.
                var pending = Volatile.Read(ref _pendingRequest);
                if (pending is not null &&
                    ReferenceEquals(Interlocked.CompareExchange(ref _pendingRequest, null, pending), pending) &&
                    !ReferenceEquals(pending.Processor, _active))
                {
                    _transitionTarget = pending.Processor;
                    _transitionPosition = 0;
                    _transitionWarmupRemaining = _transitionTarget is null ? 0 : _dryDelayFrames;
                    _isTransitioning = true;
                }
            }

            float oldLeft;
            float oldRight;
            if (_active is null)
            {
                oldLeft = delayedLeft;
                oldRight = delayedRight;
            }
            else
            {
                oldLeft = _active.ProcessSample(left, right, out oldRight);
            }

            if (!_isTransitioning)
            {
                interleavedOutput[i] = oldLeft;
                interleavedOutput[i + 1] = oldRight;
                continue;
            }

            float newLeft;
            float newRight;
            if (_transitionTarget is null)
            {
                newLeft = delayedLeft;
                newRight = delayedRight;
            }
            else
            {
                newLeft = _transitionTarget.ProcessSample(left, right, out newRight);
            }

            if (_transitionWarmupRemaining > 0)
            {
                _transitionWarmupRemaining--;
                interleavedOutput[i] = oldLeft;
                interleavedOutput[i + 1] = oldRight;
                continue;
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
                _transitionWarmupRemaining = 0;
                _isTransitioning = false;
            }
        }
    }
}
