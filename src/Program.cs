using System;
using System.IO;
using System.Threading;
using System.Windows;
namespace OverlayApp;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        using var single=new Mutex(true,@"Local\CodexOverlay.Desktop.v1",out bool first);
        using var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexOverlay.Restore.v1");
        if(!first){wake.Set();return;}
        try
        {
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var overlay=new Overlay();
            var registration=ThreadPool.RegisterWaitForSingleObject(wake,(_,_)=>{
                if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.InvokeAsync(overlay.Recover);
            },null,Timeout.Infinite,false);
            try{app.Run(overlay);}
            finally{registration.Unregister(null);}
        }
        catch(Exception e)
        {
            MessageBox.Show("실행 중 오류가 발생했습니다.\n"+e.GetBaseException().Message,"Codex Overlay",MessageBoxButton.OK,MessageBoxImage.Error);
        }
        finally{single.ReleaseMutex();}
    }
}
