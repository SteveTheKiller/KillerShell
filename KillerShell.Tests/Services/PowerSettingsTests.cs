using System;
using System.Collections.Generic;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The Power page's settings, against a stand-in for Windows so no test changes this computer's power plan.</summary>
public sealed class PowerSettingsTests
{
    private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    private static readonly Guid Saver = new("a1841308-3541-4fab-bc81-f71556f20b4a");

    [Fact]
    public void ATimeIsSavedInThePlanInUseAndTakesEffect()
    {
        var windows = new FakePower { Current = Balanced };

        Assert.True(new PowerSettings(windows).Set(PowerTime.Screen, onBattery: true, seconds: 300));

        Assert.Equal(300u, windows.Times[(Balanced, PowerTime.Screen, true)]);
        Assert.Single(windows.Times);
        // Windows goes on using the old time until the plan is put to use again.
        Assert.Equal([Balanced], windows.Activated);
    }

    [Fact]
    public void ARefusedChangeIsReported()
        => Assert.False(new PowerSettings(new FakePower { Current = Balanced, Refuses = true }).Set(PowerTime.Sleep, onBattery: false, seconds: 0));

    [Theory]
    [InlineData(600u, 16)]    // one of the usual times
    [InlineData(0u, 16)]      // never
    [InlineData(420u, 17)]    // seven minutes, set by another program
    [InlineData(90u, 17)]
    public void TheTimeInUseIsAlwaysAmongTheChoices(uint current, int count)
    {
        uint[] choices = PowerSettings.Choices(current);

        Assert.Equal((count, 1), (choices.Length, choices.Count(choice => choice == current)));
        // Shortest first, and never at the end.
        Assert.Equal(0u, choices[choices.Length - 1]);
        Assert.Equal(choices.Take(count - 1).OrderBy(choice => choice), choices.Take(count - 1));
    }

    [Theory]
    [InlineData(0u, "Never")]
    [InlineData(60u, "1 min")]
    [InlineData(2700u, "45 min")]
    [InlineData(3600u, "1 hr")]
    [InlineData(5400u, "1 hr 30 min")]
    [InlineData(90u, "1 min 30 sec")]
    public void ATimeReadsAsPeopleSayIt(uint seconds, string expected)
        => Assert.Equal(expected, PowerSettings.Words(seconds, key => key switch
        {
            "Str_Pc_Never" => "Never", "Str_Pc_Hours" => "{0} hr", "Str_Pc_Minutes" => "{0} min", _ => "{0} sec",
        }));

    [Fact]
    public void ThePageListsOnlyTheTimesThisComputerHas()
    {
        var desktop = new FakePower { Current = Balanced, CanSleep = false };
        desktop.Times[(Balanced, PowerTime.Screen, false)] = 600;
        Assert.Equal([new PowerRow(PowerTime.Screen, false, 600, true)], new PowerSettings(desktop).Read().Rows);

        var laptop = new FakePower { Current = Balanced, HasBattery = true, Locked = (PowerTime.Sleep, true) };
        foreach (var time in new[] { PowerTime.Screen, PowerTime.Sleep })
            foreach (bool onBattery in new[] { false, true }) laptop.Times[(Balanced, time, onBattery)] = onBattery ? 300u : 600u;
        Assert.Equal(
        [
            new PowerRow(PowerTime.Screen, false, 600, true), new PowerRow(PowerTime.Screen, true, 300, true),
            new PowerRow(PowerTime.Sleep, false, 600, true), new PowerRow(PowerTime.Sleep, true, 300, false),
        ], new PowerSettings(laptop).Read().Rows);
    }

    [Fact]
    public void OnlyTheButtonsAndActionsThisComputerHasAreOffered()
    {
        var windows = new FakePower { Current = Balanced, CanHibernate = false, Buttons = [PowerTime.PowerButton, PowerTime.Lid] };
        foreach (var time in new[] { PowerTime.Screen, PowerTime.Hibernate, PowerTime.PowerButton, PowerTime.SleepButton, PowerTime.Lid }) windows.Times[(Balanced, time, false)] = 1;

        var state = new PowerSettings(windows).Read();

        Assert.Equal([PowerTime.Screen, PowerTime.PowerButton, PowerTime.Lid], state.Rows.Select(row => row.Time));
        Assert.Equal([0u, 1, 3, 4], state.Actions);
        // Windows doesn't offer the screen for the lid. Hibernate stays listed while it is what is set.
        Assert.Equal([0u, 1, 2, 3], PowerSettings.ActionsFor(PowerTime.Lid, state.Actions, 2));
    }

    private sealed class FakePower : IPowerStore
    {
        internal PowerTime[] Buttons = [];
        public bool CanHibernate { get; set; }
        public bool Has(PowerTime button) => Buttons.Contains(button);
        internal (PowerTime, bool)? Locked;
        public bool HasBattery { get; set; }
        public bool CanSleep { get; set; } = true;
        public bool Allowed(PowerTime time, bool onBattery) => Locked != (time, onBattery);

        internal Guid Current;
        internal bool Refuses;
        internal readonly Dictionary<(Guid, PowerTime, bool), uint> Times = [];
        internal readonly List<Guid> Activated = [];

        public IReadOnlyList<PowerPlan> Plans() => [new(Balanced, "Balanced"), new(Saver, "Power saver")];
        public Guid? Active() => Current;
        public uint? Read(Guid plan, PowerTime time, bool onBattery) => Times.TryGetValue((plan, time, onBattery), out uint seconds) ? seconds : null;

        public bool Activate(Guid plan)
        {
            if (Refuses) return false;
            Activated.Add(Current = plan);
            return true;
        }

        public bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds)
        {
            if (Refuses) return false;
            Times[(plan, time, onBattery)] = seconds;
            return true;
        }
    }
}
