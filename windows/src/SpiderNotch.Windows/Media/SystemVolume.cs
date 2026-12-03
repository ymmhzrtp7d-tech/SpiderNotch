// SystemVolume.cs
// The volume slider in Now Playing: the speakers' volume, through Windows'
// own audio API (Core Audio), the same one the volume flyout uses.

using System.Runtime.InteropServices;
using SpiderNotch.Core;

namespace SpiderNotch.Windows.Media;

internal static class SystemVolume
{
    /// <summary>The volume of the default speakers, 0…1 (null if there are none).</summary>
    public static double? Level
    {
        get
        {
            try
            {
                var endpoint = Endpoint();
                if (endpoint == null) return null;
                Marshal.ThrowExceptionForHR(endpoint.GetMasterVolumeLevelScalar(out var level));
                Marshal.ReleaseComObject(endpoint);
                return level;
            }
            catch
            {
                return null;
            }
        }
        set
        {
            if (value is not { } level) return;
            try
            {
                var endpoint = Endpoint();
                if (endpoint == null) return;
                var context = Guid.Empty;
                endpoint.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), ref context);
                if (level > 0) endpoint.SetMute(false, ref context);
                Marshal.ReleaseComObject(endpoint);
            }
            catch (Exception error)
            {
                Log.Write($"Couldn't change the volume: {error.Message}");
            }
        }
    }

    public static bool IsMuted
    {
        get
        {
            try
            {
                var endpoint = Endpoint();
                if (endpoint == null) return false;
                endpoint.GetMute(out var muted);
                Marshal.ReleaseComObject(endpoint);
                return muted;
            }
            catch
            {
                return false;
            }
        }
    }

    private static IAudioEndpointVolume? Endpoint()
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        try
        {
            if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device) != 0 || device == null) return null;
            var iid = typeof(IAudioEndpointVolume).GUID;
            var result = device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out var endpoint);
            Marshal.ReleaseComObject(device);
            return result == 0 ? endpoint as IAudioEndpointVolume : null;
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator
    {
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig]
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice? device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object? endpoint);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr notify);
        int UnregisterControlChangeNotify(IntPtr notify);
        int GetChannelCount(out uint count);
        int SetMasterVolumeLevel(float level, ref Guid context);
        [PreserveSig]
        int SetMasterVolumeLevelScalar(float level, ref Guid context);
        int GetMasterVolumeLevel(out float level);
        [PreserveSig]
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float level, ref Guid context);
        int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        int GetChannelVolumeLevel(uint channel, out float level);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig]
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig]
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
