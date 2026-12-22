using System.IO;
using Xunit;

public class XBroadcastParserTests
{
    internal static string Fixture(string name)
    {
        return File.ReadAllText(Path.Combine(System.AppContext.BaseDirectory, "fixtures", name));
    }

    [Fact]
    public void LiveTimelineYieldsEachBroadcastIdOnce()
    {
        Assert.Equal(new[] { "2qVaMYJNnWpNRY" }, XBroadcastParser.FindBroadcastIds(Fixture("x-timeline-live.json")));
    }

    [Fact]
    public void OfflineTimelineYieldsNoIds()
    {
        Assert.Empty(XBroadcastParser.FindBroadcastIds(Fixture("x-timeline-offline.json")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{\"data\":{}}")]
    [InlineData("<html>login wall</html>")]
    [InlineData("{\"errors\":[{\"message\":\"Query not found\"}]}")]
    public void UnrecognisedTimelineYieldsNull(string json)
    {
        Assert.Null(XBroadcastParser.FindBroadcastIds(json));
    }

    [Fact]
    public void TruncatedDisplayUrlIsIgnored()
    {
        var json = "{\"profile_user_originals_timeline\":{\"timeline\":{\"instructions\":["
            + "{\"display_url\":\"x.com/i/broadcasts/2…\",\"full_text\":\"https://x.com/i/broadcasts/2…\"},"
            + "{\"expanded_url\":\"https://x.com/i/broadcasts/1LinkedBroadcast\"}]}}}";
        Assert.Equal(new[] { "1LinkedBroadcast" }, XBroadcastParser.FindBroadcastIds(json));
    }

    [Fact]
    public void RunningBroadcastIsParsed()
    {
        var broadcast = XBroadcastParser.ParseBroadcast(Fixture("x-show-running.json"));
        Assert.Equal("RUNNING", broadcast.State);
        Assert.Equal("serudda", broadcast.Username);
        Assert.Equal(38, broadcast.Watching);
        Assert.True(broadcast.IsRunningFor("Serudda"));
    }

    [Fact]
    public void EndedBroadcastDoesNotCountDespiteWatching()
    {
        var broadcast = XBroadcastParser.ParseBroadcast(Fixture("x-show-ended.json"));
        Assert.Equal(338, broadcast.Watching);
        Assert.False(broadcast.IsRunningFor("serudda"));
    }

    [Fact]
    public void AnotherUsersBroadcastDoesNotCount()
    {
        var broadcast = XBroadcastParser.ParseBroadcast(Fixture("x-show-running.json"));
        Assert.False(broadcast.IsRunningFor("jack"));
    }

    [Fact]
    public void MissingBroadcastIsRecognisedButNotRunning()
    {
        var broadcast = XBroadcastParser.ParseBroadcast("{\"broadcasts\":{\"1zzz\":{}}}");
        Assert.False(broadcast.IsRunningFor("serudda"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<html></html>")]
    [InlineData("{\"errors\":[]}")]
    public void UnrecognisedBroadcastResponseYieldsNull(string json)
    {
        Assert.Null(XBroadcastParser.ParseBroadcast(json));
    }

    [Fact]
    public void WatchingOverflowYieldsNull()
    {
        var json = "{\"broadcasts\":{\"a\":{\"total_watching\":\"99999999999999\"}}}";
        Assert.Null(XBroadcastParser.ParseBroadcast(json).Watching);
    }

    [Fact]
    public void BundleYieldsQueryIdAndVariableNames()
    {
        var query = XBroadcastParser.ParseQuery(Fixture("x-bundle.js"));
        Assert.Equal("oJLRcC_ZBbFJo4pNLZknHA", query.Id);
        Assert.Contains("__relay_internal__pv__xclientsfeaturesappviewerisloggedinrelayprovider", query.VariableNames);
        Assert.Contains("__relay_internal__pv__timelineuserbioautotranslationrelayprovider", query.VariableNames);
        Assert.All(query.VariableNames, name => Assert.StartsWith("__relay_internal__pv__", name));
    }

    [Fact]
    public void BundleWithoutTheQueryYieldsNull()
    {
        var bundle = "params:{id:`abc`,metadata:{},name:`UserTweets`,operationKind:`query`,text:null}";
        Assert.Null(XBroadcastParser.ParseQuery(bundle));
    }
}
