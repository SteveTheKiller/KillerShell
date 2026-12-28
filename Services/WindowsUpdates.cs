using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>An update Windows has for this PC. An optional one, such as a driver, waits to be asked for.</summary>
    internal sealed record PcUpdate(string Id, string Title, bool Optional, PcUpdateKind Kind = PcUpdateKind.Other);

    /// <summary>What an update is for. Other is another Microsoft product, such as Visual Studio.</summary>
    internal enum PcUpdateKind { Security, Driver, Windows, Other }

    /// <summary>How far one update is, in Windows' own percent. It is being downloaded first, and then installed.</summary>
    internal sealed record UpdateStep(string Id, bool Installing, int Percent);

    /// <summary>An update that was installed, or that failed to. <paramref name="Source"/> is the service it came from.</summary>
    internal sealed record PastUpdate(string Title, DateTime When, bool Worked, string Source);

    /// <param name="Managed">An organization decides where updates come from, or when.</param>
    /// <param name="Blocked">An organization has taken updating out of the user's hands.</param>
    internal sealed record WindowsUpdateState(DateTime? Checked, bool Restart, bool OtherProducts, bool Managed, bool Blocked, DateTime? PausedUntil, (int From, int To)? ActiveHours,
        IReadOnlyList<PastUpdate> History);

    /// <remarks>Closed with Settings, which gives back the administrator's rights it may have.</remarks>
    internal interface IUpdateStore : IDisposable
    {
        WindowsUpdateState Read();
        /// <summary>The updates there are, from Windows Update itself or from what this PC already knows. Null when Windows couldn't look.</summary>
        IReadOnlyList<PcUpdate>? Find(bool online);
        /// <param name="told">Hears how far it is, on a thread of its own, if Windows says so.</param>
        AdminAnswer Install(IReadOnlyList<string> ids, Action<UpdateStep> told);
        AdminAnswer SetOtherProducts(bool on);
    }

    /// <summary>
    /// Windows Update through the objects Windows documents for it. Looking needs no administrator. The first install asks for
    /// one, for as long as Settings is open (<see cref="UpdateRights"/>).
    /// Pausing and the active hours can only be read here: the documented way to set them is an organization's policy, which
    /// would leave the PC saying it is managed, so the page sends the user to Windows Settings for those two.
    /// </summary>
    internal sealed class WindowsUpdates : IUpdateStore
    {
        private const string Ours = "KillerShell", MicrosoftUpdate = "7971f918-a847-4430-9279-4a52d1efe18d", Store = "855e8a7c-ecb4-4ca3-b045-1dfa50104289";
        private const string Waiting = "IsInstalled=0 and IsHidden=0";

        private static dynamic Make(string name) => Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update." + name, true))!;

        private static dynamic Searcher()
        {
            dynamic session = Make("Session");
            session.ClientApplicationID = Ours;
            return session.CreateUpdateSearcher();
        }

        public WindowsUpdateState Read()
        {
            using var settings = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\WindowsUpdate\UX\Settings");
            using var policy = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate");
            using var automatic = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU");
            bool blocked = policy?.GetValue("SetDisableUXWUAccess") is 1;
            return new(Answer(LastCheck, null), Answer(() => (bool)Make("SystemInfo").RebootRequired, false), Answer(HasOtherProducts, false),
                blocked || policy?.GetValue("WUServer") is string || automatic?.GetValue("NoAutoUpdate") is 1, blocked,
                PausedUntil(settings?.GetValue("PauseUpdatesExpiryTime") as string, DateTime.Now),
                ActiveHours(name => settings?.GetValue(name)), Answer(Past, []));
        }

        /// <summary>What Windows Update says, or <paramref name="none"/>. Its service may be off, and each part fails on its own.</summary>
        private static T Answer<T>(Func<T> ask, T none)
        {
            try { return ask(); }
            catch (Exception error) when (error is ExternalException or SystemException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return none; }
        }

        /// <summary>The hours Windows goes by: the ones it worked out from when the PC is used while that is on, or the ones that were set.</summary>
        internal static (int From, int To)? ActiveHours(Func<string, object?> value)
            => value("SmartActiveHoursState") is 1 && value("SmartActiveHoursStart") is int first && value("SmartActiveHoursEnd") is int last ? (first, last)
                : value("ActiveHoursStart") is int from && value("ActiveHoursEnd") is int to ? (from, to) : null;

        private static DateTime? LastCheck() => Make("AutoUpdate").Results.LastSearchSuccessDate is DateTime when ? Local(when) : null;

        private static bool HasOtherProducts()
        {
            foreach (dynamic service in Make("ServiceManager").Services)
                if (string.Equals((string)service.ServiceID, MicrosoftUpdate, StringComparison.OrdinalIgnoreCase)) return (bool)service.IsRegisteredWithAU;
            return false;
        }

        /// <summary>When a pause ends, or nothing when there is none or it has run out.</summary>
        internal static DateTime? PausedUntil(string? stored, DateTime now)
            => DateTime.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var end) && end.ToLocalTime() > now ? end.ToLocalTime() : null;

        private static IReadOnlyList<PastUpdate> Past()
        {
            dynamic searcher = Searcher();
            int count = Math.Min((int)searcher.GetTotalHistoryCount(), 300);   // enough to get past the Store's and the daily ones
            if (count == 0) return [];
            var past = new List<PastUpdate>();
            foreach (dynamic one in searcher.QueryHistory(0, count))
                if ((int)one.Operation == 1 && one.Title is string { Length: > 0 } title)
                    past.Add(new(title, Local((DateTime)one.Date), (int)one.ResultCode is 2 or 3, one.ServiceID as string ?? ""));
            return [.. Worth(past).Take(20)];
        }

        /// <summary>The history without the Store's apps, and with only the newest of the virus definitions that come every day.</summary>
        internal static IEnumerable<PastUpdate> Worth(IEnumerable<PastUpdate> past)
        {
            bool definitions = false;
            foreach (var one in past)
            {
                if (string.Equals(one.Source, Store, StringComparison.OrdinalIgnoreCase)) continue;
                if (one.Title.Contains("KB2267602"))
                {
                    if (definitions) continue;
                    definitions = true;
                }
                yield return one;
            }
        }

        // Microsoft's numbers for these categories, which are the same on every PC and in every language.
        private static readonly HashSet<string> SecurityOnes = new(["0fa1201d-4330-4fa8-8ae9-b877473b6441", "e0789628-ce08-4437-be74-2495b842f43b"], StringComparer.OrdinalIgnoreCase);
        private const string Drivers = "ebfc1fc5-71a4-4f7b-9aca-3b9a503104a0", WindowsFamily = "6964aab4-c5b5-43bd-a17d-ffb4346a8e1d";

        /// <summary>What an update is for, by its categories and the ones those are part of. Its title says it only in one language.</summary>
        /// <param name="type">Windows' UpdateType: 2 is a driver.</param>
        internal static PcUpdateKind KindOf(int type, IEnumerable<string> categories)
        {
            var all = new HashSet<string>(categories, StringComparer.OrdinalIgnoreCase);
            return type == 2 || all.Contains(Drivers) ? PcUpdateKind.Driver : all.Overlaps(SecurityOnes) ? PcUpdateKind.Security
                : all.Contains(WindowsFamily) ? PcUpdateKind.Windows : PcUpdateKind.Other;
        }

        /// <summary>A line from the install script: the update's id, d or i for downloading or installing, and Windows' percent.</summary>
        internal static UpdateStep? Step(string line)
            => line.Split(' ') is [var id, "d" or "i", var percent] && Guid.TryParseExact(id, "D", out _)
                && int.TryParse(percent, NumberStyles.None, CultureInfo.InvariantCulture, out int done) && done <= 100 ? new(id, line[id.Length + 1] == 'i', done) : null;

        private static DateTime Local(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();

        public IReadOnlyList<PcUpdate>? Find(bool online)
        {
            try
            {
                dynamic searcher = Searcher();
                searcher.Online = online;
                var found = new List<PcUpdate>();
                foreach (dynamic update in searcher.Search(Waiting).Updates)
                    found.Add(new((string)update.Identity.UpdateID, (string)update.Title, (bool)update.BrowseOnly, Answer(() => Kind(update), PcUpdateKind.Other)));
                return found;
            }
            catch (COMException) { return null; }   // no connection, or the service is off
        }

        /// <summary>What one of Windows' updates is for, by its categories, each with the ones it is part of.</summary>
        internal static PcUpdateKind Kind(dynamic update)
        {
            var all = new List<string>();
            foreach (dynamic category in update.Categories)
                for (dynamic? one = category; one != null; one = one.Parent) all.Add((string)one.CategoryID);
            return KindOf((int)update.Type, all);
        }

        private readonly UpdateRights _rights = new(UpdateRights.AsAdministrator);

        public AdminAnswer Install(IReadOnlyList<string> ids, Action<UpdateStep> told)
            => Shell.MainWindow.IsElevated ? Said(InstallNow(ids, told)) : _rights.Install(ids, told);

        public AdminAnswer SetOtherProducts(bool on) => Shell.MainWindow.IsElevated ? Said(SetOtherProductsNow(on)) : _rights.SetOtherProducts(on);

        private static AdminAnswer Said(bool done) => done ? AdminAnswer.Done : AdminAnswer.Failed;

        public void Dispose() => _rights.Dispose();

        /// <summary>Installs in a process that runs as administrator: this one, or the <see cref="UpdateHelper"/>.</summary>
        internal static bool InstallNow(IReadOnlyList<string> ids, Action<UpdateStep> told)
        {
            using var pipe = new ProgressPipe(line => { if (Step(line) is { } step) told(step); });
            return AdminTask.RunElevated(InstallScript(ids, pipe.Name), minutes: 240);
        }

        /// <summary>Looks for the same updates again, since nothing found here may be handed to an administrator, and installs the ones whose ids were chosen.
        /// It says how far it is twice a second at most, and a Windows that won't have it asked installs without that.</summary>
        /// <param name="pipe">The name of the <see cref="ProgressPipe"/> that hears it (<see cref="Step"/> reads the lines).</param>
        internal static string InstallScript(IReadOnlyList<string> ids, string pipe)
            => ProgressPipe.Open(pipe)
                + "function Tell($job,$what,$list){$last='';while(-not $job.IsCompleted){try{$p=$job.GetProgress();$n=$p.CurrentUpdateIndex;if($n -ge 0 -and $n -lt $list.Count){"
                + "$line=$list.Item($n).Identity.UpdateID+' '+$what+' '+$p.CurrentUpdatePercentComplete;if($line -ne $last){$last=$line;Say $line}}}catch{};Start-Sleep -Milliseconds 500}};"
                + "$s=New-Object -ComObject Microsoft.Update.Session;$s.ClientApplicationID='" + Ours + "';"
                + "$want=@(" + string.Join(",", ids.Select(id => "'" + Guid.Parse(id).ToString("D") + "'")) + ");"
                + "$pick=New-Object -ComObject Microsoft.Update.UpdateColl;"
                + "foreach($u in $s.CreateUpdateSearcher().Search('" + Waiting + "').Updates){if($want -contains $u.Identity.UpdateID){if(-not $u.EulaAccepted){$u.AcceptEula()};[void]$pick.Add($u)}};"
                + "if($pick.Count -eq 0){throw 'none'};"
                + "$none=New-Object object;"   // who Windows would call back, which it wants to have
                + "$d=$s.CreateUpdateDownloader();$d.Updates=$pick;$job=$null;try{$job=$d.BeginDownload($none,$none,$null)}catch{};"
                + "if($job){Tell $job 'd' $pick;[void]$d.EndDownload($job)}else{[void]$d.Download()};"
                + "$ready=New-Object -ComObject Microsoft.Update.UpdateColl;foreach($u in $pick){if($u.IsDownloaded){[void]$ready.Add($u)}};"
                + "if($ready.Count -eq 0){throw 'download'};"
                + "$i=$s.CreateUpdateInstaller();$i.Updates=$ready;$job=$null;try{$job=$i.BeginInstall($none,$none,$null)}catch{};"
                + "if($job){Tell $job 'i' $ready;$r=$i.EndInstall($job)}else{$r=$i.Install()};"
                + "if($r.ResultCode -ne 2 -or $ready.Count -ne $pick.Count){throw 'install'}";

        internal static bool SetOtherProductsNow(bool on)
            => AdminTask.RunElevated("$m=New-Object -ComObject Microsoft.Update.ServiceManager;$m.ClientApplicationID='" + Ours + "';"
                + (on ? "[void]$m.AddService2('" + MicrosoftUpdate + "',7,'')" : "$m.RemoveService('" + MicrosoftUpdate + "')"));
    }
}
