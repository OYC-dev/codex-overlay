using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace OverlayApp;

internal record SessionEvent(string Kind,string? Id=null,long At=0,Meter? Meter=null,double? Used=null,long? Reset=null,string? Model=null,long Capacity=0);

internal static class SessionEvents
{
    static SessionEvent? Decode(ReadOnlyMemory<byte> data)
    {
        var s=data.Span;
        if(!s.StartsWith("{"u8) || (s.IndexOf("\"token_count\""u8)<0 && s.IndexOf("\"task_started\""u8)<0
            && s.IndexOf("\"task_complete\""u8)<0 && s.IndexOf("\"turn_aborted\""u8)<0
            && s.IndexOf("\"context_compacted\""u8)<0 && s.IndexOf("\"compacted\""u8)<0
            && s.IndexOf("\"turn_context\""u8)<0))return null;
        try
        {
            using var doc=JsonDocument.Parse(data);
            var root=doc.RootElement;
            var p=root.Get("payload");
            string? type=root.Text("type");
            if(type=="compacted")return new("context_compacted");
            if(type=="turn_context")return new(type,Model:p.Text("model"));
            if(type!="event_msg")return null;
            switch(p.Text("type"))
            {
                case "task_started":return new("task_started",p.Text("turn_id"),p.Num("started_at")??0,Capacity:p.Num("model_context_window")??0);
                case "task_complete":return new("task_complete",p.Text("turn_id"),p.Num("completed_at")??0);
                case "context_compacted":return new("context_compacted");
                case "turn_aborted":return new("turn_aborted");
                case "token_count" when LocalData.MeterFrom(p) is Meter meter:
                    var rates=p.Get("rate_limits");
                    var week=rates.Get("primary");
                    if(week.Num("window_minutes")!=10080)week=rates.Get("secondary");
                    if(week.Num("window_minutes")!=10080)week=default;
                    return new("token_count",Meter:meter,Used:week.Numeric("used_percent"),Reset:week.Num("resets_at"));
                default:return null;
            }
        }catch(JsonException){return null;}
    }

    // Skip large assets and tool output without ever constructing a string for the line.
    public static IEnumerable<SessionEvent> Scan(Stream stream,long start)
    {
        stream.Position=start;
        byte[] chunk=ArrayPool<byte>.Shared.Rent(32768),line=ArrayPool<byte>.Shared.Rent(65536);
        try
        {
            int fill=0,n;
            bool skip=start!=0;
            while((n=stream.Read(chunk,0,chunk.Length))>0)
            {
                for(int i=0;i<n;)
                {
                    int end=Array.IndexOf(chunk,(byte)'\n',i,n-i);
                    int size=(end<0?n:end)-i;
                    if(size+fill>line.Length)skip=true;
                    if(!skip){Buffer.BlockCopy(chunk,i,line,fill,size);fill+=size;}
                    if(end<0)break;
                    if(!skip && Decode(line.AsMemory(0,fill)) is {} e)yield return e;
                    skip=false;fill=0;i=end+1;
                }
            }
            if(!skip&&fill>0&&Decode(line.AsMemory(0,fill)) is {} last)yield return last;
        }
        finally{ArrayPool<byte>.Shared.Return(chunk,true);ArrayPool<byte>.Shared.Return(line,true);}
    }
}
