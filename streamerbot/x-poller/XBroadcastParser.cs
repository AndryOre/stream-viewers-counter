using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

public sealed class XBroadcast
{
    public string State;
    public string Username;
    public int? Watching;

    public bool IsRunningFor(string handle)
    {
        return State == "RUNNING" && string.Equals(Username, handle, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class XQuery
{
    public string Id;
    public List<string> VariableNames;
}

public static class XBroadcastParser
{
    private static readonly Regex Timeline = new Regex("\"profile_user_originals_timeline\":\\{.*?\"instructions\":\\[", RegexOptions.Singleline);
    private static readonly Regex BroadcastUrl = new Regex("https://(?:x|twitter)\\.com/i/broadcasts/([A-Za-z0-9]+)(?=[\"?/])");
    private static readonly Regex State = new Regex("\"state\":\"([A-Za-z_]+)\"");
    private static readonly Regex Username = new Regex("\"twitter_username\":\"([A-Za-z0-9_]+)\"");
    private static readonly Regex Watching = new Regex("\"total_watching\":\"?(\\d+)");
    private static readonly Regex GuestToken = new Regex("\"guest_token\":\"(\\d+)\"");
    private static readonly Regex RejectedQuery = new Regex("\"code\":\"GRAPHQL_VALIDATION_FAILED\"|\"message\":\"Query not found\"");
    private static readonly Regex ScriptUrl = new Regex("https://abs\\.twimg\\.com/[^\"'\\s<>]+\\.js");
    private static readonly Regex Query = new Regex("params:\\{id:`([A-Za-z0-9_-]+)`,metadata:\\{[^}]*\\},name:`UserOriginalsTimeline`,operationKind:`query`,text:null(?:,providedVariables:\\{([^}]*)\\})?");
    private static readonly Regex VariableName = new Regex("(?:^|,)([A-Za-z0-9_]+):");

    public static List<string> FindBroadcastIds(string json)
    {
        if (string.IsNullOrEmpty(json) || !Timeline.IsMatch(json))
        {
            return null;
        }

        var ids = new List<string>();
        foreach (Match match in BroadcastUrl.Matches(json))
        {
            var id = match.Groups[1].Value;
            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    public static XBroadcast ParseBroadcast(string json)
    {
        if (string.IsNullOrEmpty(json) || !json.Contains("\"broadcasts\":{"))
        {
            return null;
        }

        return new XBroadcast
        {
            State = FirstGroup(State, json),
            Username = FirstGroup(Username, json),
            Watching = ParseCount(FirstGroup(Watching, json))
        };
    }

    public static XQuery ParseQuery(string bundle)
    {
        var match = Query.Match(bundle ?? string.Empty);
        if (!match.Success)
        {
            return null;
        }

        var names = new List<string>();
        foreach (Match name in VariableName.Matches(match.Groups[2].Value))
        {
            names.Add(name.Groups[1].Value);
        }

        return new XQuery { Id = match.Groups[1].Value, VariableNames = names };
    }

    public static string ParseGuestToken(string json)
    {
        return FirstGroup(GuestToken, json);
    }

    public static bool IsQueryRejected(string json)
    {
        return !string.IsNullOrEmpty(json) && RejectedQuery.IsMatch(json);
    }

    public static List<string> FindScriptUrls(string html)
    {
        var urls = new List<string>();
        foreach (Match match in ScriptUrl.Matches(html ?? string.Empty))
        {
            if (!urls.Contains(match.Value))
            {
                urls.Add(match.Value);
            }
        }

        return urls;
    }

    private static string FirstGroup(Regex pattern, string text)
    {
        var match = pattern.Match(text ?? string.Empty);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static int? ParseCount(string digits)
    {
        int value;
        if (int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value))
        {
            return value;
        }

        return null;
    }
}
