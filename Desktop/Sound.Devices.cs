using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    internal sealed record SoundDevice(string Id, string Name);

    /// <summary>The speakers and microphones, the ones in use, and the volume of the microphone.</summary>
    internal sealed record SoundDevices(IReadOnlyList<SoundDevice> Outputs, string Output, IReadOnlyList<SoundDevice> Inputs, string Input, int InputPercent, bool InputMuted)
    {
        /// <summary>Records compare their lists by reference.</summary>
        internal bool SameAs(SoundDevices? other) => other != null && Outputs.SequenceEqual(other.Outputs) && Inputs.SequenceEqual(other.Inputs) && (Output, Input) == (other.Output, other.Input);
    }

    internal sealed partial class Sound
    {
        private const int Out = 0, In = 1, Connected = 1;   // eRender, eCapture, DEVICE_STATE_ACTIVE

        public void LookAtDevices(Action<SoundDevices> found) => Do(() =>
        {
            if (_all == null) return;
            int percent = 0;
            bool muted = false;
            if (Input() is { } input && input.GetMasterVolumeLevelScalar(out float level) == 0 && input.GetMute(out muted) == 0) percent = (int)Math.Round(level * 100);
            found(new SoundDevices(Devices(Out), InUse(Out), Devices(In), InUse(In), percent, muted));
        });

        public void Use(string device, Action<bool> done) => Do(() =>
        {
            bool taken = false;
            try
            {
                var policy = (IPolicyConfig)new PolicyConfig();
                // For everything, for music, and for calls.
                taken = new[] { 0, 1, 2 }.All(role => policy.SetDefaultEndpoint(device, role) == 0);
            }
            catch (Exception error) when (error is COMException or InvalidCastException) { /* a Windows without it */ }
            done(taken);
        });

        public void SetInput(int percent) => Do(() =>
        {
            var ours = Guid.Empty;
            if (Input() is not { } input) return;
            input.SetMasterVolumeLevelScalar(percent / 100f, ref ours);
            input.SetMute(false, ref ours);
        });

        public void MuteInput(bool muted) => Do(() =>
        {
            var ours = Guid.Empty;
            Input()?.SetMute(muted, ref ours);
        });

        private IAudioEndpointVolume? Input()
        {
            if (_all == null || _all.GetDefaultAudioEndpoint(In, 1, out var device) != 0) return null;
            var volume = typeof(IAudioEndpointVolume).GUID;
            return device.Activate(ref volume, 23, IntPtr.Zero, out object endpoint) == 0 ? (IAudioEndpointVolume)endpoint : null;
        }

        private string InUse(int flow) => _all!.GetDefaultAudioEndpoint(flow, 1, out var device) == 0 && device.GetId(out string id) == 0 ? id : "";

        private IReadOnlyList<SoundDevice> Devices(int flow)
        {
            var found = new List<SoundDevice>();
            if (_all!.EnumAudioEndpoints(flow, Connected, out var all) != 0 || all.GetCount(out int count) != 0) return found;
            for (int i = 0; i < count; i++)
            {
                if (all.Item(i, out var device) != 0 || device.GetId(out string id) != 0) continue;
                try { found.Add(new SoundDevice(id, NameOf(device))); }
                catch (COMException) { /* unplugged while it was being read */ }
            }
            return [.. found.OrderBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int Item(int index, out IMMDevice device);
        }

        // Microsoft has no public call to change the device. This is the one its own Sound panel uses, unchanged since
        // Windows 7. The members before the one called here stand in for their places.
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
        private class PolicyConfig { }

        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat();
            [PreserveSig] int GetDeviceFormat();
            [PreserveSig] int ResetDeviceFormat();
            [PreserveSig] int SetDeviceFormat();
            [PreserveSig] int GetProcessingPeriod();
            [PreserveSig] int SetProcessingPeriod();
            [PreserveSig] int GetShareMode();
            [PreserveSig] int SetShareMode();
            [PreserveSig] int GetPropertyValue();
            [PreserveSig] int SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string device, int role);
        }
    }
}
