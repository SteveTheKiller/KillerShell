using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>What a power plan says here: how long the computer is left alone before the screen goes off or it sleeps or
    /// hibernates, and then what its buttons and lid do.</summary>
    internal enum PowerTime { Screen, Sleep, Hibernate, PowerButton, SleepButton, Lid }

    internal sealed record PowerPlan(Guid Id, string Name);

    /// <summary>Windows' power plans. Tests stand in for this, so only a test VM has its plan changed.</summary>
    internal interface IPowerStore
    {
        bool HasBattery { get; }
        bool CanSleep { get; }
        bool CanHibernate { get; }
        /// <summary>Whether the computer has this button, or a lid.</summary>
        bool Has(PowerTime button);
        /// <summary>False when a policy sets this time.</summary>
        bool Allowed(PowerTime time, bool onBattery);
        IReadOnlyList<PowerPlan> Plans();
        Guid? Active();
        bool Activate(Guid plan);
        /// <summary>Seconds, where zero is never, or the number of what a button does. Nothing when Windows has no answer.</summary>
        uint? Read(Guid plan, PowerTime time, bool onBattery);
        bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds);
    }

    /// <summary>One time on the page, in seconds, and whether it can be changed.</summary>
    internal sealed record PowerRow(PowerTime Time, bool OnBattery, uint Seconds, bool Allowed);

    /// <param name="Actions">What a button can be set to do here.</param>
    internal sealed record PowerState(IReadOnlyList<PowerPlan> Plans, Guid? Active, IReadOnlyList<PowerRow> Rows, IReadOnlyList<uint> Actions);

    /// <summary>What the Power page shows and changes.</summary>
    internal sealed class PowerSettings(IPowerStore windows)
    {
        internal PowerState Read()
        {
            var rows = new List<PowerRow>();
            var active = windows.Active();
            if (active is { } plan)
                foreach (PowerTime time in Enum.GetValues(typeof(PowerTime)))
                {
                    if (!(time switch { PowerTime.Screen => true, PowerTime.Sleep => windows.CanSleep, PowerTime.Hibernate => windows.CanHibernate, _ => windows.Has(time) })) continue;
                    foreach (bool onBattery in new[] { false, true })
                        if ((!onBattery || windows.HasBattery) && windows.Read(plan, time, onBattery) is { } seconds)
                            rows.Add(new PowerRow(time, onBattery, seconds, windows.Allowed(time, onBattery)));
                }
            return new PowerState(windows.Plans(), active, rows, [.. Actions.Keys.Where(action => action switch { 1 => windows.CanSleep, 2 => windows.CanHibernate, _ => true })]);
        }

        /// <summary>What one button can be set to. Windows doesn't offer turning off the screen for the lid, and what is set now is always listed.</summary>
        internal static uint[] ActionsFor(PowerTime button, IEnumerable<uint> here, uint current)
            => [.. Actions.Keys.Where(action => action == current || (here.Contains(action) && (action != 4 || button != PowerTime.Lid)))];

        internal static bool IsButton(PowerTime time) => time >= PowerTime.PowerButton;

        /// <summary>Windows' numbers for what a button does.</summary>
        internal static readonly IReadOnlyDictionary<uint, string> Actions = new Dictionary<uint, string>
        {
            [0] = "Str_Pc_DoNothing", [1] = "Str_Launcher_Sleep", [2] = "Str_Pc_Hibernate", [3] = "Str_Launcher_ShutDown", [4] = "Str_Pc_ScreenOffNow",
        };

        internal bool Use(Guid plan) => windows.Activate(plan);

        /// <summary>Saves a time in the plan in use. Windows keeps to the old time until the plan is put to use again.</summary>
        internal bool Set(PowerTime time, bool onBattery, uint seconds)
            => windows.Active() is { } plan && windows.Write(plan, time, onBattery, seconds) && windows.Activate(plan);

        /// <summary>The times to choose from, in seconds, with never last. One set elsewhere takes its place among them.</summary>
        internal static uint[] Choices(uint current)
        {
            var seconds = new SortedSet<uint>(new uint[] { 1, 2, 3, 5, 10, 15, 20, 25, 30, 45, 60, 120, 180, 240, 300 }.Select(minutes => minutes * 60));
            if (current != 0) seconds.Add(current);
            return [.. seconds, 0];
        }

        internal static string Words(uint seconds, Func<string, string> text)
        {
            if (seconds == 0) return text("Str_Pc_Never");
            (uint Count, string Key)[] parts = [(seconds / 3600, "Str_Pc_Hours"), (seconds / 60 % 60, "Str_Pc_Minutes"), (seconds % 60, "Str_Pc_Seconds")];
            return string.Join(" ", parts.Where(part => part.Count > 0).Select(part => string.Format(CultureInfo.InvariantCulture, text(part.Key), part.Count)));
        }
    }
}
