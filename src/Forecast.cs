using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace OverlayApp;

internal record PointSample(long Tokens,double? Usage,long? Reset);
internal record Trace(string Model,long Capacity,long Start,long End,List<PointSample> Points,bool Overlap=false,string? Id=null);
internal record Forecast(string Context,string Cost,int? Upper=null,string? Detail=null)
{
    public static readonly Forecast Pending=new("기록 부족","추정 보류");
    public static Forecast Predict(Meter now,int step,IEnumerable<Trace> source,bool concurrent)
    {
        if(now.Percent>=85) return new("압축 가능","추정 보류");
        if(step<1)return Pending;
        // Compare the remaining portion at the same model-call index, not whole conversations.
        var similar=source.Where(x=>x.Capacity==now.Capacity && x.Points.Count>=step)
            .Select(x=>(at:x.Points[step-1],last:x.Points[^1],x.Overlap))
            .Where(x=>x.last.Tokens>=x.at.Tokens && Math.Abs(x.at.Tokens-now.Tokens)<=now.Capacity*.40).ToArray();
        if(similar.Length<6)return Pending;
        var growth=similar.Select(s=>100d*(s.last.Tokens-s.at.Tokens)/now.Capacity).Order().ToArray();
        int low=(int)Math.Floor(100d*now.Tokens/now.Capacity+growth[(int)(.2*(growth.Length-1))]);
        int high=(int)Math.Ceiling(100d*now.Tokens/now.Capacity+growth[(int)Math.Ceiling(.85*(growth.Length-1))]);
        var cost="추정 보류";
        if(!concurrent)
        {
            var deltas=similar.Where(s=>!s.Overlap&&s.at.Reset>0&&s.at.Reset==s.last.Reset&&s.last.Usage>=s.at.Usage)
                .Select(s=>s.last.Usage!.Value-s.at.Usage!.Value).Order().ToArray();
            // A flat rounded account percentage does not establish zero marginal usage.
            if(deltas.Length>=8 && deltas.Count(d=>d>0)>=3)
            {
                double a=deltas[(int)(.2*(deltas.Length-1))],b=deltas[(int)Math.Ceiling(.85*(deltas.Length-1))];
                if(b>0&&b<=10)cost=a==b?$"약 {b:0.##}%p":$"{a:0.##}~{b:0.##}%p";
            }
        }
        string detail=$"같은 모델의 과거 요청 {similar.Length}건에 근거한 추정입니다. 다른 기기의 동시 사용은 구분할 수 없습니다.";
        if(high>=95)return new("압축 가능",cost,null,detail);
        if(high<=now.Percent)return new("추정 보류",cost,null,detail);
        return new($"{Math.Max(now.Percent,low)}~{high}%",cost,high,detail);
    }
}

internal sealed class History
{
    readonly Dictionary<string,(long Size,List<Trace> Done,int Stage)> cache=new();
    string? owner;
    static (List<Trace> Done,int Stage) Load(ThreadFile t,CancellationToken ct)
    {
        using var stream=LocalData.Open(t.Path);
        // Bound historical IO per thread, ignore partial requests at the beginning.
        List<Trace> done=[];
        Trace? turn=null;
        foreach(var e in SessionEvents.Scan(stream,Math.Max(0,stream.Length-6*1024*1024)))
        {
            ct.ThrowIfCancellationRequested();
            switch(e.Kind)
            {
                case "turn_context" when e.Model!=null && e.Model!=t.Model:
                case "context_compacted":
                case "turn_aborted":turn=null;break;
                case "task_started":turn=new(t.Model,e.Capacity,e.At,0,[],Id:e.Id);break;
                case "task_complete":
                    if(turn!=null && turn.Id==e.Id && turn.Points.Count>0 && e.At>=turn.Start)
                        done.Add(turn with {End=e.At});
                    turn=null;break;
                case "token_count" when turn!=null && e.Meter is Meter meter:
                    if(turn.Capacity==0)turn=turn with {Capacity=meter.Capacity};
                    if(turn.Capacity!=meter.Capacity){turn=null;break;}
                    if(turn.Points.Count==0||turn.Points[^1].Tokens!=meter.Tokens)
                        turn.Points.Add(new(meter.Tokens,e.Used,e.Reset));
                    break;
            }
        }
        return (done,turn?.Points.Count??0);
    }

    public Dictionary<string,Forecast> Evaluate(LocalSnapshot snapshot,string? account,CancellationToken ct)
    {
        if(owner!=account){owner=account;cache.Clear();}
        if(snapshot.Active.Length==0)return [];
        var threads=LocalData.Threads(account,null,out _).Where(x=>snapshot.Active.Any(a=>a.Model==x.Model))
            .OrderByDescending(x=>snapshot.Active.Any(a=>a.Id==x.Id)).Take(18).ToArray();
        foreach(var old in cache.Keys.Except(threads.Select(x=>x.Id)).ToArray())cache.Remove(old);
        foreach(var file in threads)
        {
            ct.ThrowIfCancellationRequested();
            try{
                using var f=LocalData.Open(file.Path);
                long size=f.Length;
                if(cache.TryGetValue(file.Id,out var last)&&last.Size==size)continue;
                var data=Load(file,ct);
                cache[file.Id]=(size,data.Done,data.Stage);
            }
            catch(IOException){cache.Remove(file.Id);}
            catch(UnauthorizedAccessException){cache.Remove(file.Id);}
        }
        // Exclude any overlapping local work, including other models, aborted tasks and child agents.
        using var turns=new Sql(Path.Combine(LocalData.Home,"thread_history_1.sqlite"));
        var spans=turns.Rows("SELECT turn_id,started_at,completed_at FROM thread_turns WHERE started_at IS NOT NULL")
            .Select(r=>(Id:r[0],Start:long.Parse(r[1]),End:long.TryParse(r[2],out var end)?end:long.MaxValue))
            .ToArray();
        var known=spans.Select(x=>x.Id).ToHashSet();
        var samples=cache.Values.SelectMany(x=>x.Done).Where(x=>x.Start>0&&x.Id!=null).DistinctBy(x=>x.Id)
            .Select(x=>x with {Overlap=!known.Contains(x.Id!)||spans.Any(o=>o.Id!=x.Id && o.Start<x.End && x.Start<o.End)}).ToArray();
        Dictionary<string,Forecast> result=[];
        foreach(var a in snapshot.Active)
        {
            if(a.Model.Length==0||a.Meter==null||!cache.TryGetValue(a.Id,out var data))continue;
            result[a.Id]=Forecast.Predict(a.Meter,data.Stage,samples.Where(x=>x.Model==a.Model),snapshot.Active.Length>1);
        }
        return result;
    }
}
