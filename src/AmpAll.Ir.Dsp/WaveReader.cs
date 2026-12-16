using System.Buffers.Binary;

namespace AmpAll.Ir.Dsp;

public sealed record WaveAudioData(int SampleRate, int Channels, float[] Samples)
{
    public int FrameCount => Samples.Length / Channels;
}

/// <summary>Strict reader for RIFF/WAVE PCM 16/24/32-bit and IEEE-float 32-bit files.</summary>
public static class WaveReader
{
    public const int DefaultMaximumDataBytes = 64 * 1024 * 1024;

    public static WaveAudioData Read(ReadOnlySpan<byte> file, int maximumDataBytes = DefaultMaximumDataBytes)
    {
        if (maximumDataBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(maximumDataBytes));

        if (file.Length < 12 || !FourCc(file, 0, "RIFF") || !FourCc(file, 8, "WAVE"))
            throw new InvalidDataException("Not a RIFF/WAVE file.");

        var riffSize = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(4, 4));
        if (riffSize < 4 || riffSize > file.Length - 8)
            throw new InvalidDataException("RIFF size is invalid or truncated.");

        var riffEnd = checked(8 + (int)riffSize);
        ushort formatTag = 0;
        ushort channels = 0;
        uint sampleRate = 0;
        ushort blockAlign = 0;
        ushort bitsPerSample = 0;
        var hasFormat = false;
        var hasData = false;
        ReadOnlySpan<byte> audioData = default;

        var offset = 12;
        while (offset < riffEnd)
        {
            if (riffEnd - offset < 8)
                throw new InvalidDataException("Truncated WAV chunk header.");

            var chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(file.Slice(offset + 4, 4));
            var chunkStart = offset + 8;
            if (chunkSize > int.MaxValue || chunkSize > riffEnd - chunkStart)
                throw new InvalidDataException("WAV chunk exceeds the RIFF boundary.");

            var size = (int)chunkSize;
            var chunk = file.Slice(chunkStart, size);

            if (FourCc(file, offset, "fmt "))
            {
                if (hasFormat || size < 16)
                    throw new InvalidDataException("WAV format chunk is duplicated or too short.");

                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(chunk[..2]);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(2, 2));
                sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(4, 4));
                var byteRate = BinaryPrimitives.ReadUInt32LittleEndian(chunk.Slice(8, 4));
                blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(12, 2));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(chunk.Slice(14, 2));

                if (channels is < 1 or > 2 || sampleRate is < 8_000 or > 384_000)
                    throw new InvalidDataException("Unsupported WAV channel count or sample rate.");

                var bytesPerSample = (bitsPerSample + 7) / 8;
                if (bytesPerSample == 0 || blockAlign != channels * bytesPerSample)
                    throw new InvalidDataException("WAV block alignment is inconsistent.");

                var expectedByteRate = (ulong)sampleRate * blockAlign;
                if (byteRate != expectedByteRate)
                    throw new InvalidDataException("WAV byte rate is inconsistent.");

                if (formatTag == 1 && bitsPerSample is not (16 or 24 or 32))
                    throw new InvalidDataException("PCM WAV must use 16, 24, or 32 bits per sample.");
                if (formatTag == 3 && bitsPerSample != 32)
                    throw new InvalidDataException("IEEE-float WAV must use 32 bits per sample.");
                if (formatTag is not (1 or 3))
                    throw new InvalidDataException("Only PCM and IEEE-float WAV formats are supported.");

                hasFormat = true;
            }
            else if (FourCc(file, offset, "data"))
            {
                if (hasData)
                    throw new InvalidDataException("Multiple data chunks are not supported.");
                if (size > maximumDataBytes)
                    throw new InvalidDataException("WAV audio data exceeds the configured size limit.");

                audioData = chunk;
                hasData = true;
            }

            var paddedSize = (long)size + (size & 1);
            if (paddedSize > riffEnd - chunkStart)
                throw new InvalidDataException("WAV chunk padding exceeds the RIFF boundary.");
            offset = checked(chunkStart + (int)paddedSize);
        }

        if (!hasFormat || !hasData || audioData.IsEmpty)
            throw new InvalidDataException("WAV must contain non-empty fmt and data chunks.");
        if (audioData.Length % blockAlign != 0)
            throw new InvalidDataException("WAV data ends in a partial audio frame.");

        var sampleCount = audioData.Length / (bitsPerSample / 8);
        var samples = new float[sampleCount];
        var bytesPerSampleCount = bitsPerSample / 8;

        for (var i = 0; i < sampleCount; i++)
        {
            var sampleBytes = audioData.Slice(i * bytesPerSampleCount, bytesPerSampleCount);
            float value;

            if (formatTag == 3)
            {
                var bits = BinaryPrimitives.ReadInt32LittleEndian(sampleBytes);
                value = BitConverter.Int32BitsToSingle(bits);
                if (!float.IsFinite(value))
                    throw new InvalidDataException("WAV contains a non-finite floating-point sample.");
            }
            else
            {
                value = bitsPerSample switch
                {
                    16 => BinaryPrimitives.ReadInt16LittleEndian(sampleBytes) / 32768f,
                    24 => ReadInt24(sampleBytes) / 8388608f,
                    32 => BinaryPrimitives.ReadInt32LittleEndian(sampleBytes) / 2147483648f,
                    _ => throw new InvalidDataException("Unsupported PCM bit depth.")
                };
            }

            samples[i] = value;
        }

        return new WaveAudioData((int)sampleRate, channels, samples);
    }

    private static int ReadInt24(ReadOnlySpan<byte> bytes)
    {
        var value = bytes[0] | (bytes[1] << 8) | (bytes[2] << 16);
        if ((value & 0x0080_0000) != 0)
            value |= unchecked((int)0xFF00_0000);
        return value;
    }

    private static bool FourCc(ReadOnlySpan<byte> bytes, int offset, string value) =>
        bytes.Length >= offset + 4 &&
        bytes[offset] == (byte)value[0] &&
        bytes[offset + 1] == (byte)value[1] &&
        bytes[offset + 2] == (byte)value[2] &&
        bytes[offset + 3] == (byte)value[3];
}
