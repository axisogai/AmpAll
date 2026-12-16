using System.Buffers.Binary;
using System.Runtime.Versioning;
using System.Threading;
using AmpAll.Ir.Dsp;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AmpAll.Ir.Audio.Windows;

/// <summary>
/// Explicit-device WASAPI full-duplex host. It starts muted, never resolves a default endpoint,
/// and performs no device or hardware operation until Start is called by the application.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WasapiAudioHost : IAsyncDisposable
{
    private readonly string _captureDeviceId;
    private readonly string _renderDeviceId;
    private readonly int _sampleRate;
    private readonly int _bufferMilliseconds;
    private readonly int _processorBlockSize;
    private readonly StereoFloatFrameRingBuffer _ringBuffer;
    private readonly StereoConvolutionSwitcher _processor;
    private MMDeviceEnumerator? _enumerator;
    private MMDevice? _captureDevice;
    private MMDevice? _renderDevice;
    private WasapiRecorder? _recorder;
    private WasapiPlayer? _player;
    private StereoFloatWaveProvider? _provider;
    private int _muted = 1;
    private int _outputGainBits = BitConverter.SingleToInt32Bits(0.5f);
    private int _started;
    private int _disposed;
    private long _invalidCapturePackets;
    private readonly WasapiCaptureDiagnostics _captureDiagnostics = new();
    private int _inputPeakBits;
    private string? _shutdownError;

    public WasapiAudioHost(
        string captureDeviceId,
        string renderDeviceId,
        int sampleRate = 48_000,
        int bufferMilliseconds = 40,
        int ringBufferFrames = 4_096,
        WaveAudioData? impulseResponse = null,
        int fftBlockSize = 256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(captureDeviceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(renderDeviceId);
        if (sampleRate is < 8_000 or > 384_000)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (bufferMilliseconds is < 10 or > 500)
            throw new ArgumentOutOfRangeException(nameof(bufferMilliseconds));
        if (fftBlockSize is < 32 or > 2_048 || (fftBlockSize & (fftBlockSize - 1)) != 0)
            throw new ArgumentOutOfRangeException(nameof(fftBlockSize), "FFT block size must be a power of two between 32 and 2048.");

        _captureDeviceId = captureDeviceId;
        _renderDeviceId = renderDeviceId;
        _sampleRate = sampleRate;
        _bufferMilliseconds = bufferMilliseconds;
        _processorBlockSize = fftBlockSize;
        _ringBuffer = new StereoFloatFrameRingBuffer(ringBufferFrames);

        StereoPartitionedFftConvolver? preparedProcessor = null;
        if (impulseResponse is not null)
        {
            var preparedIr = impulseResponse.SampleRate == sampleRate
                ? impulseResponse
                : WaveResampler.Resample(impulseResponse, sampleRate);
            preparedProcessor = new StereoPartitionedFftConvolver(preparedIr, fftBlockSize);
        }

        _processor = new StereoConvolutionSwitcher(preparedProcessor, checked(fftBlockSize * 4), fftBlockSize);
    }

    public bool IsStarted => Volatile.Read(ref _started) != 0;
    public bool IsMuted => Volatile.Read(ref _muted) != 0;
    public int DspLatencySamples => _processor.LatencySamples;
    public bool IsIrTransitioning => _processor.IsTransitioning;
    public double DspLatencyMilliseconds => DspLatencySamples * 1000.0 / _sampleRate;
    /// <summary>Current WASAPI capture queue estimate from endpoint padding; excludes hidden driver and ADC latency.</summary>
    public double CaptureEndpointQueueLatencyMilliseconds => _recorder?.CurrentLatency.TotalMilliseconds ?? 0.0;
    /// <summary>Current WASAPI render queue estimate from endpoint padding; excludes hidden driver and DAC latency.</summary>
    public double RenderEndpointQueueLatencyMilliseconds => _player?.CurrentLatency.TotalMilliseconds ?? 0.0;
    /// <summary>Current application ring-buffer occupancy expressed as time at the configured sample rate.</summary>
    public double RingBufferQueueLatencyMilliseconds => _ringBuffer.AvailableFrames * 1000.0 / _sampleRate;
    /// <summary>Estimated software-path queue plus DSP latency; not end-to-end acoustic or hardware latency.</summary>
    public double EstimatedSoftwarePathLatencyMilliseconds =>
        CaptureEndpointQueueLatencyMilliseconds + RingBufferQueueLatencyMilliseconds +
        DspLatencyMilliseconds + RenderEndpointQueueLatencyMilliseconds;
    /// <summary>Capture frames rejected because the input ring buffer was full; this is not a device xrun counter.</summary>
    public long DroppedCaptureFrames => _ringBuffer.DroppedFrames;

    /// <summary>Render frames filled with silence because the input ring buffer lacked data; this is not a WASAPI driver xrun counter.</summary>
    public long RenderUnderrunFrames => _ringBuffer.UnderrunFrames;
    public long InvalidCapturePackets => Interlocked.Read(ref _invalidCapturePackets);
    /// <summary>Capture packets marked by WASAPI as containing a data discontinuity; this is a packet count, not a lost-frame count.</summary>
    public long CaptureDiscontinuityPackets => _captureDiagnostics.DataDiscontinuityPackets;
    /// <summary>Capture packets marked by WASAPI with a timestamp error; this is a packet count, not a measured latency.</summary>
    public long CaptureTimestampErrorPackets => _captureDiagnostics.TimestampErrorPackets;
    public int BufferedFrames => _ringBuffer.AvailableFrames;
    public float InputPeak => BitConverter.Int32BitsToSingle(Volatile.Read(ref _inputPeakBits));
    public float OutputPeak => _provider?.OutputPeak ?? 0f;
    public string? ShutdownError => Volatile.Read(ref _shutdownError);

    /// <summary>Raised when capture or playback stops unexpectedly because the WASAPI backend reports an error.</summary>
    public event Action<string>? AudioFaulted;

    /// <summary>Explicitly enable or disable output. The initial state is always muted.</summary>
    public void SetMuted(bool muted)
    {
        Volatile.Write(ref _muted, muted ? 1 : 0);
        _provider?.SetMuted(muted);
    }

    /// <summary>
    /// Prepares an IR outside the audio callback and queues a gradual transition.
    /// Passing null transitions to dry bypass without stopping the audio stream.
    /// </summary>
    public void SetImpulseResponse(WaveAudioData? impulseResponse)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        StereoPartitionedFftConvolver? preparedProcessor = null;
        if (impulseResponse is not null)
        {
            var preparedIr = impulseResponse.SampleRate == _sampleRate
                ? impulseResponse
                : WaveResampler.Resample(impulseResponse, _sampleRate);
            preparedProcessor = new StereoPartitionedFftConvolver(preparedIr, _processorBlockSize);
        }

        _processor.RequestSwap(preparedProcessor);
    }

    /// <summary>Sets a linear output gain from 0 to 1; a -6 dB default and a -0.18 dB ceiling protect output headroom.</summary>
    public void SetOutputGain(float gain)
    {
        if (!float.IsFinite(gain) || gain is < 0f or > 1f)
            throw new ArgumentOutOfRangeException(nameof(gain), "Output gain must be finite and between 0 and 1.");
        _provider?.SetOutputGain(gain);
        Volatile.Write(ref _outputGainBits, BitConverter.SingleToInt32Bits(gain));
    }

    /// <summary>
    /// Opens only the two explicitly supplied endpoint IDs and starts shared-mode capture/render.
    /// It does not send Line 6 control commands or access preset memory.
    /// </summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        if (Interlocked.CompareExchange(ref _started, 1, 0) != 0)
            throw new InvalidOperationException("Audio host is already started.");

        try
        {
            _enumerator = new MMDeviceEnumerator();
            _captureDevice = _enumerator.GetDevice(_captureDeviceId);
            _renderDevice = _enumerator.GetDevice(_renderDeviceId);

            var format = WaveFormat.CreateIeeeFloatWaveFormat(_sampleRate, 2);
            _recorder = new WasapiRecorderBuilder()
                .WithDevice(_captureDevice)
                .WithSharedMode()
                .WithEventSync()
                .WithBufferLength(_bufferMilliseconds)
                .WithFormat(format)
                .WithMmcssThreadPriority("Pro Audio")
                .Build();

            _player = new WasapiPlayerBuilder()
                .WithDevice(_renderDevice)
                .WithSharedMode()
                .WithEventSync()
                .WithLatency(_bufferMilliseconds)
                .WithMmcssThreadPriority("Pro Audio")
                .Build();

            _provider = new StereoFloatWaveProvider(_ringBuffer, _sampleRate, _processor);
            _provider.SetMuted(IsMuted);
            _provider.SetOutputGain(BitConverter.Int32BitsToSingle(Volatile.Read(ref _outputGainBits)));
            _player.Init(_provider);

            _recorder.DataAvailable += OnCaptureData;
            _recorder.RecordingStopped += OnRecordingStopped;
            _player.PlaybackStopped += OnPlaybackStopped;
            _recorder.StartRecording();
            _player.Play();
        }
        catch
        {
            Interlocked.Exchange(ref _started, 0);
            DisposeAsync().AsTask().GetAwaiter().GetResult();
            throw;
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e) =>
        HandleUnexpectedStop("captura", e.Exception);

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e) =>
        HandleUnexpectedStop("reprodução", e.Exception);

    private void HandleUnexpectedStop(string streamName, Exception? exception)
    {
        // Stop handlers are detached before intentional disposal. Therefore any stop
        // notification received while the host is alive is unexpected, even when
        // the backend does not attach an exception to StoppedEventArgs.
        if (Volatile.Read(ref _disposed) != 0)
            return;

        SetMuted(true);
        var detail = exception is null
            ? "o backend não informou uma exceção"
            : exception.Message;
        AudioFaulted?.Invoke($"O fluxo de {streamName} WASAPI foi encerrado inesperadamente: {detail}.");
    }

    private void OnCaptureData(
        ReadOnlySpan<byte> buffer,
        AudioClientBufferFlags flags,
        long devicePosition,
        long qpcPosition)
    {
        _ = devicePosition;
        _ = qpcPosition;
        _captureDiagnostics.Record(flags);
        if ((buffer.Length & 7) != 0)
        {
            Interlocked.Increment(ref _invalidCapturePackets);
            return;
        }

        const int batchFrames = 512;
        Span<float> batch = stackalloc float[batchFrames * 2];
        var silent = (flags & AudioClientBufferFlags.Silent) != 0;
        var totalFrames = buffer.Length / 8;
        var peak = 0f;

        for (var firstFrame = 0; firstFrame < totalFrames; firstFrame += batchFrames)
        {
            var frames = Math.Min(batchFrames, totalFrames - firstFrame);
            var samples = batch[..(frames * 2)];

            if (silent)
            {
                samples.Clear();
            }
            else
            {
                for (var frame = 0; frame < frames; frame++)
                {
                    var offset = (firstFrame + frame) * 8;
                    var left = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(offset, 4)));
                    var right = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(buffer.Slice(offset + 4, 4)));
                    if (!float.IsFinite(left)) left = 0f;
                    if (!float.IsFinite(right)) right = 0f;

                    samples[frame * 2] = left;
                    samples[frame * 2 + 1] = right;
                    peak = Math.Max(peak, Math.Max(Math.Abs(left), Math.Abs(right)));
                }
            }

            _ringBuffer.Write(samples);
        }

        Volatile.Write(ref _inputPeakBits, BitConverter.SingleToInt32Bits(peak));
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        SetMuted(true);
        Exception? cleanupError = null;

        if (_recorder is not null)
        {
            _recorder.DataAvailable -= OnCaptureData;
            _recorder.RecordingStopped -= OnRecordingStopped;
            try { _recorder.StopRecording();} catch (Exception ex) { cleanupError ??= ex; }
            try { await _recorder.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { cleanupError ??= ex; }
            _recorder = null;
        }

        if (_player is not null)
        {
            _player.PlaybackStopped -= OnPlaybackStopped;
            try { _player.Stop(); } catch (Exception ex) { cleanupError ??= ex; }
            try { await _player.DisposeAsync().ConfigureAwait(false); }
            catch (Exception ex) { cleanupError ??= ex; }
            _player = null;
        }

        _provider = null;
        try { _captureDevice?.Dispose(); } catch (Exception ex) { cleanupError ??= ex; }
        _captureDevice = null;
        try { _renderDevice?.Dispose(); } catch (Exception ex) { cleanupError ??= ex; }
        _renderDevice = null;
        try { _enumerator?.Dispose(); } catch (Exception ex) { cleanupError ??= ex; }
        _enumerator = null;

        // Do not reset the SPSC buffer here: a backend that failed to stop may still
        // have a callback in flight. The buffer becomes collectible with this host.
        Volatile.Write(ref _started, 0);
        if (cleanupError is not null)
            Volatile.Write(ref _shutdownError, cleanupError.Message);
    }
}

/// <summary>
/// Thread-safe counters for WASAPI capture packet status flags. These count flagged packets;
/// they do not estimate the number of missing frames or end-to-end latency.
/// </summary>
public sealed class WasapiCaptureDiagnostics
{
    private long _dataDiscontinuityPackets;
    private long _timestampErrorPackets;

    public long DataDiscontinuityPackets => Interlocked.Read(ref _dataDiscontinuityPackets);
    public long TimestampErrorPackets => Interlocked.Read(ref _timestampErrorPackets);

    public void Record(AudioClientBufferFlags flags)
    {
        if ((flags & AudioClientBufferFlags.DataDiscontinuity) != 0)
            Interlocked.Increment(ref _dataDiscontinuityPackets);
        if ((flags & AudioClientBufferFlags.TimestampError) != 0)
            Interlocked.Increment(ref _timestampErrorPackets);
    }
}
