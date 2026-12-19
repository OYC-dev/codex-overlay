using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;
namespace OverlayApp;

internal enum ActionId { Minimize, Restore, All, ToggleTickets, Menu }
internal static class Layout
{
    public const char A='A',B='B',C='C';
    public static char Next(char from,ActionId action)=>action switch {
        ActionId.Minimize=>A,ActionId.Restore=>B,ActionId.All=>C,_=>from};
}
internal static class Position
{
    public static (int X,int Y) Keep(int anchor,int y,int width,int height,int left,int top,int right,int bottom)=>
        (Math.Clamp(anchor-width,left,Math.Max(left,right-width)),Math.Clamp(y,top,Math.Max(top,bottom-height)));
    public static int ClickThroughStyle(bool enabled,int exStyle)=>enabled?exStyle|0x20:exStyle&~0x20;
}

internal sealed class Preferences
{
    public bool Light {get;set;}=true;
    public bool AlwaysOnTop {get;set;}=true;
    public bool Locked {get;set;}
    public bool HideTitles {get;set;}
    public bool ContextAlert {get;set;}=true;
    public bool UsageAlert {get;set;}=true;
    public bool TicketAlert {get;set;}=true;
    public bool DoneAlert {get;set;}=true;
    public int AlertAt {get;set;}=85;
    public double Opacity {get;set;}=1;
    public int? AnchorRight {get;set;}
    public int? Top {get;set;}
    public long? LastNotice {get;set;}
    string FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexOverlay","preferences.json");
    public static Preferences Load(string? location=null)
    {
        var fallback=new Preferences();
        if(location!=null)fallback.FileName=location;
        try {
            var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(fallback.FileName))??new();
            p.FileName=fallback.FileName;
            p.Opacity=Math.Clamp(p.Opacity,.4,1);
            p.AlertAt=Math.Clamp(p.AlertAt,50,100);
            return p;
        } catch(Exception){return fallback;}
    }
    public void Save()
    {
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName+".new",JsonSerializer.Serialize(this));
            File.Move(FileName+".new",FileName,true);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

internal sealed class DisplayState
{
    public char Mode=Layout.B;
    public bool Expanded;
    public LocalSnapshot? Snapshot;
    public AccountInfo? Account;
    public DateTimeOffset? Checked;
    public string? AccountError,LocalError;
    public Dictionary<string,Forecast> Estimates=new();
    public Chat[] EstimatedAt=[];
    public bool Passthrough;
    public bool ShouldSync(double? signal,DateTimeOffset now)=>
        Checked is DateTimeOffset stamp && now-stamp>=TimeSpan.FromSeconds(5)
        && AccountError==null && signal>Account?.Weekly?.Used;
    public Forecast Estimate(Chat c)
    {
        if(!c.Running)return new("대기 중","—");
        if(c.Meter==null)return Forecast.Pending;
        if(c.Meter.Percent>=85)return new("압축 가능","추정 보류");
        if(!EstimatedAt.Contains(c))return Forecast.Pending;
        var estimate=Estimates.GetValueOrDefault(c.Id,Forecast.Pending);
        if(estimate.Upper<=c.Meter?.Percent)estimate=Forecast.Pending;
        if(AccountError!=null||Snapshot?.Active.Length>1||Account?.Weekly==null)estimate=estimate with{Cost="추정 보류"};
        return estimate;
    }
}
