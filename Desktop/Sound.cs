using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The volume of the device sound comes out of, read and set through Windows' Core Audio. Everything happens on a
    /// thread of its own, so an audio service that stops answering can't hold up the bar.
    /// </summary>
    internal sealed partial class Sound : ISound
    {
        private readonly BlockingCollection<Action> _work = [];
        private readonly Action<SoundState> _changed;
        private readonly DeviceWatch _devices;
        private readonly VolumeWatch _volume;
        private IMMDeviceEnumerator? _all;
        private IMMDevice? _device;
        private IAudioEndpointVolume? _endpoint;
        private string _name = "";

        /// <param name="changed">Called on the sound thread, the first time with how it is now.</param>
        internal Sound(Action<SoundState> changed)
        {
            _changed = changed;
            _devices = new DeviceWatch(() => Do(Attach));
            _volume = new VolumeWatch(() => Do(Tell));
            Do(Attach);
            var thread = new Thread(() =>
            {
                foreach (var job in _work.GetConsumingEnumerable())
                {
                    try { job(); }
                    catch (Exception error) when (error is COMException or InvalidCastException) { Lose(); }   // unplugged, or the service stopped
                }
            }) { IsBackground = true, Name = "Taskbar sound" };
            thread.SetApartmentState(ApartmentState.MTA);
            thread.Start();
        }

        /// <summary>Tells Windows to stop calling, and ends the thread. The bar's own runs as long as the bar does.</summary>
        public void Stop() => Do(() =>
        {
            try
            {
                _endpoint?.UnregisterControlChangeNotify(_volume);
                _all?.UnregisterEndpointNotificationCallback(_devices);
            }
            finally { _work.CompleteAdding(); }
        });

        private void Do(Action job)
        {
            try { _work.Add(job); }
            catch (InvalidOperationException) { /* stopped, with a last call from Windows on its way */ }
        }

        /// <summary>Looks again, for a device or service that came back without saying so.</summary>
        public void Check() => Do(() => { if (_endpoint == null) Attach(); });

        /// <summary>Sets the volume. Turning it up or down also ends a mute, as it does everywhere in Windows.</summary>
        public void Set(int percent) => Do(() =>
        {
            if (_endpoint == null) return;
            var ours = Guid.Empty;
            Ask(_endpoint.SetMasterVolumeLevelScalar(percent / 100f, ref ours));
            Ask(_endpoint.SetMute(false, ref ours));
        });

        public void Mute(bool muted) => Do(() =>
        {
            if (_endpoint == null) return;
            var ours = Guid.Empty;
            Ask(_endpoint.SetMute(muted, ref ours));
        });

        private void Attach()
        {
            if (_all == null)
            {
                _all = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                Ask(_all.RegisterEndpointNotificationCallback(_devices));
            }
            _endpoint?.UnregisterControlChangeNotify(_volume);
            _endpoint = null;
            if (_all.GetDefaultAudioEndpoint(0, 1, out var device) != 0) { Lose(); return; }   // what music plays on; none is an error
            var volume = typeof(IAudioEndpointVolume).GUID;
            Ask(device.Activate(ref volume, 23, IntPtr.Zero, out object endpoint));
            _name = NameOf(device);
            _device = device;
            _endpoint = (IAudioEndpointVolume)endpoint;
            Ask(_endpoint.RegisterControlChangeNotify(_volume));
            Tell();
        }

        private void Tell()
        {
            if (_endpoint == null) return;
            Ask(_endpoint.GetMasterVolumeLevelScalar(out float level));
            Ask(_endpoint.GetMute(out bool muted));
            _changed(new SoundState(_name, (int)Math.Round(level * 100), muted));
        }

        private void Lose()
        {
            _endpoint = null;
            _changed(SoundState.None);
        }

        private static void Ask(int result) => Marshal.ThrowExceptionForHR(result);

        private static string NameOf(IMMDevice device)
        {
            var friendlyName = new PropertyKey { Set = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
            Ask(device.OpenPropertyStore(0, out var properties));
            Ask(properties.GetValue(ref friendlyName, out var value));
            try { return value.Type == 31 && Marshal.PtrToStringUni(value.Text) is { Length: > 0 } name ? name : "?"; }
            finally { PropVariantClear(ref value); }
        }

        // Windows calls these two on threads of its own, where nothing may wait or be taken down.
        private sealed class DeviceWatch(Action changed) : IMMNotificationClient
        {
            public int OnDeviceStateChanged(string device, int state) => 0;
            public int OnDeviceAdded(string device) => 0;
            public int OnDeviceRemoved(string device) => 0;
            public int OnDefaultDeviceChanged(int flow, int role, string? device)
            {
                if (flow == 0 && role == 1) changed();
                return 0;
            }
            public int OnPropertyValueChanged(string device, PropertyKey key) => 0;
        }

        private sealed class VolumeWatch(Action changed) : IAudioEndpointVolumeCallback
        {
            public int OnNotify(IntPtr data)
            {
                changed();
                return 0;
            }
        }

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid wanted, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object made);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore properties);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetAt(int index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback client);
            [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback client);
            [PreserveSig] int GetChannelCount(out int channels);
            [PreserveSig] int SetMasterVolumeLevel(float decibels, ref Guid source);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid source);
            [PreserveSig] int GetMasterVolumeLevel(out float decibels);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(int channel, float decibels, ref Guid source);
            [PreserveSig] int SetChannelVolumeLevelScalar(int channel, float level, ref Guid source);
            [PreserveSig] int GetChannelVolumeLevel(int channel, out float decibels);
            [PreserveSig] int GetChannelVolumeLevelScalar(int channel, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid source);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }

        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioEndpointVolumeCallback
        {
            [PreserveSig] int OnNotify(IntPtr data);
        }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMNotificationClient
        {
            [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string device, int state);
            [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string device);
            [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string device);
            [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? device);
            [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string device, PropertyKey key);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            internal Guid Set;
            internal int Id;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropVariant
        {
            internal ushort Type, Reserved1, Reserved2, Reserved3;
            internal IntPtr Text, Rest;
        }

        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    }
}
