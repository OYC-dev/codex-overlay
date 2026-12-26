using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Threading;
using OverlayApp;

static class WindowCheck
{
    static MenuItem Item(ItemsControl parent,string header)=>
        parent.Items.OfType<MenuItem>().Single(i=>Equals(i.Header,header));
    static async Task Click(MenuItem item)
    {
        // Raising Click directly skips WPF's check and menu dismissal logic.
        ((IInvokeProvider)new MenuItemAutomationPeer(item)).Invoke();
        await Dispatcher.Yield(DispatcherPriority.Background);
    }
    static async Task CheckSettings(Overlay window,string path,ContextMenu menu)
    {
        var pin=Item(menu,"항상 위에 표시");
        Checks.Test(pin.IsChecked,"legacy settings keep pin enabled");
        Checks.Test(pin.ApplyTemplate() && pin.Template.FindName("SwitchTrack",pin) is Border,"pin has a visible switch");
        window.Activate();
        menu.IsOpen=true;
        await Dispatcher.Yield(DispatcherPriority.Background);
        await Click(pin);
        Checks.Test(menu.IsOpen&&!pin.IsChecked&&!window.Topmost,"unpin keeps the settings menu open");
        Checks.Test(!Item(window.CreateMenu(true),"항상 위에 표시").IsChecked,"tray reflects unpin");
        Checks.Test(!Preferences.Load(path).AlwaysOnTop && Preferences.Load(path).Locked,"unpin saved independently from dragging lock");
        await Click(Item(menu,"위치 고정"));
        Checks.Test(menu.IsOpen&&!Preferences.Load(path).Locked,"change a second setting in the same menu");
        await Click(Item(menu,"채팅 제목 숨기기"));
        Checks.Test(menu.IsOpen&&Preferences.Load(path).HideTitles,"hide titles without closing");
        await Click(Item(menu,"밝은 테마"));
        Checks.Test(menu.IsOpen&&menu.Background==Palette.Day.Surface&&pin.Foreground==Palette.Day.Ink,"open menu follows theme");

        var opacity=Item(menu,"불투명도");
        opacity.IsSubmenuOpen=true;
        await Dispatcher.Yield(DispatcherPriority.Background);
        await Click(Item(opacity,"80%"));
        Checks.Test(menu.IsOpen&&opacity.IsSubmenuOpen&&window.Opacity==.8&&!Item(opacity,"100%").IsChecked,"switch opacity in place");
        await Click(Item(opacity,"80%"));
        Checks.Test(Item(opacity,"80%").IsChecked&&Preferences.Load(path).Opacity==.8,"reselecting opacity keeps it checked");
        opacity.IsSubmenuOpen=false;
        var alerts=Item(menu,"알림");
        alerts.IsSubmenuOpen=true;
        await Dispatcher.Yield(DispatcherPriority.Background);
        await Click(Item(alerts,"컨텍스트 경고"));
        await Click(Item(alerts,"경고 기준 90%"));
        var saved=Preferences.Load(path);
        Checks.Test(menu.IsOpen&&alerts.IsSubmenuOpen&&saved.ContextAlert&&saved.AlertAt==90,"edit multiple alerts in place");
        Checks.Test(Item(alerts,"컨텍스트 경고").IsChecked&&Item(alerts,"경고 기준 90%").IsChecked
            &&!Item(alerts,"경고 기준 85%").IsChecked,"threshold only replaces the previous threshold");
        await Click(Item(alerts,"컨텍스트 경고"));
        alerts.IsSubmenuOpen=false;
        var pass=menu.Items.OfType<MenuItem>().Single(i=>i.Header is string text&&text.StartsWith("클릭 통과"));
        await Click(pass);
        Checks.Test(menu.IsOpen&&pass.IsChecked,"click-through leaves the menu usable");
        window.Recover();
        await Dispatcher.Yield(DispatcherPriority.Background);
        Checks.Test(menu.IsOpen&&!pass.IsChecked,"recovery updates the open click-through switch");
        await Click(Item(menu,"한도 새로고침"));
        Checks.Test(!menu.IsOpen,"one-shot command dismisses menu");
    }
    public static void Run()
    {
        var app=new Application();
        var path=Path.Combine(Path.GetTempPath(),"overlay-check-"+Guid.NewGuid().ToString("N")+".json");
        File.WriteAllText(path,"""{"Light":false,"Locked":true,"TicketAlert":false,"UsageAlert":false,"DoneAlert":false,"ContextAlert":false}""");
        var window=new Overlay(Preferences.Load(path));
        Exception? error=null;
        window.Loaded+=async (_,_)=>{
            try{
                await Task.Delay(3200);
                Checks.Test(window.IsVisible&&window.IsLoaded&&window.Topmost,"visible above other windows");
                Checks.Test(window.ShowInTaskbar==argsTaskbar(),"optional taskbar visibility");
                var menu=window.CreateMenu(false);
                try{await CheckSettings(window,path,menu);}
                finally{menu.IsOpen=false;}
                string Read()=>string.Join(" ",RenderCheck.Tree<TextBlock>(window).Select(t=>t.Text));
                double anchor=window.Left+window.ActualWidth;
                Console.WriteLine($"B {window.ActualWidth}x{window.ActualHeight} screen anchor {anchor}, {window.Top}");
                Checks.Test(Read().Contains("초기화권") && Read().Contains(" / "),"live data in actual window");
                foreach(var step in new[]{(ActionId.Minimize,316),(ActionId.Restore,328),(ActionId.All,362),(ActionId.Restore,328)}){
                    var button=RenderCheck.Tree<Button>(window).Single(b=>Equals(b.Tag,step.Item1));
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await Task.Delay(300);
                    Console.WriteLine($"{step.Item1} {window.ActualWidth}x{window.ActualHeight} screen anchor {window.Left+window.ActualWidth}, {window.Top}");
                    Checks.Test(Math.Abs(window.ActualWidth-step.Item2)<2,"mode width");
                    Checks.Test(Math.Abs(window.Left+window.ActualWidth-anchor)<2,"stable anchor");
                    Checks.Test(Read().Contains("만료"),"expiry remains visible");
                }
                window.Hide(); window.Recover(); await Task.Delay(200);
                Checks.Test(window.IsVisible,"show hidden overlay");
                Checks.Test(!window.Topmost,"restore after hiding does not repin");
                var tray=window.CreateMenu(true);
                tray.IsOpen=true;
                await Dispatcher.Yield(DispatcherPriority.Background);
                await Click(Item(tray,"항상 위에 표시"));
                Checks.Test(tray.IsOpen&&window.Topmost&&Preferences.Load(path).AlwaysOnTop
                    &&Item(window.CreateMenu(false),"항상 위에 표시").IsChecked,"repin from tray and save without closing");
                await Click(Item(tray,"트레이로 숨기기"));
                Checks.Test(!tray.IsOpen&&!window.IsVisible,"hide command closes the tray menu");
            } catch(Exception ex){error=ex;}
            finally{window.Close();}
        };
        app.Run(window);
        File.Delete(path);
        if(error!=null)throw error;
    }
    static bool argsTaskbar()=>Environment.GetCommandLineArgs().Contains("--taskbar");
}
