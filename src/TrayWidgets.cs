// Tray-like widgets: hidden tray icons, volume and battery. Windows has no way for another
// program to host the taskbar's own tray icons, so the first one opens Windows' own flyout.
using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace TangDock
{
    static class Volume
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        class DeviceEnumeratorClass { }

        // Only the methods up to the ones used are declared; their order must match COM.
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceEnumerator
        {
            int EnumAudioEndpoints(int flow, int state, out IntPtr devices);
            int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDevice
        {
            int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IEndpointVolume
        {
            int RegisterControlChangeNotify(IntPtr notify);
            int UnregisterControlChangeNotify(IntPtr notify);
            int GetChannelCount(out int count);
            int SetMasterVolumeLevel(float level, IntPtr context);
            int SetMasterVolumeLevelScalar(float level, IntPtr context);
            int GetMasterVolumeLevel(out float level);
            int GetMasterVolumeLevelScalar(out float level);
            int SetChannelVolumeLevel(int channel, float level, IntPtr context);
            int SetChannelVolumeLevelScalar(int channel, float level, IntPtr context);
            int GetChannelVolumeLevel(int channel, out float level);
            int GetChannelVolumeLevelScalar(int channel, out float level);
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, IntPtr context);
            int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }

        public static bool Read(out int percent, out bool mute)
        {
            percent = 0;
            mute = false;
            try
            {
                IDevice device;
                if (((IDeviceEnumerator)new DeviceEnumeratorClass()).GetDefaultAudioEndpoint(0, 1, out device) != 0) return false;
                Guid iid = typeof(IEndpointVolume).GUID;
                object o;
                if (device.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return false;
                IEndpointVolume v = (IEndpointVolume)o;
                float level;
                if (v.GetMasterVolumeLevelScalar(out level) != 0 || v.GetMute(out mute) != 0) return false;
                percent = (int)Math.Round(level * 100);
                return true;
            }
            catch (Exception) { return false; }
        }
    }

    public partial class DockWindow
    {
        static void Tap(byte key)
        {
            keybd_event(key, 0, 0, UIntPtr.Zero);
            keybd_event(key, 0, 2, UIntPtr.Zero);
        }

        // Win+B focuses the "show hidden icons" arrow, Enter opens it.
        static void OpenHiddenTray()
        {
            keybd_event(0x5B, 0, 0, UIntPtr.Zero);
            Tap(0x42);
            keybd_event(0x5B, 0, 2, UIntPtr.Zero);
            DispatcherTimer later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            later.Tick += delegate { later.Stop(); Tap(0x0D); };
            later.Start();
        }
    }
}
