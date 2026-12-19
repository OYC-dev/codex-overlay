using System;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;
using OverlayApp;

static class WindowCheck
{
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
                MenuItem Pin(bool tray)=>window.CreateMenu(tray).Items.OfType<MenuItem>().Single(i=>Equals(i.Header,"항상 위에 표시"));
                var pin=Pin(false);
                Checks.Test(pin.IsChecked,"legacy settings keep pin enabled");
                Checks.Test(pin.ApplyTemplate() && pin.Template.FindName("SwitchTrack",pin) is Border,"pin has a visible switch");
                pin.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Checks.Test(!window.Topmost&&!Pin(true).IsChecked,"unpin in actual window and tray");
                Checks.Test(!Preferences.Load(path).AlwaysOnTop && Preferences.Load(path).Locked,"unpin saved independently from dragging lock");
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
                Pin(true).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Checks.Test(window.Topmost&&Preferences.Load(path).AlwaysOnTop&&Pin(false).IsChecked,"repin from tray and save");
            } catch(Exception ex){error=ex;}
            finally{window.Close();}
        };
        app.Run(window);
        File.Delete(path);
        if(error!=null)throw error;
    }
    static bool argsTaskbar()=>Environment.GetCommandLineArgs().Contains("--taskbar");
}
