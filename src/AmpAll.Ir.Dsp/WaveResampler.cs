namespace AmpAll.Ir.Dsp;

/// <summary>
/// Offline windowed-sinc sample-rate converter for mono/stereo IR assets.
/// Run during IR loading, never from the real-time audio callback.
/// </summary>
public static class WaveResampler
{
    public const int DefaultRadius = 24;
    public const int MaximumRadius = 64;
    public const int MaximumOutputFrames = PartitionedFftConvolver.MaximumImpulseTaps;

    public static WaveAudioData Resample(WaveAudioData source, int targetSampleRate, int radius = DefaultRadius)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.SampleRate is < 8_000 or > 384_000)
            throw new ArgumentOutOfRangeException(nameof(source), "Source sample rate is outside the supported range.");
        if (targetSampleRate is < 8_000 or > 384_000)
            throw new ArgumentOutOfRangeException(nameof(targetSampleRate), "Target sample rate must be between 8 kHz and 384 kHz.");
        if (source.Channels is not (1 or 2) || source.Samples.Length == 0 ||
            source.Samples.Length % source.Channels != 0)
            throw new ArgumentException("Source audio must contain complete mono or stereo frames.", nameof(source));
        if (source.FrameCount > MaximumOutputFrames)
            throw new InvalidDataException("Source IR exceeds the configured frame limit.");
        if (radius is < 8 or > MaximumRadius)
            throw new ArgumentOutOfRangeException(nameof(radius), $"Sinc radius must be between 8 and {MaximumRadius}.");

        for (var i = 0; i < source.Samples.Length; i++)
            if (!float.IsFinite(source.Samples[i]))
                throw new ArgumentException("Source audio contains a non-finite sample.", nameof(source));

        if (source.SampleRate == targetSampleRate)
            return new WaveAudioData(source.SampleRate, source.Channels, source.Samples.ToArray());

        var outputFramesExact = Math.Ceiling(source.FrameCount * (double)targetSampleRate / source.SampleRate);
        if (outputFramesExact is < 1 or > MaximumOutputFrames)
            throw new InvalidDataException("Resampled IR exceeds the configured frame limit.");

        var outputFrames = (int)outputFramesExact;
        var output = new float[checked(outputFrames * source.Channels)];
        var sourcePerOutputFrame = source.SampleRate / (double)targetSampleRate;
        var cutoff = Math.Min(1.0, targetSampleRate / (double)source.SampleRate) * 0.95;

        for (var outputFrame = 0; outputFrame < outputFrames; outputFrame++)
        {
            var sourcePosition = outputFrame * sourcePerOutputFrame;
            var center = (int)Math.Floor(sourcePosition);
            var first = center - radius + 1;
            var last = center + radius;

            for (var channel = 0; channel < source.Channels; channel++)
            {
                double weightedSum = 0;
                double weightSum = 0;

                for (var sourceFrame = first; sourceFrame <= last; sourceFrame++)
                {
                    if ((uint)sourceFrame >= (uint)source.FrameCount)
                        continue;

                    var distance = sourcePosition - sourceFrame;
                    var normalizedDistance = distance / radius;
                    if (Math.Abs(normalizedDistance) >= 1.0)
                        continue;

                    var window = 0.5 * (1.0 + Math.Cos(Math.PI * normalizedDistance));
                    var argument = cutoff * distance;
                    var sinc = Math.Abs(argument) < 1e-12
                        ? 1.0
                        : Math.Sin(Math.PI * argument) / (Math.PI * argument);
                    var weight = cutoff * sinc * window;

                    weightedSum += source.Samples[sourceFrame * source.Channels + channel] * weight;
                    weightSum += weight;
                }

                output[outputFrame * source.Channels + channel] =
                    Math.Abs(weightSum) < 1e-12 ? 0f : (float)(weightedSum / weightSum);
            }
        }

        return new WaveAudioData(targetSampleRate, source.Channels, output);
    }
}
