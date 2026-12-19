using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Linq;
using System.Collections.Generic;
using OverlayApp;

static class RenderCheck
{
    public static IEnumerable<T> Tree<T>(DependencyObject root)
    {
        if(root is T item) yield return item;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            foreach(var e in Tree<T>(VisualTreeHelper.GetChild(root,i)))yield return e;
    }
    public static void Run()
    {
        var a=new Chat("a","메인 화면 레이아웃 개선","test",true,new Meter(96000,300000));
        var b=new Chat("b","검색 기능 테스트","test",true,new Meter(168000,300000));
        var c=new Chat("c","데이터 표 정렬 기능 추가","test",true,new Meter(258000,300000));
        var state=new DisplayState {Account=new("local",new(45,10080,1906848000),[],2,[1907204400,1907204400]),Snapshot=new(a,[a,b,c])};
        state.EstimatedAt=[a,b,c];
        state.Estimates["a"]=new("41~48%","1~2%p",48);
        state.Estimates["b"]=new("62~70%","추정 보류",70);
        Directory.CreateDirectory("artifacts");
        foreach(var light in new[]{true,false})
        foreach(var mode in "BAC")
        {
            state.Mode=mode;
            var view=new Views(new(){Light=light},state,action=>state.Mode=Layout.Next(state.Mode,action)).Build();
            view.Measure(new Size(1000,1000)); view.Arrange(new Rect(view.DesiredSize)); view.UpdateLayout();
            var texts=Tree<TextBlock>(view).Select(t=>t.Text).ToArray();
            Checks.Test(texts.Any(s=>s.Contains("32%"))&&texts.Any(s=>s.Contains("45%")),"percentages in "+mode);
            Checks.Test(texts.Any(s=>s.Contains("06/09")),"expiry in "+mode);
            if(mode!='A')Checks.Test(texts.Count(s=>s==a.Title)==1,"selected once in "+mode);
            Checks.Test(Tree<TextBlock>(view).Where(t=>t.Text.Contains("06/09")).All(t=>t.FontSize>=12),"readable expiry");
            Checks.Test(Tree<TextBlock>(view).Any(t=>t.Text=="32%" && t.FontSize>=(mode=='A'?15:22)),"prominent context digits in "+mode);
            const int scale=2;
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(view.ActualWidth*scale),(int)Math.Ceiling(view.ActualHeight*scale),96*scale,96*scale,PixelFormats.Pbgra32);
            bitmap.Render(view);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create("artifacts/"+(light?"light-":"")+mode+".png"))enc.Save(file);
            foreach(var btn in Tree<Button>(view))
            {
                state.Mode=mode;btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(btn.Tag is ActionId act)Checks.Test(state.Mode==Layout.Next(mode,act),"view action "+act);
            }
        }
        state.Mode=Layout.C;
        var full=new Chat("d","한도 확인","test",true,new Meter(300000,300000));
        var atLimit=new DisplayState{Mode=Layout.A,Account=new("x",new(100,10080,1906848000),[],3,[1907204400]),Snapshot=new(full,[full])};
        var small=new Views(new(),atLimit,_=>{}).Build();
        small.Measure(new Size(1000,1000)); small.Arrange(new Rect(small.DesiredSize)); small.UpdateLayout();
        var digits=Tree<TextBlock>(small).Where(t=>t.Text=="100%").ToArray();
        var count=Tree<TextBlock>(small).Single(t=>t.Text.StartsWith("작업"));
        Checks.Test(digits.Length==2&&digits[1].TranslatePoint(new Point(digits[1].ActualWidth,0),small).X+3<=count.TranslatePoint(new Point(0,0),small).X,"mini percentages do not overlap task count");
        var priv=new Views(new(){HideTitles=true},state,_=>{}).Build();
        Checks.Test(!Tree<TextBlock>(priv).Any(t=>t.Text.Contains(a.Title)),"hidden title");
    }
}
