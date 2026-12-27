using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace SignoffBIM.UI;

/// <summary>The colours of both windows, in light and dark. The shapes are in Look.xaml.</summary>
public static class Look
{
    // Every text colour has a contrast of at least 4.5 to 1 on its background, and every outline of a control at least 3 to 1.
    public static readonly IReadOnlyDictionary<string, (string Light, string Dark)> Colours = new Dictionary<string, (string, string)>
    {
        ["Surface"] = ("#F6F7F8", "#2B3138"), ["Card"] = ("#FFFFFF", "#343B43"), ["Line"] = ("#DCE1E4", "#4A535C"),
        ["Text"] = ("#1B2329", "#F1F4F6"), ["Muted"] = ("#55616A", "#B7C1C8"),
        ["Brand"] = ("#0F5E7D", "#7CC7E2"), ["OnBrand"] = ("#FFFFFF", "#10252E"), ["Selection"] = ("#DDEDF3", "#28495A"),
        ["Pass"] = ("#1B6E43", "#86D9A9"), ["PassSurface"] = ("#E3F2E9", "#24483A"),
        ["Fail"] = ("#B3261E", "#FFB0A8"), ["FailSurface"] = ("#FBE7E5", "#5A302F"),
        ["Manual"] = ("#5B5470", "#CFC7EA"), ["ManualSurface"] = ("#ECEAF2", "#453F5A"),
        ["Button"] = ("#FFFFFF", "#3D454E"), ["ButtonLine"] = ("#74818A", "#8C98A2")
    };

    private static event Action? Changed;
    private static bool _dark;

    /// <summary>Follows Revit's theme. Open windows change at once.</summary>
    public static bool Dark
    {
        get => _dark;
        set
        {
            if (_dark == value) return;
            _dark = value;
            Changed?.Invoke();
        }
    }

    /// <summary>Gives a window its colours now and whenever the theme changes, until it closes.</summary>
    public static void Apply(Window window)
    {
        void Paint()
        {
            foreach ((string name, (string light, string dark)) in Colours)
            {
                var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_dark ? dark : light));
                brush.Freeze();
                window.Resources[name] = brush;
            }
            window.Icon = Icons.CheckSmall(_dark);
            PaintTitleBar();
        }
        void PaintTitleBar()
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            int on = _dark ? 1 : 0;
            if (handle != IntPtr.Zero) DwmSetWindowAttribute(handle, 20, ref on, sizeof(int)); // an older Windows refuses, and keeps a light title bar
        }
        Paint();
        window.SourceInitialized += (_, _) => PaintTitleBar();
        Changed += Paint;
        window.Closed += (_, _) => Changed -= Paint;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
