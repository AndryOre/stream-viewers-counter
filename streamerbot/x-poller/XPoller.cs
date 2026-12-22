using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

public partial class CPHInline
{
    private const string PublicBearer = "AAAAAAAAAAAAAAAAAAAAANRILgAAAAAAnNwIzUejRCOuH5E6I8xnZz4puTs%3D1Zv7ttfk8LF81IUq16cHjhLTvJu4FA33AGWWjCpTnA";
    private const string ApiBase = "https://api.x.com/";
    private const string BroadcastIdVariable = "xBroadcastId";
    private static readonly Regex HandlePattern = new Regex("^[A-Za-z0-9_]+$");
    private static readonly Regex BroadcastIdPattern = new Regex("^[A-Za-z0-9]+$");

    private static readonly XQuery BuiltInQuery = new XQuery
    {
        Id = "xVdXIBtRqlmSdNtJFJv-Ug",
        VariableNames = new List<string>
        {
            "__relay_internal__pv__xclientsfeaturesappviewerisloggedinrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetcomponentssupplementaryframeenabledrelayprovider",
            "__relay_internal__pv__replydownvoteenabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetcomponentspostctapostctafetchenabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetcomponentsgrokanalyzepostrelayprovider",
            "__relay_internal__pv__xclientsfeaturestranslationgroktranslatedpostenabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestranslationnoteautotranslationenabledrelayprovider",
            "__relay_internal__pv__brandpartnerlabelenabledrelayprovider",
            "__relay_internal__pv__brandpartnerreviewenabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetcomponentsmediavideochaptersfetchenabledrelayprovider",
            "__relay_internal__pv__brandpartnertaggingenabledrelayprovider",
            "__relay_internal__pv__composerv2enabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetliveeventpostcontextliveeventpostcontextenabledrelayprovider",
            "__relay_internal__pv__xclientsfeaturestweetsportspostcontextenabledrelayprovider",
            "__relay_internal__pv__timelineuserbioautotranslationrelayprovider"
        }
    };

    private static HttpClient http = CreateClient(new HttpClientHandler());
    private static string guestToken;
    private static XQuery query;

    private static HttpClient CreateClient(HttpMessageHandler transport)
    {
        var client = new HttpClient(transport) { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0 Safari/537.36");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");
        return client;
    }

    private static HttpStatusCode Send(HttpRequestMessage request, out string body)
    {
        using (request)
        using (var response = http.SendAsync(request).GetAwaiter().GetResult())
        {
            body = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return response.StatusCode;
        }
    }

    private static void EnsureSuccess(HttpStatusCode status, string url)
    {
        if ((int)status < 200 || (int)status > 299)
        {
            throw new HttpRequestException("HTTP " + (int)status + " from " + new Uri(url).AbsolutePath);
        }
    }

    private static string Fetch(string url)
    {
        string body;
        EnsureSuccess(Send(new HttpRequestMessage(HttpMethod.Get, url), out body), url);
        return body;
    }

    private static HttpRequestMessage ApiRequest(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + PublicBearer);
        return request;
    }

    private static void RefreshGuestToken()
    {
        var url = ApiBase + "1.1/guest/activate.json";
        string body;
        EnsureSuccess(Send(ApiRequest(HttpMethod.Post, url), out body), url);
        guestToken = XBroadcastParser.ParseGuestToken(body);
        if (guestToken == null)
        {
            throw new InvalidOperationException("guest token response was not recognised");
        }
    }

    private static HttpStatusCode SendAsGuest(string url, out string body)
    {
        var request = ApiRequest(HttpMethod.Get, url);
        request.Headers.TryAddWithoutValidation("x-guest-token", guestToken);
        return Send(request, out body);
    }

    private static HttpStatusCode CallApi(string url, out string body)
    {
        if (guestToken == null)
        {
            RefreshGuestToken();
        }

        var status = SendAsGuest(url, out body);
        if (status != HttpStatusCode.Unauthorized && status != HttpStatusCode.Forbidden)
        {
            return status;
        }

        RefreshGuestToken();
        return SendAsGuest(url, out body);
    }

    private static XBroadcast ReadBroadcast(string broadcastId)
    {
        var url = ApiBase + "1.1/broadcasts/show.json?ids=" + broadcastId;
        string body;
        EnsureSuccess(CallApi(url, out body), url);
        var broadcast = XBroadcastParser.ParseBroadcast(body);
        if (broadcast == null)
        {
            throw new InvalidOperationException("broadcast response was not recognised");
        }

        return broadcast;
    }

    private static string TimelineUrl(string handle, XQuery timelineQuery)
    {
        var variables = new StringBuilder("{\"screenName\":\"" + handle + "\",\"count\":20");
        foreach (var name in timelineQuery.VariableNames)
        {
            variables.Append(",\"").Append(name).Append("\":false");
        }

        variables.Append('}');
        return ApiBase + "graphql/" + timelineQuery.Id + "/UserOriginalsTimeline?variables=" + Uri.EscapeDataString(variables.ToString());
    }

    private static XQuery RecoverQuery(string handle)
    {
        foreach (var scriptUrl in XBroadcastParser.FindScriptUrls(Fetch("https://x.com/" + handle)))
        {
            var recovered = XBroadcastParser.ParseQuery(Fetch(scriptUrl));
            if (recovered != null)
            {
                return recovered;
            }
        }

        throw new InvalidOperationException("the current timeline query was not found in X's scripts");
    }

    private static List<string> ReadTimelineBroadcastIds(string handle)
    {
        var timelineQuery = query ?? BuiltInQuery;
        var url = TimelineUrl(handle, timelineQuery);
        string body;
        var status = CallApi(url, out body);
        if (XBroadcastParser.IsQueryRejected(body))
        {
            timelineQuery = RecoverQuery(handle);
            url = TimelineUrl(handle, timelineQuery);
            status = CallApi(url, out body);
        }

        EnsureSuccess(status, url);
        var ids = XBroadcastParser.FindBroadcastIds(body);
        if (ids == null)
        {
            throw new InvalidOperationException("timeline of " + handle + " was not recognised");
        }

        query = timelineQuery;
        return ids;
    }

    private static string BuildPayload(bool live, int? viewers, string broadcastId)
    {
        var viewersJson = viewers.HasValue ? viewers.Value.ToString(CultureInfo.InvariantCulture) : "null";
        var idJson = broadcastId == null ? "null" : "\"" + broadcastId + "\"";
        return "{\"event\":\"x-viewers\",\"live\":" + (live ? "true" : "false")
            + ",\"viewers\":" + viewersJson + ",\"broadcastId\":" + idJson + "}";
    }

    private void StoreBroadcastId(string broadcastId)
    {
        CPH.SetGlobalVar(BroadcastIdVariable, broadcastId, true);
    }

    private bool ReportLive(string broadcastId, XBroadcast broadcast)
    {
        StoreBroadcastId(broadcastId);
        if (!broadcast.Watching.HasValue)
        {
            CPH.LogWarn("X poller: could not read total_watching for broadcast " + broadcastId);
            return false;
        }

        CPH.WebsocketBroadcastJson(BuildPayload(true, broadcast.Watching, broadcastId));
        return true;
    }

    private bool Poll(string handle)
    {
        var storedId = CPH.GetGlobalVar<string>(BroadcastIdVariable, true);
        if (!string.IsNullOrEmpty(storedId) && BroadcastIdPattern.IsMatch(storedId))
        {
            var stored = ReadBroadcast(storedId);
            if (stored.IsRunningFor(handle))
            {
                return ReportLive(storedId, stored);
            }

            StoreBroadcastId(string.Empty);
        }

        foreach (var broadcastId in ReadTimelineBroadcastIds(handle))
        {
            var broadcast = ReadBroadcast(broadcastId);
            if (broadcast.IsRunningFor(handle))
            {
                return ReportLive(broadcastId, broadcast);
            }
        }

        CPH.WebsocketBroadcastJson(BuildPayload(false, null, null));
        return true;
    }

    public bool Execute()
    {
        try
        {
            var handle = (CPH.GetGlobalVar<string>("xHandle") ?? string.Empty).Trim().TrimStart('@');
            if (!HandlePattern.IsMatch(handle))
            {
                CPH.LogWarn("X poller: global variable xHandle is not set or is not a valid handle");
                return false;
            }

            return Poll(handle);
        }
        catch (Exception error)
        {
            CPH.LogWarn("X poller failed: " + error.Message);
            return false;
        }
    }
}
