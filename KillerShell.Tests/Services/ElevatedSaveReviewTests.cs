using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ElevatedSaveReviewTests
{
    private const string Hash = "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD";

    private static MemoryStream Frame() => new(new byte[] { 3, 0, 0, 0, 97, 98, 99 });

    [Fact]
    public void EachSaveNeedsFreshApprovalAndWritesOnlyTheVerifiedSnapshot()
    {
        string target = Path.GetTempFileName();
        try
        {
            File.WriteAllText(target, "original");
            string baseline = VerifiedFile.Sha256(File.ReadAllBytes(target));
            int prompts = 0;
            using var input = Frame();
            Assert.Throws<OperationCanceledException>(() =>
                ElevatedSave.ReviewAndSave(input, target, Hash, baseline, _ => { prompts++; return false; }));
            Assert.Equal("original", File.ReadAllText(target));
            input.Position = 0;
            ElevatedSave.ReviewAndSave(input, target, Hash, baseline, message =>
            {
                prompts++;
                Assert.Contains(target, message, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(Hash, message);
                Assert.Contains("abc", message);
                Assert.Throws<IOException>(() => File.Delete(target));
                input.Position = 4;
                input.WriteByte(65);
                return true;
            });
            Assert.Equal(2, prompts);
            Assert.Equal("abc", File.ReadAllText(target));
        }
        finally { File.Delete(target); }
    }

    [Fact]
    public void BaselineConflictAndMissingDestinationLeaveDiskAlone()
    {
        string target = Path.GetTempFileName();
        try
        {
            File.WriteAllText(target, "changed");
            using var input = Frame();
            Assert.Throws<DiskChangedException>(() => ElevatedSave.ReviewAndSave(input, target, Hash, Hash, _ => true));
            Assert.Equal("changed", File.ReadAllText(target));
            File.Delete(target);
            input.Position = 0;
            Assert.Throws<FileNotFoundException>(() => ElevatedSave.ReviewAndSave(input, target, Hash, "-", _ => true));
            Assert.False(File.Exists(target));
        }
        finally { File.Delete(target); }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(33554433)]
    [InlineData(0)] // Empty body does not match the requested hash.
    public void InvalidFrameOrPayloadIsRefusedBeforeReview(int length)
    {
        using var input = new MemoryStream(BitConverter.GetBytes(length));
        Assert.Throws<InvalidDataException>(() =>
            ElevatedSave.ReviewAndSave(input, "invalid", Hash, "-", _ => throw new InvalidOperationException()));
    }

    [Theory]
    [InlineData(@"C:\file.txt:stream")]
    [InlineData(@"\\server\share\file.txt")]
    [InlineData(@"C:\folder\..\file.txt")]
    [InlineData(@"C:\temp\CON.txt")]
    [InlineData("C:\\temp\\\u202Etxt.exe")]
    public void AmbiguousNamesAreRejectedBeforeReview(string target)
    {
        using var input = Frame();
        Assert.Throws<InvalidDataException>(() =>
            ElevatedSave.ReviewAndSave(input, target, Hash, "-", _ => throw new InvalidOperationException()));
    }

    [Fact]
    public async Task ReviewedBytesReplaceOnlyTheFileHeldThroughConfirmation()
    {
        string target = Path.GetTempFileName();
        try
        {
            File.WriteAllText(target, "original");
            string baseline = VerifiedFile.Sha256(File.ReadAllBytes(target));
            using var server = new ElevatedSavePayload();
            using var helper = Process.GetCurrentProcess();
            Task<bool> send = server.SendAsync(helper, Encoding.UTF8.GetBytes("abc"));
            int prompts = 0;
            ElevatedSave.ReviewAndSave(server.Name, target, Hash, baseline, message =>
            {
                prompts++;
                Assert.Contains(target, message, StringComparison.OrdinalIgnoreCase);
                Assert.Contains(Hash, message);
                Assert.Contains("abc", message);
                Assert.Throws<IOException>(() => File.Delete(target));
                return true;
            });
            Assert.True(await send);
            Assert.Equal(1, prompts);
            Assert.Equal("abc", File.ReadAllText(target));
        }
        finally { File.Delete(target); }
    }

    // Both ends of the transfer run in this one test host, so its I/O threads carry both. Other tests in the run
    // hold I/O threads for a while; the transfer still finishes with 64 of them held.
    [Fact]
    public async Task TransferFinishesWhileOtherTestsHoldIoThreads()
    {
        using var gate = new ManualResetEventSlim();
        var held = new List<IDisposable>();
        try
        {
            for (int i = 0; i < 64; i++)
            {
                string name = "ks-held-" + Guid.NewGuid().ToString("N");
                var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                held.Add(server);
                server.BeginWaitForConnection(_ => gate.Wait(), null);
                var client = new NamedPipeClientStream(".", name);
                held.Add(client);
                client.Connect(1000);
            }
            await ReviewedBytesReplaceOnlyTheFileHeldThroughConfirmation();
        }
        finally
        {
            gate.Set();
            foreach (IDisposable pipe in held) pipe.Dispose();
        }
    }

}
