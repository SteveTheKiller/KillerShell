using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>Every install and the switch for other Microsoft products asked for an administrator again, in the name of
/// Windows PowerShell. Both ends run in this process here, over the real pipe, so nothing asks and no update is touched.</summary>
public sealed class UpdateRightsTests : IDisposable
{
    private const string First = "f6ce46c1-971c-43f9-a2aa-783df125f003", Second = "0fa1201d-4330-4fa8-8ae9-b877473b6441";
    private static readonly string Program = Process.GetCurrentProcess().MainModule!.FileName;

    private readonly ConcurrentQueue<string> _done = new();
    private readonly ConcurrentBag<Task> _helpers = [];
    private readonly ManualResetEventSlim _go = new(true), _busy = new(false);
    private readonly UpdateRights _rights;
    private int _asked;
    private Func<Process>? _instead;
    private bool _works = true;

    public UpdateRightsTests() => _rights = new UpdateRights(arguments =>
    {
        _asked++;
        if (_instead != null) return _instead();
        _helpers.Add(Task.Run(() => UpdateHelper.Serve(arguments.Split(' '), Program, Install, Products)));
        return Process.GetCurrentProcess();
    });

    public void Dispose()
    {
        _go.Set();
        _rights.Dispose();
    }

    private bool Install(IReadOnlyList<string> ids, Action<UpdateStep> told)
    {
        told(new(ids[0], false, 43));
        _busy.Set();
        _go.Wait();
        told(new(ids[0], true, 100));
        _done.Enqueue("install " + string.Join(" ", ids));
        return _works;
    }

    private bool Products(bool on)
    {
        _done.Enqueue(on ? "on" : "off");
        return _works;
    }

    private void HelpersEnd() => Assert.True(Task.WaitAll([.. _helpers], 10000));

    [Fact]
    public void OnePromptLastsForEverythingUntilSettingsCloses()
    {
        var told = new List<UpdateStep>();
        Assert.Equal(0, _asked);
        Assert.Equal(AdminAnswer.Done, _rights.Install([First, Second], told.Add));
        Assert.Equal(AdminAnswer.Done, _rights.SetOtherProducts(true));
        Assert.Equal(AdminAnswer.Done, _rights.SetOtherProducts(false));
        Assert.Equal(AdminAnswer.Done, _rights.Install([Second], _ => { }));
        Assert.Equal(1, _asked);
        Assert.Equal([$"install {First} {Second}", "on", "off", "install " + Second], _done);
        Assert.Equal([new(First, false, 43), new(First, true, 100)], told);

        _rights.Dispose();
        HelpersEnd();
        Assert.Equal(AdminAnswer.Failed, _rights.SetOtherProducts(true));
        Assert.Equal((1, 4), (_asked, _done.Count));   // no prompt out of a closed window
    }

    [Fact]
    public void AfterANoTheNextClickAsksAgain()
    {
        _instead = () => throw new Win32Exception(1223);
        Assert.Equal(AdminAnswer.Declined, _rights.Install([First], _ => { }));
        Assert.Equal(AdminAnswer.Declined, _rights.SetOtherProducts(true));
        _instead = () => throw new Win32Exception(5);
        Assert.Equal(AdminAnswer.Failed, _rights.SetOtherProducts(true));
        _instead = null;
        Assert.Equal(AdminAnswer.Done, _rights.SetOtherProducts(true));
        Assert.Equal((4, "on"), (_asked, Assert.Single(_done)));
    }

    [Fact]
    public void WhatFailedSaysSoAndTheRightsStay()
    {
        _works = false;
        Assert.Equal(AdminAnswer.Failed, _rights.Install([First], _ => { }));
        _works = true;
        Assert.Equal(AdminAnswer.Done, _rights.Install([First], _ => { }));
        Assert.Equal(1, _asked);
    }

    // An update cut off halfway would be worse than one that ends a little after the window that asked for it.
    [Fact]
    public async Task ClosingSettingsLetsTheRunningInstallEndAndNothingAfterIt()
    {
        _go.Reset();
        var running = Task.Run(() => _rights.Install([First], _ => { }));
        Assert.True(_busy.Wait(10000));
        _rights.Dispose();
        Assert.Same(running, await Task.WhenAny(running, Task.Delay(10000)));
        Assert.Equal(AdminAnswer.Failed, await running);
        Assert.Empty(_done);
        _go.Set();
        HelpersEnd();
        Assert.Equal("install " + First, Assert.Single(_done));
    }

    // The prompt was still up when Settings closed.
    [Fact]
    public void AYesThatComesTooLateDoesNothing()
    {
        _instead = () =>
        {
            _instead = null;
            _rights.Dispose();
            return Process.GetCurrentProcess();
        };
        Assert.Equal(AdminAnswer.Failed, _rights.SetOtherProducts(true));
        Assert.Empty(_done);
    }

    [Fact]
    public void AnythingButTheTwoJobsEndsTheHelper()
    {
        byte[] id = Guid.Parse(First).ToByteArray();
        foreach (byte[] order in new byte[][] { [0], [4], [255, 1], [1, 0], [1, 2, .. id], [(byte)'o', (byte)'n'] })
            Assert.False(Order(order, end: order.Length > 2));
        Assert.Empty(_done);
        Assert.True(Order([3], end: true));
        Assert.Equal("off", Assert.Single(_done));
    }

    // Only the KillerShell that asked for the rights may give the orders.
    [Fact]
    public void AnotherProgramGivesNoOrders()
    {
        var (id, start) = UpdateProcess.Current();
        Assert.False(Order([3], end: true, pid: id + 4));
        Assert.False(Order([3], end: true, start: start + 1));
        Assert.False(Order([3], end: true, program: @"C:\Windows\explorer.exe"));
        Assert.False(Order([3], end: true, name: "some-other-pipe"));
        Assert.Empty(_done);
    }

    /// <summary>Sends these bytes to a helper of its own. True when it did something for them.</summary>
    private bool Order(byte[] order, bool end, int? pid = null, long? start = null, string? program = null, string? name = null)
    {
        int before = _done.Count;
        var self = UpdateProcess.Current();
        name ??= UpdateRights.Prefix + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var helper = Task.Run(() => UpdateHelper.Serve([UpdateHelper.Argument, name, (pid ?? self.id).ToString(), (start ?? self.start).ToString()], program ?? Program, Install, Products));
        var connected = pipe.WaitForConnectionAsync();
        Task.WaitAny(connected, helper);
        if (connected.Status == TaskStatus.RanToCompletion)
        {
            try
            {
                pipe.Write(order, 0, order.Length);
                if (end) pipe.WaitForPipeDrain();
            }
            catch (System.IO.IOException) { /* it didn't even listen */ }
            if (end) pipe.Disconnect();
        }
        Assert.True(helper.Wait(10000));
        return _done.Count > before;
    }
}
