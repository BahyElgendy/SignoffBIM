#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.UI;

namespace SignoffBIM.Revit;

/// <summary>Looks at the panel in the real ribbon, in both themes. Puts the user's theme back.</summary>
public sealed partial class SelfTest
{
    private void RibbonChecks()
    {
        var ui = new UIApplication(_app);
        List<RibbonPanel> ours = ui.GetRibbonPanels(Tab.AddIns).Where(p => p.Name == Ribbon.PanelName).ToList();
        Check("ribbon: one panel on the Add-Ins tab", ours.Count == 1, $"{ours.Count}");
        bool ownTab = true;
        try { ownTab = ui.GetRibbonPanels("SignoffBIM").Count > 0; }
        catch (Autodesk.Revit.Exceptions.ApplicationException) { ownTab = false; }
        Check("ribbon: no tab of its own", !ownTab);
        if (ours.Count != 1) return;

        List<PushButton> buttons = ours[0].GetItems().OfType<PushButton>().Where(b => b.Name != "SignoffBIM.Demo").ToList();
        string texts = string.Join(", ", buttons.Select(b => b.ItemText.Replace("\n", " ")));
        Check("ribbon: the four buttons, in order", texts == "Check Model, Rule Files, Help, About SignoffBIM", texts);
        Check("ribbon: every button has a tip, a small icon and a large icon", buttons.All(b => b.ToolTip.Length > 0 && b.Image is { Width: 16 } && b.LargeImage is { Width: 32 }));
        Check("ribbon: F1 opens the installed page", File.Exists(App.HelpFile) && buttons.All(b => b.GetContextualHelp() is { HelpType: ContextualHelpType.ChmFile } h && h.HelpPath == App.HelpFile));
        Check("ribbon: only the last three work without a model", buttons.Select(b => b.AvailabilityClassName == typeof(AlwaysAvailable).FullName).SequenceEqual(new[] { false, true, true, true }));

        UITheme usual = UIThemeManager.CurrentTheme, canvas = UIThemeManager.CurrentCanvasTheme;
        bool follows = UIThemeManager.FollowSystemColorTheme;
        Action putBack = KeepTheme();
        try
        {
            foreach (UITheme theme in new[] { UITheme.Dark, UITheme.Light, UITheme.Dark, usual })
            {
                UIThemeManager.CurrentTheme = theme;
                string wanted = theme == UITheme.Dark ? "#FF7CC7E2" : "#FF0F5E7D";
                string large = ColourAt(buttons[0].LargeImage, 32, 6, 16), small = ColourAt(buttons[0].Image, 16, 3, 13);
                Check($"ribbon: icons follow the {theme} theme at once", large == wanted && small == wanted, $"{large} {small}");
                Check($"ribbon: the other icons follow the {theme} theme too", buttons.Skip(1).All(b => ColourAt(b.LargeImage, 32, 16, b.Name == "SignoffBIM.RuleFiles" ? 29 : 3) == wanted));
            }
        }
        finally { putBack(); }
        Check("ribbon: the user's theme settings are back", UIThemeManager.CurrentTheme == usual && UIThemeManager.CurrentCanvasTheme == canvas && UIThemeManager.FollowSystemColorTheme == follows);
    }

    /// <summary>Remembers all three theme settings of the user, and gives back the way to restore them.</summary>
    private static Action KeepTheme()
    {
        (UITheme frame, UITheme canvas, bool follows) = (UIThemeManager.CurrentTheme, UIThemeManager.CurrentCanvasTheme, UIThemeManager.FollowSystemColorTheme);
        return () => (UIThemeManager.CurrentTheme, UIThemeManager.CurrentCanvasTheme, UIThemeManager.FollowSystemColorTheme) = (frame, canvas, follows);
    }

    private static string ColourAt(ImageSource image, int size, int x, int y)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen()) dc.DrawImage(image, new Rect(0, 0, size, size));
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]).ToString();
    }
}
#endif
