using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public partial class CPHInline
{
    public static void Restart(HttpMessageHandler transport)
    {
        http = CreateClient(transport);
        guestToken = null;
        query = null;
    }
}

public class XPollerTests
{
    private const string Id = "2qVaMYJNnWpNRY";
    private const string LivePayload = "{\"event\":\"x-viewers\",\"live\":true,\"viewers\":38,\"broadcastId\":\"" + Id + "\"}";
    private const string OfflinePayload = "{\"event\":\"x-viewers\",\"live\":false,\"viewers\":null,\"broadcastId\":null}";
    private const string Rejected = "{\"errors\":[{\"message\":\"Query not found\"}]}";

    private sealed class FakeX : HttpMessageHandler
    {
        public readonly List<string> Requests = new List<string>();
        public Func<HttpRequestMessage, (HttpStatusCode, string)> Timeline = request => Ok(Fixture("x-timeline-live.json"));
        public Func<HttpRequestMessage, (HttpStatusCode, string)> Show = request => Ok(Fixture("x-show-running.json"));
        public string Shell = "<script src=\"https://abs.twimg.com/x-web/x-web/assets/other.js\"></script>"
            + "<script src=\"https://abs.twimg.com/x-web/x-web/assets/query.js\"></script>";

        public int Count(string fragment)
        {
            return Requests.Count(url => url.Contains(fragment));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri.AbsoluteUri;
            Requests.Add(url);
            var (status, body) =
                url.EndsWith("guest/activate.json") ? Ok("{\"guest_token\":\"" + Requests.Count + "\"}")
                : url.Contains("/UserOriginalsTimeline?") ? Timeline(request)
                : url.Contains("broadcasts/show.json") ? Show(request)
                : url.EndsWith("query.js") ? Ok(Fixture("x-bundle.js"))
                : url.EndsWith(".js") ? Ok("var nothing;")
                : Ok(Shell);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    private static (HttpStatusCode, string) Ok(string body)
    {
        return (HttpStatusCode.OK, body);
    }

    private static string Fixture(string name)
    {
        return XBroadcastParserTests.Fixture(name);
    }

    private static CPHInline Start(FakeX x, string storedId = null)
    {
        CPHInline.Restart(x);
        var action = new CPHInline();
        action.CPH.Globals["xHandle"] = "@Serudda";
        action.CPH.Globals["xBroadcastId"] = storedId;
        return action;
    }

    [Fact]
    public void LiveHandleIsBroadcastAndItsIdPersisted()
    {
        var x = new FakeX();
        var action = Start(x);
        Assert.True(action.Execute());
        Assert.Equal(new[] { LivePayload }, action.CPH.Broadcasts);
        Assert.Equal(Id, action.CPH.Globals["xBroadcastId"]);
    }

    [Fact]
    public void OwnBroadcastIsFoundBehindAnotherUsersRunningOne()
    {
        const string otherId = "1OtherBroadcast";
        var x = new FakeX
        {
            Timeline = request => Ok("{\"profile_user_originals_timeline\":{\"timeline\":{\"instructions\":["
                + "{\"expanded_url\":\"https://x.com/i/broadcasts/" + otherId + "\"},"
                + "{\"expanded_url\":\"https://x.com/i/broadcasts/" + Id + "\"}]}}}"),
            Show = request => Ok(request.RequestUri.Query.Contains(otherId)
                ? "{\"broadcasts\":{\"" + otherId + "\":{\"state\":\"RUNNING\",\"twitter_username\":\"jack\",\"total_watching\":\"999\"}}}"
                : Fixture("x-show-running.json"))
        };
        var action = Start(x);
        Assert.True(action.Execute());
        Assert.Equal(new[] { LivePayload }, action.CPH.Broadcasts);
        Assert.Equal(Id, action.CPH.Globals["xBroadcastId"]);
        Assert.Equal(2, x.Count("show.json"));
    }

    [Fact]
    public void StoredIdIsPolledWithoutTimelineLookup()
    {
        var x = new FakeX();
        var action = Start(x, Id);
        action.Execute();
        Assert.Equal(new[] { LivePayload }, action.CPH.Broadcasts);
        Assert.Equal(0, x.Count("UserOriginalsTimeline"));
    }

    [Fact]
    public void EndedBroadcastsMeanOfflineAndForgetTheId()
    {
        var x = new FakeX { Show = request => Ok(Fixture("x-show-ended.json")) };
        var action = Start(x, Id);
        action.Execute();
        Assert.Equal(new[] { OfflinePayload }, action.CPH.Broadcasts);
        Assert.Equal(string.Empty, action.CPH.Globals["xBroadcastId"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"data\":{}}")]
    [InlineData(HttpStatusCode.OK, "<html></html>")]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    public void UnrecognisedTimelineSendsNothing(HttpStatusCode status, string body)
    {
        var action = Start(new FakeX { Timeline = request => (status, body) });
        Assert.False(action.Execute());
        Assert.Empty(action.CPH.Broadcasts);
        Assert.Single(action.CPH.Warnings);
    }

    [Fact]
    public void FailedShowRequestSendsNothingAndKeepsTheId()
    {
        var x = new FakeX { Show = request => (HttpStatusCode.InternalServerError, "") };
        var action = Start(x, Id);
        Assert.False(action.Execute());
        Assert.Empty(action.CPH.Broadcasts);
        Assert.Equal(Id, action.CPH.Globals["xBroadcastId"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public void ExpiredGuestTokenIsRefreshedOnce(HttpStatusCode status)
    {
        var calls = 0;
        var x = new FakeX();
        x.Show = request => calls++ == 0 ? (status, "") : Ok(Fixture("x-show-running.json"));
        var action = Start(x, Id);
        action.Execute();
        Assert.Equal(new[] { LivePayload }, action.CPH.Broadcasts);
        Assert.Equal(2, x.Count("guest/activate"));

        var rejecting = new FakeX { Show = request => (status, "") };
        Assert.False(Start(rejecting, Id).Execute());
        Assert.Equal(2, rejecting.Count("show.json"));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, Rejected)]
    [InlineData((HttpStatusCode)422, "{\"errors\":[{\"code\":\"GRAPHQL_VALIDATION_FAILED\"}]}")]
    public void StaleQueryIsRecoveredInTheSameRunAndRemembered(HttpStatusCode status, string body)
    {
        var x = new FakeX();
        x.Timeline = request => request.RequestUri.AbsoluteUri.Contains("oJLRcC_ZBbFJo4pNLZknHA")
            ? Ok(Fixture("x-timeline-live.json"))
            : (status, body);
        var action = Start(x);
        Assert.True(action.Execute());
        Assert.Equal(new[] { LivePayload }, action.CPH.Broadcasts);
        Assert.Contains("x.com/Serudda", string.Join(" ", x.Requests));

        action.CPH.Globals["xBroadcastId"] = string.Empty;
        action.Execute();
        Assert.Equal(1, x.Count("query.js"));
    }

    [Fact]
    public void FailedRecoveryDoesNotLoop()
    {
        var x = new FakeX { Timeline = request => (HttpStatusCode.NotFound, Rejected) };
        var action = Start(x);
        Assert.False(action.Execute());
        Assert.Empty(action.CPH.Broadcasts);
        Assert.Equal(2, x.Count("UserOriginalsTimeline"));
        Assert.Equal(1, x.Count("query.js"));
    }
}
