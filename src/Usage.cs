using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
namespace OverlayApp;

internal sealed class Usage:IDisposable
{
    Process? server;
    int sequence;
    readonly object gate=new();
    bool disposed;
    const string Family="OpenAI.Codex_2p2nqsd0c76g0";
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,IntPtr names,ref uint length,IntPtr buffer);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName(string fullName,ref uint length,StringBuilder? path);

    static string Locate()
    {
        uint n=0,len=0;
        GetPackagesByPackageFamily(Family,ref n,IntPtr.Zero,ref len,IntPtr.Zero);
        if(n>0 && len>0)
        {
            var names=Marshal.AllocHGlobal(checked((int)n*IntPtr.Size));
            var buf=Marshal.AllocHGlobal(checked((int)len*2));
            try
            {
                if(GetPackagesByPackageFamily(Family,ref n,names,ref len,buf)==0)
                for(int i=0;i<n;i++)
                {
                    string name=Marshal.PtrToStringUni(Marshal.ReadIntPtr(names,i*IntPtr.Size))!;
                    uint chars=0;
                    GetPackagePathByFullName(name,ref chars,null);
                    if(chars==0) continue;
                    var path=new StringBuilder((int)chars);
                    if(GetPackagePathByFullName(name,ref chars,path)!=0) continue;
                    var cli=Path.Combine(path.ToString(),"app","resources","codex.exe");
                    if(File.Exists(cli)) return cli;
                }
            }
            finally{Marshal.FreeHGlobal(names); Marshal.FreeHGlobal(buf);}
        }
        throw new FileNotFoundException("Codex 데스크톱 앱을 찾지 못했습니다.");
    }

    public static string Kst(long? seconds) => seconds is >0 and <253402268400
        ?DateTimeOffset.FromUnixTimeSeconds(seconds.Value).ToOffset(TimeSpan.FromHours(9)).ToString("MM'/'dd HH:mm"):"시각 미확인";

    internal static AccountInfo Parse(string json)
    {
        using var doc=JsonDocument.Parse(json);
        var obj=doc.RootElement;
        var limits=obj.Get("rateLimitsByLimitId").Get("codex");
        if(limits.ValueKind!=JsonValueKind.Object) limits=obj.Get("rateLimits");
        var ranges=new[]{limits.Get("primary"),limits.Get("secondary")}
            .Where(w=>w.Numeric("usedPercent") is >=0 and <=1000000 && w.Num("windowDurationMins") is >0 and <10000000)
            .Select(w=>new Limit(w.Numeric("usedPercent")!.Value,(int)w.Num("windowDurationMins")!.Value,w.Num("resetsAt")))
            .DistinctBy(w=>w.Minutes).ToArray();
        var credits=obj.Get("rateLimitResetCredits");
        var list=credits.Get("credits");
        var total=credits.Num("availableCount");
        long[] dates=list.ValueKind!=JsonValueKind.Array ? [] : list.EnumerateArray()
            .Where(x=>x.Text("status")=="available" && x.Num("expiresAt") is >0)
            .Select(x=>x.Num("expiresAt")!.Value).Order().ToArray();
        return new(obj.Text("accountId"),ranges.FirstOrDefault(x=>x.Minutes==10080),
            ranges.Where(x=>x.Minutes<10080).ToArray(),total is >=0 and <1000000?(int)total:null,dates);
    }

    static async Task<string> Call(Process p,int id,string method,object? param,CancellationToken ct)
    {
        string line=JsonSerializer.Serialize(new {id,method,@params=param});
        await p.StandardInput.WriteLineAsync(line.AsMemory(),ct);
        while(await p.StandardOutput.ReadLineAsync(ct) is string msg)
        {
            using var doc=JsonDocument.Parse(msg);
            if(doc.RootElement.Num("id")!=id) continue;
            if(doc.RootElement.Get("result").ValueKind!=JsonValueKind.Object) throw new IOException("Codex 요청 실패");
            return doc.RootElement.Get("result").GetRawText();
        }
        throw new IOException("Codex 연결 종료");
    }

    public async Task<AccountInfo> Read(CancellationToken stop)
    {
        using var cts=CancellationTokenSource.CreateLinkedTokenSource(stop);
        cts.CancelAfter(TimeSpan.FromSeconds(18));
        var ct=cts.Token;
        try
        {
            Process p;
            bool init;
            lock(gate)
            {
                ObjectDisposedException.ThrowIf(disposed,this);
                init=server==null||server.HasExited;
                if(init)
                {
                    server?.Dispose();
                    var start=new ProcessStartInfo(Locate(),"app-server --listen stdio://"){
                        UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                        RedirectStandardError=true,StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,
                        WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)};
                    server=Process.Start(start)??throw new IOException("Codex 연결 실패");
                    server.BeginErrorReadLine();
                }
                p=server!;
            }
            if(init)
            {
                await Call(p,++sequence,"initialize",new {clientInfo=new {name="codex_usage_overlay",title="Codex Overlay",version=typeof(Usage).Assembly.GetName().Version?.ToString(3)},capabilities=new {experimentalApi=true}},ct);
                await p.StandardInput.WriteLineAsync("""{"method":"initialized","params":{}}""");
            }
            var result=Parse(await Call(p,++sequence,"account/rateLimits/read",null,ct));
            if(result.Weekly==null && result.Short.Length==0) throw new IOException("한도 제공 안 됨");
            return result;
        }
        catch {CloseServer();throw;}
    }
    void CloseServer()
    {
        lock(gate)
        {
            if(server==null)return;
            try{server.StandardInput.Close();if(!server.WaitForExit(900)) server.Kill();}
            catch(Exception){ }
            server.Dispose();server=null;
        }
    }
    public void Dispose(){lock(gate)disposed=true;CloseServer();}
}
