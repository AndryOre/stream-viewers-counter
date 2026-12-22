using System.Collections.Generic;

public class CphApi
{
    public readonly Dictionary<string, object> Globals = new Dictionary<string, object>();
    public readonly List<string> Broadcasts = new List<string>();
    public readonly List<string> Warnings = new List<string>();

    public T GetGlobalVar<T>(string name, bool persisted = true)
    {
        object value;
        return Globals.TryGetValue(name, out value) ? (T)value : default(T);
    }

    public void SetGlobalVar(string name, object value, bool persisted = true)
    {
        Globals[name] = value;
    }

    public void LogWarn(string message)
    {
        Warnings.Add(message);
    }

    public void WebsocketBroadcastJson(string json)
    {
        Broadcasts.Add(json);
    }
}

public partial class CPHInline
{
    public CphApi CPH = new CphApi();
}
