using System;
using System.Linq;
using System.Text.Json;
namespace OverlayApp;

internal static class Fields
{
    public static JsonElement Get(this JsonElement e,string key) =>
        e.ValueKind==JsonValueKind.Object && e.TryGetProperty(key,out var item) ? item : default;
    public static string? Text(this JsonElement e,string key) =>
        e.Get(key).ValueKind==JsonValueKind.String ? e.Get(key).GetString() : null;
    public static long? Num(this JsonElement e,string key)
    {
        var v=e.Get(key);
        if(v.ValueKind==JsonValueKind.Number && v.TryGetInt64(out long n)) return n;
        return null;
    }
    public static double? Numeric(this JsonElement e,string key) =>
        e.Get(key).ValueKind==JsonValueKind.Number && e.Get(key).TryGetDouble(out double n) && double.IsFinite(n) ? n : null;
}
internal record Limit(double Used,int Minutes,long? Reset);
internal record AccountInfo(string? Account,Limit? Weekly,Limit[] Short,int? Count,long[] Expiry);
internal record Meter(long Tokens,long Capacity)
{
    public int Percent => (int)Math.Clamp(Math.Round(100.0*Tokens/Capacity,MidpointRounding.AwayFromZero),0,100);
}
internal record Chat(string Id,string Title,string Model,bool Running,Meter? Meter,string? Turn=null,double? WeeklySignal=null);
internal record LocalSnapshot(Chat? Current,Chat[] Active,bool Known=true)
{
    public Chat[] Others {get;}=Active.Where(c=>c.Running && c.Id!=Current?.Id).DistinctBy(c=>c.Id).ToArray();
}
