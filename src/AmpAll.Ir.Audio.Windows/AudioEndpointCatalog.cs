using System.Runtime.Versioning;
using NAudio.CoreAudioApi;

namespace AmpAll.Ir.Audio.Windows;

public enum AudioEndpointDirection
{
    Capture,
    Render
}

public sealed record AudioEndpointDescriptor(
    string Id,
    string FriendlyName,
    AudioEndpointDirection Direction);

/// <summary>
/// Enumerates active Windows audio endpoints. It never chooses or opens a default device.
/// The caller must explicitly select endpoint IDs before starting an audio stream.
/// </summary>
[SupportedOSPlatform("windows")]
public static class AudioEndpointCatalog
{
    public static IReadOnlyList<AudioEndpointDescriptor> EnumerateCaptureDevices() =>
        Enumerate(DataFlow.Capture, AudioEndpointDirection.Capture);

    public static IReadOnlyList<AudioEndpointDescriptor> EnumerateRenderDevices() =>
        Enumerate(DataFlow.Render, AudioEndpointDirection.Render);

    /// <summary>
    /// Checks whether a previously selected endpoint is still present and active.
    /// Returns false when Windows no longer exposes the endpoint; does not open an audio stream.
    /// </summary>
    public static bool IsEndpointActive(string endpointId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointId);
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(endpointId);
            return device.State == DeviceState.Active;
        }
        catch
        {
            return false;
        }
    }

    private static IReadOnlyList<AudioEndpointDescriptor> Enumerate(
        DataFlow dataFlow,
        AudioEndpointDirection direction)
    {
        using var enumerator = new MMDeviceEnumerator();
        using var devices = enumerator.EnumerateAudioEndPoints(dataFlow, DeviceState.Active);
        var result = new List<AudioEndpointDescriptor>(devices.Count);
        for (var i = 0; i < devices.Count; i++)
        {
            using var device = devices[i];
            result.Add(new AudioEndpointDescriptor(device.ID, device.FriendlyName, direction));
        }

        return result;
    }
}
