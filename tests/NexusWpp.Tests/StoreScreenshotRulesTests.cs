using System;
using System.Linq;
using System.Text.Json.Nodes;

namespace NexusWpp.Tests;

// Rules of the Store screenshot capture that hold without rendering anything.
public sealed class StoreScreenshotRulesTests
{
    static readonly string[] Kinds = { "eco", "balanced", "performance" };

    [Fact]
    public void EveryShotHasAWholePixelViewport()
    {
        foreach (var shot in StoreScreenshots.Shots)
        {
            var (w, h) = StoreScreenshots.Viewport(shot.Width, shot.Height, shot.Scale);
            Assert.Equal(shot.Width, (int)(w * shot.Scale));
            Assert.Equal(shot.Height, (int)(h * shot.Scale));
            Assert.EndsWith($"{shot.Width}x{shot.Height}", shot.Name);
        }
        Assert.Throws<ArgumentException>(() => StoreScreenshots.Viewport(2560, 1440, 1.5));
    }

    // A refusal of Windows is named, not taken for an empty window.
    [Fact]
    public void AWindowWithoutBoundsStopsTheCapture() =>
        Assert.ThrowsAny<Exception>(() => StoreSettingsShot.VisibleBounds(IntPtr.Zero));

    [Fact]
    public void PngSizeReadsTheHeader()
    {
        using var bitmap = new System.Drawing.Bitmap(37, 11);
        using var stream = new System.IO.MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        Assert.Equal((37, 11), StoreScreenshots.PngSize(stream.ToArray()));
    }

    [Theory]
    [InlineData("en", "Power saver", "Balanced", "High performance")]
    [InlineData("fr", "Économies d’énergie", "Utilisation normale", "Performances élevées")]
    public void DemoPowerPlansReplaceThePcPlans(string language, string eco, string balanced, string performance)
    {
        string stats = "{\"cpu\":{\"load\":12},\"powerPlans\":[{\"guid\":\"x\",\"name\":\"MODE DEV\",\"active\":true,\"kind\":\"balanced\",\"mode\":\"plan\"}]}";
        JsonObject result = JsonNode.Parse(StoreScreenshots.WithDemoNames(stats, language))!.AsObject();
        var plans = result["powerPlans"]!.AsArray().Select(p => p!.AsObject()).ToArray();
        Assert.Equal(new[] { eco, balanced, performance }, plans.Select(p => (string)p["name"]!));
        Assert.Equal(Kinds, plans.Select(p => (string)p["kind"]!));
        Assert.Single(plans, p => (bool)p["active"]!);
        Assert.Equal(12, (int)result["cpu"]!["load"]!);
    }

    // No process name of this PC reaches a Store picture; every measured number does, and so does an idle or missing reading.
    [Fact]
    public void ProcessNamesAreReplacedNotTheirNumbers()
    {
        string stats = """
            {"topProcesses":[{"Name":"private-a","CpuPercent":7,"WorkingSetPrivate":42},{"Name":"private-b","CpuPercent":3,"WorkingSetPrivate":41}],
             "topRamProcess":{"name":"private-c","ramMb":984},"topRamAverage":{"name":"private-d","ramMb":933},
             "gpu":{"topProcess":{"name":"private-e","pct":17}},"igpu":{"topProcess":{"name":"","pct":0}},"npu":{"topProcess":null}}
            """;
        string text = StoreScreenshots.WithDemoNames(stats, "en");
        Assert.DoesNotContain("private-", text, StringComparison.Ordinal);
        JsonObject result = JsonNode.Parse(text)!.AsObject();
        Assert.Equal("7 3", string.Join(' ', result["topProcesses"]!.AsArray().Select(p => (int)p!["CpuPercent"]!)));
        Assert.Equal("42 41", string.Join(' ', result["topProcesses"]!.AsArray().Select(p => (int)p!["WorkingSetPrivate"]!)));
        Assert.Equal(984, (int)result["topRamProcess"]!["ramMb"]!);
        Assert.Equal(933, (int)result["topRamAverage"]!["ramMb"]!);
        Assert.Equal(17, (int)result["gpu"]!["topProcess"]!["pct"]!);
        Assert.Equal("", (string)result["igpu"]!["topProcess"]!["name"]!);
        Assert.Null(result["npu"]!["topProcess"]);
        // Without any reading yet, nothing is made up.
        JsonObject empty = JsonNode.Parse(StoreScreenshots.WithDemoNames("{\"topProcesses\":[],\"topRamProcess\":{},\"topRamAverage\":{}}", "en"))!.AsObject();
        Assert.Empty(empty["topRamProcess"]!.AsObject());
        Assert.Empty(empty["topRamAverage"]!.AsObject());
    }
}
