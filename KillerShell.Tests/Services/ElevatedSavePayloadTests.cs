using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ElevatedSavePayloadTests
{
    [Fact]
    public async Task OnlyTheLaunchedProcessReceivesTheBoundedFrame()
    {
        using var helper = Process.GetCurrentProcess();
        using var output = new MemoryStream();
        byte[] bytes = { 0, 255, 6 };
        Assert.False(await ElevatedSavePayload.SendFrameAsync(output, helper, (uint)helper.Id + 1, bytes));
        Assert.Empty(output.ToArray());
        Assert.True(await ElevatedSavePayload.SendFrameAsync(output, helper, (uint)helper.Id, bytes));
        Assert.Equal(new byte[] { 3, 0, 0, 0, 0, 255, 6 }, output.ToArray());
    }
}
