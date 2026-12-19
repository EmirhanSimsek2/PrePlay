using System.Windows.Media;

namespace PrePlay
{
    internal static class Theme
    {
        internal static readonly SolidColorBrush BgWindow = FromHex("#0F1117");
        internal static readonly SolidColorBrush BgCard = FromHex("#171A23");
        internal static readonly SolidColorBrush BgCardActive = FromHex("#10221D");
        internal static readonly SolidColorBrush BgCardWarn = FromHex("#2A2111");
        internal static readonly SolidColorBrush BgSurface = FromHex("#1D212E");
        internal static readonly SolidColorBrush BgRowHover = FromHex("#222738");
        internal static readonly SolidColorBrush BgRowSelected = FromHex("#1E223A");
        internal static readonly SolidColorBrush BorderSubtle = FromHex("#262C3D");
        internal static readonly SolidColorBrush BorderActive = FromHex("#16654E");
        internal static readonly SolidColorBrush BorderWarn = FromHex("#92400E");
        internal static readonly SolidColorBrush TextPrimary = FromHex("#F1F5F9");
        internal static readonly SolidColorBrush TextSecondary = FromHex("#94A3B8");
        internal static readonly SolidColorBrush TextMuted = FromHex("#64748B");
        internal static readonly SolidColorBrush AccentIndigo = FromHex("#6366F1");
        internal static readonly SolidColorBrush AccentEmerald = FromHex("#10B981");
        internal static readonly SolidColorBrush AccentAmber = FromHex("#F59E0B");

        internal static SolidColorBrush FromHex(string hex)
        {
            SolidColorBrush b = (SolidColorBrush)(new BrushConverter().ConvertFrom(hex));
            b.Freeze();
            return b;
        }
    }
}
