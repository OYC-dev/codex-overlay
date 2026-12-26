using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;
namespace OverlayApp;

internal sealed partial class Overlay:Window
{
    readonly Preferences prefs;
    readonly DisplayState state=new();
    readonly CancellationTokenSource shutdown=new();
    readonly Forms.NotifyIcon tray;
    readonly Drawing.Icon trayIcon;
    readonly Usage usage=new();
    readonly LocalData local=new();
    readonly History history=new();
    readonly SemaphoreSlim manual=new(0,1);
    const int KeyId=5194;
    IntPtr hwnd;
    bool shortcut,dragging,queued;
    int anchor,top;
    string? loadingOwner;
    bool closing;
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h,int id);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr hwnd,int index,int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Bounds b);
    [StructLayout(LayoutKind.Sequential)] struct Bounds{public int Left,Top,Right,Bottom;}
    public Overlay(Preferences? preferences=null)
    {
        prefs=preferences??Preferences.Load();
        Title="Codex Overlay";
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        ShowInTaskbar=Environment.GetCommandLineArgs().Contains("--taskbar");
        ShowActivated=false;Topmost=prefs.AlwaysOnTop;ResizeMode=ResizeMode.NoResize;
        SizeToContent=SizeToContent.WidthAndHeight;WindowStartupLocation=WindowStartupLocation.Manual;
        Opacity=prefs.Opacity;
        trayIcon=Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??Drawing.SystemIcons.Application;
        tray=new Forms.NotifyIcon{Icon=trayIcon,Text="Codex Overlay · 두 번 클릭하면 복구"};
        tray.MouseClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Right) Dispatcher.InvokeAsync(()=>ShowMenu(true));};
        tray.MouseDoubleClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left)Dispatcher.InvokeAsync(Recover);};
        var work=Forms.Screen.PrimaryScreen!.WorkingArea;
        anchor=prefs.AnchorRight??work.Right-20;
        top=prefs.Top??work.Top+20;
        Left=SystemParameters.WorkArea.Right-350;Top=SystemParameters.WorkArea.Top+20;
        SourceInitialized+=(_,_)=>{
            hwnd=new WindowInteropHelper(this).Handle;
            HwndSource.FromHwnd(hwnd).AddHook(Messages);
            shortcut=RegisterHotKey(hwnd,KeyId,0x4003,0x79); // Ctrl+Alt+F10
            if(!ShowInTaskbar) SetWindowLongW(hwnd,-20,GetWindowLongW(hwnd,-20)|0x80);
        };
        Loaded+=(_,_)=>{
            tray.Visible=true;
            Place();
            _=RefreshAccount(shutdown.Token);
            _=RefreshLocal(shutdown.Token);
            _=RefreshHistory(shutdown.Token);
        };
        SizeChanged+=(_,_)=>{if(!dragging)Place();};
        MouseRightButtonUp+=(_,e)=>{e.Handled=true;ShowMenu(false);};
        MouseLeftButtonDown+=(_,e)=>{
            if(prefs.Locked||state.Passthrough)return;
            if(e.OriginalSource is DependencyObject original)
                for(DependencyObject? parent=original;parent is Visual;parent=VisualTreeHelper.GetParent(parent))
                    if(parent is Button or System.Windows.Controls.Primitives.ScrollBar)return;
            if(e.ClickCount==2){Navigate(state.Mode=='B'?ActionId.Minimize:ActionId.Restore);return;}
            dragging=true;
            try{DragMove();}catch(InvalidOperationException){}
            finally{dragging=false;}
            if(GetWindowRect(hwnd,out var b))
            {
                prefs.AnchorRight=anchor=b.Right;prefs.Top=top=b.Top;prefs.Save();
            }
            Draw();
        };
        Closed+=(_,_)=>{
            closing=true;shutdown.Cancel();
            if(shortcut)UnregisterHotKey(hwnd,KeyId);
            tray.Visible=false;tray.Dispose();trayIcon.Dispose();
            usage.Dispose();
        };
        Draw();
    }
    IntPtr Messages(IntPtr h,int message,IntPtr w,IntPtr l,ref bool handled)
    {
        if(message==0x312 && w.ToInt32()==KeyId)
        {
            handled=true;
            Dispatcher.InvokeAsync(()=>{ if(!IsVisible||state.Passthrough)Recover();else SwitchPass(); });
        }
        if(message is 0x7e or 0x2e0 or 0x1a)Dispatcher.InvokeAsync(Place);
        return IntPtr.Zero;
    }
    event Action? passthroughChanged;
    void SwitchPass()
    {
        state.Passthrough=!state.Passthrough;
        SetWindowLongW(hwnd,-20,Position.ClickThroughStyle(state.Passthrough,GetWindowLongW(hwnd,-20)));
        if((GetWindowLongW(hwnd,-20)&0x20)==0)state.Passthrough=false;
        passthroughChanged?.Invoke();
        Draw();
    }
    public void Recover()
    {
        if(closing)return;
        if(state.Passthrough)SwitchPass();
        if(!IsVisible)Show();
        state.Mode='B';Topmost=prefs.AlwaysOnTop;
        if(!Topmost)Activate();
        Draw();
    }
    void Place()
    {
        if(hwnd==IntPtr.Zero||closing||dragging||!GetWindowRect(hwnd,out var b))return;
        var area=Forms.Screen.FromPoint(new Drawing.Point(anchor-2,top+2)).WorkingArea;
        var (x,y)=Position.Keep(anchor,top,b.Right-b.Left,b.Bottom-b.Top,area.Left,area.Top,area.Right,area.Bottom);
        if(x!=b.Left||y!=b.Top)SetWindowPos(hwnd,IntPtr.Zero,x,y,0,0,0x15); // no resize, z change or activation
    }
    void Navigate(ActionId id)
    {
        if(id==ActionId.Menu){ShowMenu(false);return;}
        if(id==ActionId.ToggleTickets)state.Expanded=!state.Expanded;
        state.Mode=Layout.Next(state.Mode,id);
        Draw();
    }
    void Draw()
    {
        if(closing||dragging||queued)return;
        queued=true;
        Dispatcher.InvokeAsync(()=>{
            queued=false;
            if(closing||dragging)return;
            var scroll=Content is DependencyObject previous?FindScroll(previous)?.VerticalOffset:0;
            var root=new Views(prefs,state,Navigate).Build();
            var area=Forms.Screen.FromPoint(new Drawing.Point(anchor-2,top+2)).WorkingArea;
            double max=area.Height/VisualTreeHelper.GetDpi(this).DpiScaleY-12;
            root.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            if(root.DesiredSize.Height>max) Content=new Viewbox{Child=root,Height=Math.Max(180,max),Stretch=Stretch.Uniform};
            else Content=root;
            if(scroll>0)FindScroll(root)?.ScrollToVerticalOffset(scroll.Value);
            UpdateLayout();Place();
        },System.Windows.Threading.DispatcherPriority.Render);
    }
    static ScrollViewer? FindScroll(DependencyObject d)
    {
        if(d is ScrollViewer s)return s;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(d);i++)
            if(FindScroll(VisualTreeHelper.GetChild(d,i)) is ScrollViewer v)return v;
        return null;
    }
    async Task RefreshAccount(CancellationToken ct)
    {
        while(!ct.IsCancellationRequested)
        {
            try
            {
                var next=await Task.Run(()=>usage.Read(ct),ct);
                if(closing)return;
                if(next.Account!=loadingOwner)
                {
                    loadingOwner=next.Account;state.Snapshot=null;state.Estimates.Clear();state.Expanded=false;
                }
                CheckAccount(next);
                state.Account=next;state.AccountError=null;state.Checked=DateTimeOffset.Now;
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(Exception ex)
            {
                state.AccountError=ex is System.IO.FileNotFoundException?"Codex 앱 확인 필요":state.Checked==null?"한도 조회 실패 · 로그인 확인":"한도 갱신 지연";
                if(state.Account!=null && state.Account.Weekly?.Reset<=DateTimeOffset.UtcNow.ToUnixTimeSeconds())
                    state.Account=null;
            }
            Draw();
            try{await manual.WaitAsync(TimeSpan.FromSeconds(30),ct);}catch(OperationCanceledException){return;}
        }
    }
    async Task RefreshLocal(CancellationToken ct)
    {
        int errors=0;
        while(!ct.IsCancellationRequested)
        {
            try
            {
                var account=loadingOwner;
                var next=await Task.Run(()=>local.Read(account),ct);
                if(closing)return;
                if(loadingOwner!=account)continue;
                errors=0;
                var old=state.Snapshot;
                if(manual.CurrentCount==0 && next.Active.Any(c=>state.ShouldSync(c.WeeklySignal,DateTimeOffset.UtcNow)))manual.Release();
                if(state.LocalError!=null||old==null||old.Known!=next.Known||next.Current!=old.Current||!old.Active.SequenceEqual(next.Active))
                {
                    if(state.LocalError==null)CheckLocal(old,next);
                    state.LocalError=null;state.Snapshot=next;
                    foreach(var id in state.Estimates.Keys.Where(k=>!next.Active.Any(x=>x.Id==k)).ToArray())state.Estimates.Remove(id);
                    Draw();
                }
            }
            catch(OperationCanceledException) when(ct.IsCancellationRequested){return;}
            catch(Exception)
            {
                if(++errors==2)
                {
                    state.LocalError="채팅 정보 확인 불가 · Codex 앱을 확인하세요";
                    state.Snapshot=null;state.Estimates.Clear();Draw();
                }
            }
            try{await Task.Delay(errors==0?650:2500,ct);}catch(OperationCanceledException){return;}
        }
    }
    async Task RefreshHistory(CancellationToken ct)
    {
        Chat[]? previous=null;
        while(!ct.IsCancellationRequested)
        {
            try
            {
                var data=state.Snapshot;
                var owner=loadingOwner;
                if(data!=null&&owner!=null&&(previous==null||!data.Active.SequenceEqual(previous)))
                {
                    var forecasts=await Task.Run(()=>history.Evaluate(data,owner,ct),ct);
                    if(owner==loadingOwner && state.Snapshot!=null && data.Active.SequenceEqual(state.Snapshot.Active))
                    {
                        state.EstimatedAt=data.Active;state.Estimates=forecasts;previous=data.Active;Draw();
                    }
                }
            }
            catch(OperationCanceledException){return;}
            catch(Exception){state.Estimates.Clear();Draw();}
            try{await Task.Delay(previous==null?1200:2600,ct);}catch(OperationCanceledException){return;}
        }
    }
}
