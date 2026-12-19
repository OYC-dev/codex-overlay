using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace OverlayApp;

internal sealed class Views(Preferences prefs,DisplayState state,Action<ActionId> command)
{
    readonly Brush surface=prefs.Light?Light.Surface:Dark.Surface;
    readonly Brush ink=prefs.Light?Light.Ink:Dark.Ink;
    readonly Brush sub=prefs.Light?Light.Sub:Dark.Sub;
    readonly Brush faint=prefs.Light?Light.Faint:Dark.Faint;
    readonly Brush stroke=prefs.Light?Light.Stroke:Dark.Stroke;
    readonly Brush mint=prefs.Light?Light.Mint:Dark.Mint;
    readonly Brush blue=prefs.Light?Light.Blue:Dark.Blue;
    readonly Brush orange=prefs.Light?Light.Orange:Dark.Orange;
    readonly Brush accentBg=prefs.Light?Light.AccentBg:Dark.AccentBg;
    readonly Brush rail=prefs.Light?Light.Rail:Dark.Rail;
    static readonly Palette Light=Palette.Day,Dark=Palette.Night;
    Brush Tint(Chat? t)=>t?.Meter?.Percent>=80?orange:blue;
    static string Percent(Meter? m)=>m==null?"—":m.Percent+"%";
    static string Rate(Limit? l)=>l==null?"—":$"{l.Used:0.#}%";
    static string Left(Limit? l)=>l==null?"확인 중":$"{Math.Max(0,100-l.Used):0.#}% 남음";
    string Name(Chat? t)=>t==null?"채팅 선택 확인 중":prefs.HideTitles?"채팅 "+t.Id[..Math.Min(6,t.Id.Length)]:t.Title;
    static readonly FontFamily Font=Palette.Font;
    TextBlock Txt(string s,double size=12,Brush? color=null,bool bold=false)=>new(){
        Text=s,FontSize=size,Foreground=color??ink,FontFamily=Font,FontWeight=bold?FontWeights.Bold:FontWeights.Normal,
        TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    static T Gap<T>(T item,double top=0,double bottom=0,double left=0,double right=0) where T:FrameworkElement
    {item.Margin=new Thickness(left,top,right,bottom);return item;}
    static StackPanel Stack(params UIElement[] items)
    {
        var panel=new StackPanel();
        foreach(var item in items)panel.Children.Add(item);
        return panel;
    }
    static StackPanel Line(params UIElement[] items)
    {
        var panel=Stack(items);panel.Orientation=Orientation.Horizontal;panel.VerticalAlignment=VerticalAlignment.Center;
        return panel;
    }
    static Grid Row(UIElement left,UIElement right)
    {
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        grid.Children.Add(left); Grid.SetColumn(right,1); grid.Children.Add(right);return grid;
    }
    Border Box(UIElement child,double x=10,double y=7,Brush? bg=null,double radius=12)=>new(){
        Child=child,Padding=new Thickness(x,y,x,y),Background=bg??faint,CornerRadius=new CornerRadius(radius)};
    FrameworkElement Divider(double margin=14)=>Gap(new Border{Height=1,Background=stroke},margin,margin);
    static UIElement Icon(string shape,Brush brush,double n=15)
    {
        string d=shape switch {
            "ticket"=>"M3,5 L21,5 21,10 C18,10 18,14 21,14 L21,19 3,19 3,14 C6,14 6,10 3,10 Z M14,5 V8 M14,11 V13 M14,16 V19",
            "down"=>"M5,8 L12,15 19,8",
            "monitor"=>"M3,4 H21 V17 H3 Z M12,17 V20 M7,20 H17",
            "globe"=>"M12,3 A9,9 0 1 0 12.01,3 M3,12 H21 M12,3 Q4,12 12,21 Q20,12 12,3",
            "alert"=>"M12,3 L22,21 H2 Z M12,9 V14 M12,17 V18",
            "back"=>"M4,12 H21 M10,5 L3,12 10,19",
            "list"=>"M4,6 H5 M9,6 H21 M4,12 H5 M9,12 H21 M4,18 H5 M9,18 H21",
            "more"=>"M4,12 H5 M11.5,12 H12.5 M19,12 H20",
            _=>"M5,12 H19"};
        var canvas=new Canvas{Width=24,Height=24};
        canvas.Children.Add(new Path{Data=Geometry.Parse(d),Stroke=brush,StrokeThickness=shape=="more"?3:1.8,StrokeLineJoin=PenLineJoin.Round,StrokeEndLineCap=PenLineCap.Round,StrokeStartLineCap=PenLineCap.Round});
        return new Viewbox{Width=n,Height=n,Child=canvas,VerticalAlignment=VerticalAlignment.Center};
    }
    Button Button(ActionId id,string help,FrameworkElement child,double pad=7,bool flat=false,bool primary=false)
    {
        var bg=primary?Palette.Action:flat?Brushes.Transparent:faint;
        var border=Box(child,pad,flat?0:primary?7:5,bg,primary?12:9);
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
        var button=new Button{Content=border,Tag=id,Cursor=Cursors.Hand,ToolTip=help,VerticalAlignment=VerticalAlignment.Center,
            Template=new ControlTemplate(typeof(Button)){VisualTree=presenter},Focusable=false};
        AutomationProperties.SetName(button,help);
        button.MouseEnter+=(_,_)=>border.Background=primary?Palette.Hover:rail;
        button.MouseLeave+=(_,_)=>border.Background=bg;
        button.Click+=(_,_)=>command(id);
        return button;
    }
    Button Menu()=>Button(ActionId.Menu,"설정 및 종료 · 우클릭", (FrameworkElement)Icon("more",sub,16),4,true);
    Button Shrink()=>Button(ActionId.Minimize,"미니 바로 축소",Line(Icon("min",sub,13),Gap(Txt("축소",12,sub,true),left:3)));
    FrameworkElement Bar(double value,Brush color,int? upper=null,double h=8)
    {
        var layer=new Grid{Height=h,Background=rail};
        value=Math.Clamp(value,0,100);
        double high=Math.Clamp(Math.Max(value,upper??0),0,100);
        foreach(double n in new[]{value,high-value,100-high})
            layer.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(n,GridUnitType.Star)});
        if(value>0)layer.Children.Add(new Border{Background=color,CornerRadius=new CornerRadius(h/2)});
        if(high>value)
        {
            var fill=new DrawingBrush(new GeometryDrawing(null,new Pen(color,1.8),Geometry.Parse("M-1,6 L4,-1 M4,6 L9,-1"))){
                Viewport=new Rect(0,0,6,7),ViewportUnits=BrushMappingMode.Absolute,TileMode=TileMode.Tile,Opacity=.76};
            var future=new Border{Background=fill}; Grid.SetColumn(future,1);layer.Children.Add(future);
        }
        layer.SizeChanged+=(_,_)=>layer.Clip=new RectangleGeometry(new Rect(layer.RenderSize),h/2,h/2);
        return layer;
    }
    FrameworkElement Dial(double? value,Brush color,int size)
    {
        var grid=new Grid{Height=size,Width=size,VerticalAlignment=VerticalAlignment.Center};
        double thick=size/8d;
        grid.Children.Add(new Ellipse{Stroke=rail,StrokeThickness=thick});
        if(value>0)
        {
            var perimeter=Math.PI*(size-thick)/thick;
            grid.Children.Add(new Ellipse{Stroke=color,StrokeThickness=thick,
                StrokeDashCap=PenLineCap.Round,StrokeDashArray=new DoubleCollection{perimeter*Math.Min(1,value.Value/100),perimeter+1},
                RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(-90)});
        }
        return grid;
    }
    FrameworkElement Tickets()
    {
        var acc=state.Account;
        var num=acc?.Count;
        var dates=acc?.Expiry??[];
        bool urgent=dates.Length>0 && dates[0]<=DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds();
        var end=num switch{null=>"확인 필요",0=>"만료일 없음",_=>dates.Length>0?Usage.Kst(dates[0])+" 만료":"기한 미확인"};
        var left=Line(Icon("ticket",blue,17),Gap(Txt("초기화권",13,sub,true),left:5),Gap(Txt(num==null?"—":num+"장",13,blue,true),left:4));
        var right=Line(Txt(end,12.5,urgent?orange:sub,urgent));
        var row=Row(left,right);
        if(num is not >1)return row;
        right.Children.Add(Gap((FrameworkElement)Icon("down",sub,13),left:3));
        var result=Stack(Button(ActionId.ToggleTickets,"초기화권 만료 기한 펼치기 / 접기",row,0,true));
        if(state.Expanded)
        {
            foreach(var group in dates.GroupBy(x=>Usage.Kst(x)))
                result.Children.Add(Gap(Row(Txt(group.Key+" 만료",12.5,sub),Txt(group.Count()+"장")),5));
            if(num>dates.Length)result.Children.Add(Gap(Row(Txt("기한 미확인",11.5,sub),Txt((num-dates.Length)+"장")),5));
        }
        return result;
    }
    void Extras(StackPanel s)
    {
        if(state.Account!=null)
        foreach(var limit in state.Account.Short)
        {
            string label=limit.Minutes%60==0?(limit.Minutes/60)+"시간":limit.Minutes+"분";
            s.Children.Add(Gap(Row(Txt(label+" 사용  "+Rate(limit),12,mint,true),Txt(Usage.Kst(limit.Reset)+" 초기화",11,sub)),8));
            s.Children.Add(Gap(Bar(limit.Used,mint,null,5),4));
        }
        if(state.AccountError is string error)
        {
            string last=state.Checked==null?"": " · "+Usage.Kst(state.Checked.Value.ToUnixTimeSeconds())+" 기준";
            s.Children.Add(Gap(Txt(error+last,11,orange),7));
        }
        if(state.LocalError!=null)s.Children.Add(Gap(Txt(state.LocalError,11,orange),6));
        if(state.Passthrough)s.Children.Add(Gap(Txt("클릭 통과 · 트레이 더블 클릭으로 복구",11,orange),6));
    }
    FrameworkElement Scroll(UIElement content,double height)
    {
        return new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
            MaxHeight=height,Content=content,Focusable=false};
    }
    Border Badge(string label)=>Box(Txt(label,11.5,blue,true),7,3,accentBg,7);
    FrameworkElement Title(Chat? chat)
    {
        var name=Txt(Name(chat),15,ink,true);
        name.ToolTip=Name(chat);
        return Row(name,Badge(chat==null?"확인 중":chat.Running?"선택":"대기"));
    }
    FrameworkElement Mini()
    {
        var t=state.Snapshot?.Current;
        var w=state.Account?.Weekly;
        var head=Line(Dial(w?.Used,mint,19),Gap(Txt("주간",12,sub),left:4),Gap(Txt(Rate(w),15,mint,true),left:4),
            Gap(Dial(t?.Meter?.Percent,Tint(t),19),left:11),Gap(Txt("컨텍스트",13,sub,true),left:4),Gap(Txt(Percent(t?.Meter),15,Tint(t),true),left:4));
        head.ToolTip=Name(t)+"  ·  "+Left(w)+"  ·  "+Usage.Kst(w?.Reset)+" 초기화";
        var restore=Button(ActionId.Restore,"기본 화면으로 펼치기",(FrameworkElement)Icon("down",ink,16),5);
        var count=state.Snapshot?.Known!=true?"—":state.Snapshot.Active.Length.ToString();
        var fitted=new Viewbox{Child=head,Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        var s=Stack(Row(Gap(fitted,right:6),Line(Txt("작업 "+count,12,sub),Menu(),restore)),Divider(9),Tickets());
        Extras(s);
        return s;
    }
    FrameworkElement DefaultPanel()
    {
        var t=state.Snapshot?.Current;
        var m=t?.Meter;
        var w=state.Account?.Weekly;
        var col=Tint(t);
        var left=Line(Icon("globe",mint,17),Gap(Txt("계정 전체 · 주간 사용",13,ink,true),left:5));
        var header=Row(left,Line(Gap(Txt(Rate(w),19,mint,true),right:6),Menu(),Shrink()));
        var s=Stack(header,Gap(Bar(w?.Used??0,mint),10,7),Row(Txt(Left(w),12.5,sub),Txt(w==null?"":Usage.Kst(w.Reset)+" 초기화",12.5,sub)),Gap(Tickets(),12));
        Extras(s);
        var pred=t==null?new Forecast("—","—"):state.Estimate(t);
        s.Children.Add(Divider());
        s.Children.Add(Title(t));
        var tokens=m==null?"측정 대기":$"{m.Tokens:N0} / {m.Capacity:N0}";
        s.Children.Add(Gap(Row(Line(Txt("컨텍스트",13,sub,true),Gap(Txt(tokens,12,sub),left:7)),Txt(Percent(m),24,col,true)),7,8));
        s.Children.Add(Bar(m?.Percent??0,col,pred.Upper));
        var estimate=Box(Stack(Row(Txt("완료 시 컨텍스트",13,sub),Txt(pred.Context,13.5,col,true)),
            Gap(Row(Txt("이 작업의 주간 추가 차감",13,sub),Txt(pred.Cost,13.5,ink,true)),7)),13,11);
        estimate.ToolTip=pred.Detail??"과거 기록이 적거나 동시에 실행 중인 작업이 있으면 추정을 보류합니다.";
        s.Children.Add(Gap(estimate,13));
        var others=state.Snapshot?.Others??[];
        s.Children.Add(Divider(13));
        s.Children.Add(Line(Icon("monitor",sub,16),Gap(Txt("이 PC · 다른 작업 "+(state.Snapshot?.Known!=true?"확인 중":others.Length+"개"),13,ink,true),left:6)));
        if(others.Length>0)
        {
            var list=Stack();
            foreach(var item in others)
            {
                var small=Bar(item.Meter?.Percent??0,Tint(item),null,5);small.Width=58;
                var name=Txt(Name(item),13,sub);name.ToolTip=name.Text;
                var per=Txt(Percent(item.Meter),13,Tint(item),true);per.Width=44;per.TextAlignment=TextAlignment.Right;
                list.Children.Add(Gap(Row(Gap(name,right:9),Line(small,per)),10));
            }
            s.Children.Add(Scroll(list,112));
        }
        var detail=Line(Icon("list",Brushes.White,17),Gap(Txt("전체 작업 펼치기",14,Brushes.White,true),left:7,right:6),Icon("down",Brushes.White,16));
        detail.HorizontalAlignment=HorizontalAlignment.Center;
        s.Children.Add(Gap(Button(ActionId.All,"전체 작업 펼치기",Gap(detail,4,4),primary:true),15));
        return s;
    }

    FrameworkElement All()
    {
        var snap=state.Snapshot;
        var t=snap?.Current;
        var w=state.Account?.Weekly;
        var chats=new List<Chat>();
        if(t!=null)chats.Add(t);
        if(snap!=null)chats.AddRange(snap.Others);
        var back=Button(ActionId.Restore,"기본 화면으로 접기",Line(Icon("back",sub,13),Gap(Txt("기본 화면",12,sub,true),left:3)));
        string heading="이 PC · 진행 중 "+(snap?.Known!=true?"—":snap.Active.Length+"개");
        var s=Stack(Row(Line(Icon("monitor",sub),Gap(Txt(heading,13,ink,true),left:6)),Line(back,Menu(),Shrink())),Divider(13));
        var rings=new Grid();
        rings.ColumnDefinitions.Add(new());rings.ColumnDefinitions.Add(new());
        FrameworkElement Ring(double? percent,string text,string label,Brush color)
        {
            var line=Line(Dial(percent,color,43),Gap(Stack(Txt(label,12,sub),Txt(text,22,color,true)),left:9));
            line.HorizontalAlignment=HorizontalAlignment.Center;
            return line;
        }
        var r=Ring(t?.Meter?.Percent,Percent(t?.Meter),"선택한 채팅",Tint(t));
        rings.Children.Add(Ring(w?.Used,Rate(w),"주간 사용",mint));
        Grid.SetColumn(r,1);rings.Children.Add(r);
        s.Children.Add(rings);
        s.Children.Add(Gap(Box(Tickets(),12,9),14));
        Extras(s);
        s.Children.Add(Gap(Row(Txt("채팅",12,sub,true),Txt("컨텍스트    현재 → 완료 예상",12,sub)),14,7,9,9));
        var tasks=Stack();
        if(t==null)tasks.Children.Add(Gap(Txt("채팅 선택 확인 중",12,sub),6,6,7));
        foreach(var chat in chats)
        {
            var color=Tint(chat);
            var estimate=state.Estimate(chat);
            var headingLeft=Txt(Name(chat),13,ink,true);
            headingLeft.ToolTip=headingLeft.Text;
            FrameworkElement label=headingLeft;
            if(chat==t)label=Row(Gap(headingLeft,right:3),Txt(chat.Running?"선택":"대기",11.5,blue,true));
            var row=Row(Gap(label,right:8),Line(Txt(Percent(chat.Meter),13.5,color,true),Txt(" → ",12,sub),Txt(estimate.Context,12.5,sub)));
            var tokens=chat.Meter==null?"측정 대기":$"{chat.Meter.Tokens:N0} 토큰";
            var task=Box(Stack(row,Gap(Bar(chat.Meter?.Percent??0,color,estimate.Upper,6),9,6),
                Row(Txt(tokens,12,sub),Txt("주간 추가 차감   "+estimate.Cost,12,sub))),10,11,chat==t?accentBg:Brushes.Transparent);
            task.ToolTip=estimate.Detail;
            tasks.Children.Add(task);
        }
        s.Children.Add(Scroll(tasks,335));
        s.Children.Add(Divider(9));
        s.Children.Add(Row(Txt("주간 "+Left(w),12.5,sub),Txt(w==null?"":Usage.Kst(w.Reset)+" 초기화",12.5,sub)));
        return s;
    }
    internal Border Build()
    {
        var mode=state.Mode;
        var content=mode switch{Layout.A=>Mini(),Layout.C=>All(),_=>DefaultPanel()};
        var root=Box(content,mode=='A'?13:18,mode=='A'?11:16,surface,mode=='A'?16:20);
        root.Width=mode switch{'A'=>316,'C'=>362,_=>328};
        root.BorderBrush=prefs.Light?Light.Edge:Dark.Edge;root.BorderThickness=new Thickness(1);
        root.UseLayoutRounding=true;root.SnapsToDevicePixels=true;
        TextOptions.SetTextFormattingMode(root,TextFormattingMode.Display);
        return root;
    }
}
