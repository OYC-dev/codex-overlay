using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OverlayApp;
internal record ThreadFile(string Id,string Name,string Model,string Path);

internal sealed class LocalData
{
    internal static readonly string Home=Path.GetFullPath(Environment.GetEnvironmentVariable("CODEX_HOME") is { Length: >0 } h
        ?h:Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"));
    readonly Dictionary<string,(long Size,SessionEvent? Value)> cache=new();
    internal static string? Route(string json)
    {
        try{
            using var doc=JsonDocument.Parse(json);
            var v=doc.RootElement;
            var route=v.ValueKind==JsonValueKind.String?v.GetString():v.Text("route");
            if(route!=null && route.StartsWith("/local/",StringComparison.Ordinal) &&
                Guid.TryParseExact(route[7..].Split('?','#')[0],"D",out var id)) return id.ToString();
        }catch(JsonException){}
        return null;
    }
    static string? Selected()
    {
        using var ui=new Sql(Path.Combine(Home,".codex-global-state.sqlite"));
        var routes=ui.Rows("SELECT value FROM settings WHERE key='desktop-last-route-v1'");
        if(routes.Count==1)return Route(routes[0][0]);
        // Multiple saved app profiles cannot safely be ordered by recency.
        return null;
    }
    static string? SafePath(string path)
    {
        if(path.StartsWith(@"\\?\",StringComparison.Ordinal))path=path[4..];
        if(!Path.IsPathFullyQualified(path)||!path.EndsWith(".jsonl",StringComparison.OrdinalIgnoreCase))return null;
        path=Path.GetFullPath(path);
        return path.StartsWith(Path.Combine(Home,"sessions")+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?path:null;
    }
    static ThreadFile? Row(string[] r)
    {
        if(SafePath(r[3]) is not { } p)return null;
        return new ThreadFile(r[0],string.IsNullOrWhiteSpace(r[1])?"채팅 "+r[0][..Math.Min(8,r[0].Length)]:r[1],r[2],p);
    }
    internal static bool InScope(string? owner,string? selectedOwner,string? selected,string? creator)
    {
        var expected=owner??(selected!=null?selectedOwner:null);
        return !string.IsNullOrEmpty(expected) && creator==expected;
    }
    internal static ThreadFile[] Threads(string? account,string? selected,out bool known)
    {
        using var state=new Sql(Path.Combine(Home,"state_5.sqlite"));
        string? selectedAccount=selected==null?null:state.Rows("SELECT creator_account_id FROM threads WHERE id=?1",selected).FirstOrDefault()?[0];
        known=!string.IsNullOrEmpty(account??selectedAccount);
        return state.Rows("""
            SELECT id,name,model,rollout_path,creator_account_id FROM threads
            WHERE archived=0 AND originator='Codex Desktop' AND source NOT LIKE '%subagent%'
            ORDER BY updated_at DESC
            """).Where(r=>InScope(account,selectedAccount,selected,r[4]) ||
                r[0]==selected && (string.IsNullOrEmpty(r[4])||account==null))
                .Select(Row).OfType<ThreadFile>().ToArray();
    }
    static Dictionary<string,string> Running()
    {
        using var turns=new Sql(Path.Combine(Home,"thread_history_1.sqlite"));
        return turns.Rows("""
          SELECT t.thread_id,t.turn_id FROM thread_turns t WHERE t.status='inProgress'
          AND NOT EXISTS(SELECT 1 FROM thread_turns n WHERE n.thread_id=t.thread_id AND n.started_at>t.started_at)
          """).DistinctBy(r=>r[0]).ToDictionary(r=>r[0],r=>r[1]);
    }

    internal static FileStream Open(string file)=>new(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete,65536,FileOptions.SequentialScan);
    // Only parse token counters, never user messages or tool results.
    internal static Meter? MeterFrom(JsonElement payload)
    {
        var info=payload.Get("info");
        if(info.Get("last_token_usage").Num("total_tokens") is not long n || n<0 ||
            info.Num("model_context_window") is not long capacity || capacity<=0)return null;
        return new Meter(n,capacity);
    }
    SessionEvent? Last(ThreadFile t)
    {
        try
        {
            using var file=Open(t.Path);
            long len=file.Length;
            if(cache.TryGetValue(t.Id,out var saved) && saved.Size==len)return saved.Value;
            SessionEvent? last=null;
            for(long range=256*1024; ; range*=4)
            {
                bool reset=false;
                foreach(var e in SessionEvents.Scan(file,Math.Max(0,len-range)))
                {
                    if(e.Kind=="context_compacted"){last=null;reset=true;}
                    if(e.Meter!=null)last=e;
                }
                if(last!=null||reset||range>=len||range>=64*1024*1024)break;
            }
            cache[t.Id]=(len,last);
            return last;
        }
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
    }

    public LocalSnapshot Read(string? account)
    {
        var selected=Selected();
        var running=Running();
        Chat? current=null;
        var tasks=new List<Chat>();
        var files=Threads(account,selected,out var known);
        foreach(var t in files)
        {
            bool busy=running.TryGetValue(t.Id,out string? turn);
            if(t.Id!=selected && !busy) continue;
            var last=Last(t);
            var chat=new Chat(t.Id,t.Name,t.Model,busy,last?.Meter,turn,last?.Used);
            if(t.Id==selected)current=chat;
            if(busy)tasks.Add(chat);
        }
        return new(current,tasks.ToArray(),known);
    }
}
