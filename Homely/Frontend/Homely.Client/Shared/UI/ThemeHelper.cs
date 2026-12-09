namespace Homely.Client.Shared.UI;

public sealed record ThemePalette(
    Color Primary,
    Color PrimaryHover,
    Color PrimarySoft,
    Color PrimaryText
);

public static class ThemeHelper
{
    public static readonly ThemePalette AuthRed = new(
        Color.FromArgb(220, 38, 38),   // #DC2626
        Color.FromArgb(185, 28, 28),   // #B91C1C
        Color.FromArgb(254, 242, 242), // #FEF2F2
        Color.FromArgb(153, 27, 27)    // #991B1B
    );

    public static readonly ThemePalette AdminBlue = new(
        Color.FromArgb(37, 99, 235),   // #2563EB
        Color.FromArgb(29, 78, 216),   // #1D4ED8
        Color.FromArgb(239, 246, 255), // #EFF6FF
        Color.FromArgb(30, 64, 175)    // #1E40AF
    );

    public static readonly ThemePalette UserGreen = new(
        Color.FromArgb(22, 163, 74),   // #16A34A
        Color.FromArgb(21, 128, 61),   // #15803D
        Color.FromArgb(240, 253, 244), // #F0FDF4
        Color.FromArgb(22, 101, 52)    // #166534
    );

    public static readonly Color PageBg = Color.FromArgb(243, 244, 246);      // #F3F4F6
    public static readonly Color CardBg = Color.White;
    public static readonly Color Border = Color.FromArgb(229, 231, 235);      // #E5E7EB
    public static readonly Color TextPrimary = Color.FromArgb(17, 24, 39);    // #111827
    public static readonly Color TextMuted = Color.FromArgb(107, 114, 128);   // #6B7280
    public static readonly Color Danger = Color.FromArgb(220, 38, 38);        // #DC2626
    public static readonly Color DangerSoft = Color.FromArgb(254, 242, 242);  // #FEF2F2
    public static readonly Color Warning = Color.FromArgb(217, 119, 6);       // #D97706
}
