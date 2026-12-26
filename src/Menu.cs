using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Forms=System.Windows.Forms;

namespace OverlayApp;

internal sealed partial class Overlay
{
    ContextMenu? menu;
    void ShowMenu(bool fromTray)
    {
        if(closing)return;
        if(menu!=null)menu.IsOpen=false;
        menu=CreateMenu(fromTray);
        if(IsVisible&&!state.Passthrough)Activate();
        menu.IsOpen=true;
    }
    void ApplyMenuTheme(ContextMenu menu)
    {
        var theme=prefs.Light?Palette.Day:Palette.Night;
        menu.Resources["Panel"]=theme.Surface;
        menu.Resources["Edge"]=theme.Edge;
        menu.Resources["Ink"]=theme.Ink;
        menu.Resources["Secondary"]=theme.Sub;
        menu.Resources["Hover"]=theme.Faint;
        menu.Resources["Divider"]=theme.Stroke;
        menu.Resources["Off"]=prefs.Light?System.Windows.Media.Brushes.LightSlateGray:System.Windows.Media.Brushes.SlateGray;
    }
    internal ContextMenu CreateMenu(bool fromTray)
    {
        var sheet=new ResourceDictionary{Source=new Uri("pack://application:,,,/MenuTheme.xaml",UriKind.Absolute)};
        var menu=new ContextMenu{
            Placement=PlacementMode.MousePoint,FontSize=13.5,MinWidth=242,
            MaxHeight=SystemParameters.WorkArea.Height-12,FontFamily=Palette.Font,
            Style=(Style)sheet[typeof(ContextMenu)]};
        menu.Resources.MergedDictionaries.Add(sheet);
        ApplyMenuTheme(menu);
        Separator Rule()=>new(){Style=(Style)sheet["Rule"]};
        var itemStyle=(Style)sheet[typeof(MenuItem)];
        var checks=new List<(MenuItem Item,Func<bool> Read)>();
        void RefreshChecks()
        {
            // WPF toggles only the clicked item, even for mutually exclusive choices.
            foreach(var (option,read) in checks)option.IsChecked=read();
        }
        // The hotkey and tray can change click-through while this menu is open.
        menu.Opened+=(_,_)=>passthroughChanged+=RefreshChecks;
        menu.Closed+=(_,_)=>passthroughChanged-=RefreshChecks;
        void Add(string text,Action click,Func<bool>? check=null,ItemsControl? group=null)
        {
            var item=new MenuItem{Header=text,IsChecked=check?.Invoke()??false,IsCheckable=check!=null,
                StaysOpenOnClick=check!=null,Style=itemStyle};
            if(check!=null)checks.Add((item,check));
            item.Click+=(_,e)=>{
                e.Handled=true;
                click();
                if(item.IsCheckable)RefreshChecks();
                prefs.Save();
                Draw();
            };
            (group??menu).Items.Add(item);
        }
        MenuItem Group(string title)
        {
            var group=new MenuItem{Header=title,Style=itemStyle};menu.Items.Add(group);return group;
        }
        if(fromTray)Add("기본 화면으로 복구",Recover);
        Add("한도 새로고침",()=>{if(manual.CurrentCount==0)manual.Release();});
        if(state.Checked is DateTimeOffset stamp)menu.Items.Add(new MenuItem{Header="한도 확인  "+Usage.Kst(stamp.ToUnixTimeSeconds())+" KST",IsEnabled=false,Style=itemStyle});
        menu.Items.Add(Rule());
        Add("밝은 테마",()=>{prefs.Light=!prefs.Light;ApplyMenuTheme(menu);},()=>prefs.Light);
        Add("채팅 제목 숨기기",()=>prefs.HideTitles=!prefs.HideTitles,()=>prefs.HideTitles);
        var opacity=Group("불투명도");
        foreach(int pct in new[]{100,90,80,70,60,50})
            Add(pct+"%",()=>Opacity=prefs.Opacity=pct/100d,()=>Math.Abs(Opacity-pct/100d)<.01,opacity);
        Add("항상 위에 표시",()=>Topmost=prefs.AlwaysOnTop=!prefs.AlwaysOnTop,()=>prefs.AlwaysOnTop);
        Add("위치 고정",()=>prefs.Locked=!prefs.Locked,()=>prefs.Locked);
        Add("오른쪽 위로 이동",()=>{
            var area=Forms.Screen.PrimaryScreen!.WorkingArea;
            prefs.AnchorRight=anchor=area.Right-20;prefs.Top=top=area.Top+20;Place();
        });
        Add(shortcut?"클릭 통과    Ctrl+Alt+F10":"클릭 통과 · 트레이에서 복구",SwitchPass,()=>state.Passthrough);
        var alerts=Group("알림");
        Add("컨텍스트 경고",()=>prefs.ContextAlert=!prefs.ContextAlert,()=>prefs.ContextAlert,alerts);
        foreach(int pct in new[]{70,80,85,90,95})Add("경고 기준 "+pct+"%",()=>prefs.AlertAt=pct,()=>prefs.AlertAt==pct,alerts);
        alerts.Items.Add(Rule());
        Add("주간 잔여량 10% 이하",()=>prefs.UsageAlert=!prefs.UsageAlert,()=>prefs.UsageAlert,alerts);
        Add("초기화권 만료 24시간 전",()=>prefs.TicketAlert=!prefs.TicketAlert,()=>prefs.TicketAlert,alerts);
        Add("작업 완료",()=>prefs.DoneAlert=!prefs.DoneAlert,()=>prefs.DoneAlert,alerts);
        menu.Items.Add(Rule());
        Add(IsVisible?"트레이로 숨기기":"오버레이 표시",()=>{if(IsVisible)Hide();else Recover();});
        Add("종료",Close);
        return menu;
    }
    void Notice(string header,string message)
    {
        if(closing||!tray.Visible)return;
        try{tray.ShowBalloonTip(4500,header,message,Forms.ToolTipIcon.Info);}
        catch(InvalidOperationException){}
    }
    void CheckAccount(AccountInfo next)
    {
        if(prefs.UsageAlert&&next.Weekly?.Used>=90 && state.Account?.Weekly?.Used is not >=90)
            Notice("주간 한도 알림",$"계정 전체 사용률이 {next.Weekly.Used:0.#}%입니다.");
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var date=next.Expiry.FirstOrDefault(t=>t>now);
        if(prefs.TicketAlert && next.Count>0 && date>0&&date-now<=86400 && prefs.LastNotice!=date)
        {
            prefs.LastNotice=date;prefs.Save();
            Notice("초기화권 만료 예정",Usage.Kst(date)+" KST에 만료됩니다.");
        }
    }
    readonly HashSet<string> warned=new();
    void CheckLocal(LocalSnapshot? old,LocalSnapshot next)
    {
        foreach(var c in next.Active)
        {
            if(c.Meter?.Percent<prefs.AlertAt)warned.Remove(c.Id);
            if(prefs.ContextAlert && c.Meter?.Percent>=prefs.AlertAt&&warned.Add(c.Id))
                Notice("컨텍스트 "+c.Meter.Percent+"% 사용",prefs.HideTitles?"진행 중인 작업을 확인하세요.":c.Title);
        }
        if(old==null)return;
        foreach(var done in old.Active.Where(x=>next.Active.All(c=>c.Id!=x.Id)))
        {
            warned.Remove(done.Id);
            if(!prefs.DoneAlert)continue;
            var last=next.Current?.Id==done.Id?next.Current:done;
            if(last.Meter==null)continue;
            var title=prefs.HideTitles?"채팅":last.Title;
            Notice("작업 종료",title+" · 마지막 컨텍스트 "+last.Meter.Percent+"%");
        }
    }
}
