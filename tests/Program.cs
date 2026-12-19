using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using OverlayApp;

internal static class Checks
{
    static int checks;
    public static void Test(bool b, string explanation)
    {
        if(!b) throw new Exception(explanation);
        checks++;
    }
    [STAThread]
    public static void Main(string[] args)
    {
        var id = Guid.NewGuid().ToString();
        Test(LocalData.Route(JsonSerializer.Serialize("/local/"+id))==id,"string route");
        Test(LocalData.Route(JsonSerializer.Serialize(new {route="/local/"+id,row=new {}}))==id,"sidebar route");
        Test(LocalData.Route("\"/settings\"")==null,"non-chat is not last active");
        Test(LocalData.Route("\"/local/../../\"")==null,"invalid thread");
        Test(!LocalData.InScope(null,null,null,"different"),"no global fallback for unknown owner");
        Test(LocalData.InScope(null,"me","this","me"),"same owner as selection before sync");
        Test(!LocalData.InScope("second","first","this","first"),"exclude previous account after switch");
        var a=Usage.Parse("""{"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":12,"windowDurationMins":300},"secondary":{"usedPercent":45,"windowDurationMins":10080,"resetsAt":1906848000}}},"rateLimitResetCredits":{"availableCount":3,"credits":[{"status":"available","expiresAt":1907204400},{"status":"used","expiresAt":1906900000},{"status":"available","expiresAt":1907204300}]}}""");
        Test(a.Weekly?.Used==45 && a.Short.Single().Minutes==300,"weekly can be secondary");
        Test(a.Count==3 && a.Expiry.SequenceEqual(new long[]{1907204300,1907204400}),"total is authoritative, sort available only");
        var empty=Usage.Parse("""{"rateLimits":{"primary":{"windowDurationMins":10080}}}""");
        Test(empty.Weekly==null && empty.Count==null && empty.Short.Length==0,"missing data");
        Test(Usage.Parse("""{"rateLimits":{"primary":{"windowDurationMins":10080,"usedPercent":0}},"rateLimitResetCredits":{"availableCount":0}}""").Count==0,"zero credits");
        Test(Usage.Kst(1907204400)=="06/09 12:00","KST");
        Test(new Meter(96000,300000).Percent==32,"context not cumulative");
        var clock=DateTimeOffset.UtcNow;
        var dueState=new DisplayState{Account=a,Checked=clock};
        Test(dueState.ShouldSync(46,clock.AddSeconds(8)),"new quota signal triggers a read");
        Test(!dueState.ShouldSync(45,clock.AddSeconds(8))&&!dueState.ShouldSync(46,clock.AddSeconds(1)),"no redundant requests");
        Test(!dueState.ShouldSync(44,clock.AddSeconds(8)),"ignore old lower usage");
        var c=new Chat(id,"x","test",true,new Meter(96000,300000));
        Test(new LocalSnapshot(c,[c,c with { Id="z" },c with {Id="z"}]).Others.Length==1,"one row per thread");
        var sample = new Trace("astra",1000,100,112,[new PointSample(300,40,180),new PointSample(420,42,180)]);
        var history=Enumerable.Repeat(sample,10).ToArray();
        var live=new Meter(330,1000);
        var forecast=Forecast.Predict(live,1,history,false);
        Test(forecast.Upper==45 && forecast.Cost.Contains("2%p"),"use remaining growth at same stage");
        Test(Forecast.Predict(live,1,history,true).Cost=="추정 보류","parallel use is not attributable");
        Test(Forecast.Predict(live,1,[sample],false).Upper==null,"insufficient sample");
        Test(Forecast.Predict(new Meter(890,1000),1,history,false).Context.Contains("압축"),"compression risk");
        var reset=sample with { Points=[new PointSample(300,40,180),new PointSample(420,2,205)] };
        Test(Forecast.Predict(live,1,Enumerable.Repeat(reset,10),false).Cost=="추정 보류","reset breaks estimate");
        var blank=new DisplayState();
        blank.Estimates[id]=forecast;
        Test(blank.Estimate(c with {Meter=null}).Upper==null,"no forecast when context was compacted");
        Test(blank.Estimate(c with {Meter=new Meter(50,1000)}).Upper==null,"reject outdated prediction at a new reading");
        var mixed=sample with {Overlap=true};
        var mixedEstimate=Forecast.Predict(live,1,Enumerable.Repeat(mixed,10),false);
        Test(mixedEstimate.Upper==45&&mixedEstimate.Cost=="추정 보류","concurrent historical turns exclude cost only");
        using(var stream=new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(
            new string('x',4000000)+"\n"+"""{"type":"event_msg","payload":{"type":"token_count","info":{"last_token_usage":{"total_tokens":123},"model_context_window":4000}}}"""+"\n{\"type\":\"event_msg\"")))
        {
            var start=GC.GetAllocatedBytesForCurrentThread();
            var events=SessionEvents.Scan(stream,0).ToList();
            Test(events.Count==1&&events[0].Meter?.Tokens==123,"large irrelevant line and partial tail");
            Test(GC.GetAllocatedBytesForCurrentThread()-start<2000000,"bounded event memory");
        }
        Test(Layout.Next(Layout.B,ActionId.Minimize)==Layout.A,"collapse");
        Test(Layout.Next(Layout.A,ActionId.Restore)==Layout.B,"restore");
        Test(Layout.Next(Layout.B,ActionId.All)==Layout.C,"expand");
        Test(Layout.Next(Layout.C,ActionId.Restore)==Layout.B,"return");
        Test(Position.Keep(900,40,300,400,0,0,1000,700)==(600,40),"right anchor");
        Test(Position.Keep(2300,990,300,400,0,0,1000,700)==(700,300),"recover missing monitor");
        Test(Position.Keep(-50,50,300,400,-1600,0,0,900)==(-350,50),"left monitor");
        Test(!Position.ClickThroughStyle(false,0x80020).Equals(0x80020) && Position.ClickThroughStyle(true,0x80000)==0x80020,"reversible click through");
        if(args.Contains("--render")) RenderCheck.Run();
        if(args.Contains("--window")) WindowCheck.Run();
        if(args.Contains("--live")) Live().GetAwaiter().GetResult();
        Console.WriteLine($"PASS {checks} checks");
    }
    static async Task Live()
    {
        using var server=new Usage();
        var limits=await server.Read(CancellationToken.None);
        Test(limits.Weekly!=null,"official account window");
        var local=new LocalData();
        var snap=local.Read(limits.Account);
        Console.WriteLine($"Account {limits.Weekly!.Used}% tickets {limits.Count} expires {string.Join(",",limits.Expiry.Select(x=>Usage.Kst(x)))}");
        Console.WriteLine($"Selected={snap.Current?.Id==Environment.GetEnvironmentVariable("CODEX_THREAD_ID")} running={snap.Current?.Running} tokens={snap.Current?.Meter?.Tokens}/{snap.Current?.Meter?.Capacity} other={snap.Others.Length}");
        Test(snap.Current?.Meter!=null,"selected metrics");
        var predictions=new History().Evaluate(snap,limits.Account,CancellationToken.None);
        Console.WriteLine($"History evaluation: {predictions.Count} active forecasts or holds");
    }
}
