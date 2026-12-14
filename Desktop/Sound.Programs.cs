using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>One program's own volume, a share of the device's. The name is empty for Windows' system sounds.</summary>
    internal sealed record ProgramSound(string Id, string Name, int Percent, bool Muted);

    /// <summary>The device's volume and each program's. The Sound page's tests put their own here.</summary>
    internal interface ISound
    {
        void Check();
        void Set(int percent);
        void Mute(bool muted);
        /// <summary>Asks which programs have sound. <paramref name="found"/> is called on the sound thread.</summary>
        void Look(Action<IReadOnlyList<ProgramSound>> found);
        void Set(string program, int percent);
        void Mute(string program, bool muted);
        /// <summary>Asks for the devices. <paramref name="found"/> is called on the sound thread.</summary>
        void LookAtDevices(Action<SoundDevices> found);
        /// <summary>Makes a device the one for sound in or out. <paramref name="done"/> is told whether Windows took it, on the sound thread.</summary>
        void Use(string device, Action<bool> done);
        void SetInput(int percent);
        void MuteInput(bool muted);
        void Stop();
    }

    internal sealed partial class Sound
    {
        private const string SystemSounds = "system";
        private const int Expired = 2;   // AudioSessionStateExpired

        private readonly Dictionary<int, TaskApp> _apps = [];

        public void Look(Action<IReadOnlyList<ProgramSound>> found) => Do(() => found(Programs()));

        public void Set(string program, int percent) => Change(program, volume =>
        {
            var ours = Guid.Empty;
            volume.SetMasterVolume(percent / 100f, ref ours);   // a program that just quit has nothing to set
            volume.SetMute(false, ref ours);
        });

        public void Mute(string program, bool muted) => Change(program, volume =>
        {
            var ours = Guid.Empty;
            volume.SetMute(muted, ref ours);
        });

        private void Change(string program, Action<ISimpleAudioVolume> change) => Do(() =>
        {
            foreach (var (id, _, volume) in Sessions())
                if (id == program) change(volume);
        });

        /// <summary>A program can have several sessions, which go by the first one's volume and change together.
        /// One that quits while it is read is left out, without taking the device for gone.</summary>
        private IReadOnlyList<ProgramSound> Programs()
        {
            var programs = new Dictionary<string, ProgramSound>();
            foreach (var (id, name, volume) in Sessions())
                if (!programs.ContainsKey(id) && volume.GetMasterVolume(out float level) == 0 && volume.GetMute(out bool muted) == 0)
                    programs[id] = new ProgramSound(id, name, (int)Math.Round(level * 100), muted);
            return [.. programs.Values.OrderBy(program => program.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        private List<(string Id, string Name, ISimpleAudioVolume Volume)> Sessions()
        {
            var sessions = new List<(string, string, ISimpleAudioVolume)>();
            if (_endpoint == null || _device == null) return sessions;
            var wanted = typeof(IAudioSessionManager2).GUID;
            Ask(_device.Activate(ref wanted, 23, IntPtr.Zero, out object manager));
            Ask(((IAudioSessionManager2)manager).GetSessionEnumerator(out var all));
            Ask(all.GetCount(out int count));
            var running = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                if (all.GetSession(i, out var session) != 0 || session.GetState(out int state) != 0 || state == Expired) continue;
                if (session.IsSystemSoundsSession() == 0) { sessions.Add((SystemSounds, "", (ISimpleAudioVolume)session)); continue; }
                if (session.GetProcessId(out int process) < 0) continue;
                running.Add(process);
                if (!_apps.TryGetValue(process, out var app)) _apps[process] = app = WindowApps.OfProcess(process);
                if (app.Known) sessions.Add((app.Id, app.Name, (ISimpleAudioVolume)session));
            }
            foreach (int gone in _apps.Keys.Except(running).ToList()) _apps.Remove(gone);   // Windows gives their numbers to new programs
            return sessions;
        }

        // The members called here, with the ones before them standing in for their places.
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig] int GetAudioSessionControl();
            [PreserveSig] int GetSimpleAudioVolume();
            [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        }

        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig] int GetCount(out int count);
            [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
        }

        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig] int GetState(out int state);
            [PreserveSig] int GetDisplayName();
            [PreserveSig] int SetDisplayName();
            [PreserveSig] int GetIconPath();
            [PreserveSig] int SetIconPath();
            [PreserveSig] int GetGroupingParam();
            [PreserveSig] int SetGroupingParam();
            [PreserveSig] int RegisterAudioSessionNotification();
            [PreserveSig] int UnregisterAudioSessionNotification();
            [PreserveSig] int GetSessionIdentifier();
            [PreserveSig] int GetSessionInstanceIdentifier();
            [PreserveSig] int GetProcessId(out int process);
            [PreserveSig] int IsSystemSoundsSession();
        }

        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig] int SetMasterVolume(float level, ref Guid source);
            [PreserveSig] int GetMasterVolume(out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool muted, ref Guid source);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool muted);
        }
    }
}
