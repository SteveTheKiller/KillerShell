using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>A paired device as the Bluetooth card shows it.</summary>
    /// <param name="Sounds">Sound can come out of it, which is also what lets Windows connect it from here.</param>
    /// <param name="Output">Its sound device while it is connected, or nothing.</param>
    /// <param name="Playing">Sound comes out of it now.</param>
    internal sealed record TrayDevice(string Id, string Name, Guid Container, bool Connected, bool Sounds, string Output, bool Playing)
    {
        /// <summary>One for each device. A device with both kinds of Bluetooth is paired twice, and belongs to one container.</summary>
        internal static IReadOnlyList<TrayDevice> Of(IEnumerable<BluetoothDevice> paired, IReadOnlyList<BluetoothSound> sounds, string output)
        {
            var all = paired.Where(device => device.Paired).GroupBy(device => device.Container == Guid.Empty ? device.Id : device.Container.ToString()).ToList();
            return [.. all.Select(same =>
                {
                    var (container, name) = (same.First().Container, same.First().Name);
                    var its = container == Guid.Empty ? [] : sounds.Where(sound => sound.Container == container).OrderBy(sound => sound.Calls).ToList();
                    string plays = its.FirstOrDefault(sound => sound.Active)?.Id ?? "";
                    // Two of the same model are told apart by the names they have in Windows' sound settings.
                    if (its.Count > 0 && its[0].Name.Length > 0 && all.Count(other => other.First().Name == name) > 1) name = its[0].Name;
                    // Windows also calls headphones connected that are only in reach, with no sound going to them.
                    return new TrayDevice(same.Key, name, container, its.Count > 0 ? plays.Length > 0 : same.Any(device => device.Connected),
                        its.Count > 0, plays, its.Any(sound => sound.Active && sound.Id == output));
                })
                .OrderByDescending(device => device.Connected).ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)];
        }
    }

    /// <summary>The paired devices. The card's tests put their own here. Every answer comes on a thread of its own.</summary>
    internal interface ITrayBluetooth
    {
        void Look(Action<IReadOnlyList<TrayDevice>> found);
        /// <summary>Connects headphones or a speaker and moves the sound to it.</summary>
        void Connect(TrayDevice device, Action<bool> done);
        void Disconnect(TrayDevice device, Action<bool> done);
        /// <summary>Moves the sound to a device that is connected.</summary>
        void Play(TrayDevice device, Action<bool> done);
    }

    internal sealed class TrayBluetooth(Sound sound) : ITrayBluetooth
    {
        public void Look(Action<IReadOnlyList<TrayDevice>> found) => Task.Run(() =>
        {
            IReadOnlyList<BluetoothDevice> paired;
            try { paired = new WindowsBluetooth().Read(false).Devices; }
            catch (Exception error)   // as on the Bluetooth page, a service that throws is a refusal
            {
                App.WriteCrashLog("bluetooth card", error);
                paired = [];
            }
            sound.LookAtBluetooth((sounds, output) => found(TrayDevice.Of(paired, sounds, output)));
        });

        public void Connect(TrayDevice device, Action<bool> done) => sound.Link(device.Container, true, taken =>
        {
            if (taken) Task.Run(() => Wait(device.Container, there: true, output =>
            {
                if (output == null) done(false);
                else sound.Use(output, done);
            }));
            else done(false);
        });

        public void Disconnect(TrayDevice device, Action<bool> done) => sound.Link(device.Container, false, taken =>
        {
            if (taken) Task.Run(() => Wait(device.Container, there: false, output => done(output != null)));
            else done(false);
        });

        public void Play(TrayDevice device, Action<bool> done) => sound.Use(device.Output, done);

        /// <summary>The driver only says it will try. The device is there once Windows can play on it, and gone once it can't.</summary>
        /// <param name="then">Gets the device to play on, nothing for one that is gone, and null when it never happened.</param>
        private async Task Wait(Guid container, bool there, Action<string?> then)
        {
            for (int i = 0; i < 24; i++)
            {
                await Task.Delay(500).ConfigureAwait(false);
                var looked = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                sound.LookAtBluetooth((sounds, _) => looked.SetResult(
                    sounds.Where(one => one.Container == container && one.Active).OrderBy(one => one.Calls).FirstOrDefault()?.Id ?? ""));
                string output = await looked.Task.ConfigureAwait(false);
                if (output.Length > 0 != there) continue;
                then(output);
                return;
            }
            then(null);
        }
    }
}
