using System;
using System.Threading;
using System.Windows.Threading;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

public class BarOrderTests
{
    /// <summary>Windows calls the hook from inside its own message handling, where an error ends the whole taskbar
    /// process. The bar only notes what happened there, and looks once the call is over.</summary>
    [Fact]
    public void AWindowComingToTheFrontIsLookedAtAfterWindowsHasLetGo()
    {
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                int looks = 0, during = -1;
                BarOrder.Start(() => looks++);
                BarOrder.Heard(3, IntPtr.Zero);   // EVENT_SYSTEM_FOREGROUND
                BarOrder.Heard(3, IntPtr.Zero);   // a second one before the first is looked at
                during = looks;
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
                Assert.Equal(0, during);
                Assert.Equal(1, looks);
            }
            catch (Exception error) { failed = error; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failed != null) throw new Exception(failed.Message, failed);
    }
}
