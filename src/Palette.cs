using System.Windows.Media;

namespace OverlayApp;

// Native WPF colors shared by the monitor and its menus.
internal sealed record Palette(
    Brush Surface, Brush Ink, Brush Sub, Brush Faint, Brush Stroke, Brush Rail,
    Brush Mint, Brush Blue, Brush Orange, Brush AccentBg, Brush Edge)
{
    static SolidColorBrush Rgb(uint hex)
    {
        var b=new SolidColorBrush(Color.FromRgb((byte)(hex>>16),(byte)(hex>>8),(byte)hex));
        b.Freeze();
        return b;
    }
    internal static readonly FontFamily Font=new("Segoe UI, Pretendard, Noto Sans KR, Malgun Gothic");
    internal static readonly Brush Action=Rgb(0x1B64DA),Hover=Rgb(0x1551B8);
    internal static readonly Palette Day=new(
        Rgb(0xFFFFFF),Rgb(0x191F28),Rgb(0x4E5968),Rgb(0xF2F4F6),Rgb(0xEAECEF),Rgb(0xE5E9EF),
        Rgb(0x008465),Rgb(0x1B64DA),Rgb(0xB45309),Rgb(0xE8F3FF),Rgb(0xD7DCE3));
    internal static readonly Palette Night=new(
        Rgb(0x191F28),Rgb(0xF9FAFB),Rgb(0xC1CAD6),Rgb(0x262E3A),Rgb(0x343D49),Rgb(0x3F4A5A),
        Rgb(0x54DFB6),Rgb(0x7BB6FF),Rgb(0xFFB85C),Rgb(0x213654),Rgb(0x424C5A));
}
