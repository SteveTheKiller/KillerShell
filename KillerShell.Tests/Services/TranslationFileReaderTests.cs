using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class TranslationFileReaderTests
{
    [Fact]
    public void ATextTheAppNoLongerHasIsSkippedAndTheRestLoads()
    {
        var entries = Read("<sys:String x:Key=\"Str_A\">a</sys:String><sys:String x:Key=\"Str_Unknown\">y</sys:String>");

        Assert.Equal("a", Assert.Single(entries).Value);
    }

    [Fact]
    public void AFileWithOnlySuchTextsSaysSoAndNamesThem()
    {
        var refused = Assert.ThrowsAny<FormatException>(() => Read("<sys:String x:Key=\"Str_Unknown\">y</sys:String>"));

        Assert.Contains("None of the texts in this file", refused.Message);
        Assert.Contains("Str_Unknown", refused.Message);
    }

    // A text that is left out has to be sound all the same.
    [Theory]
    [InlineData("<sys:String x:Key=\"Str_Unknown\">y</sys:String><sys:String x:Key=\"Str_Unknown\">z</sys:String>")]
    [InlineData("<sys:Double x:Key=\"Str_Unknown\">wide</sys:Double>")]
    [InlineData("<sys:Int32 x:Key=\"Str_Unknown\">1</sys:Int32>")]
    public void AnythingElseStillRefusesTheFile(string entry)
        => Assert.ThrowsAny<FormatException>(() => Read("<sys:String x:Key=\"Str_A\">a</sys:String>" + entry));

    private static Dictionary<string, object> Read(string entries)
    {
        using var file = new MemoryStream(Encoding.UTF8.GetBytes(
            "<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" "
            + "xmlns:sys=\"clr-namespace:System;assembly=mscorlib\">" + entries + "</ResourceDictionary>"));
        return TranslationFileReader.Read(file, new[] { "Str_A" });
    }
}
