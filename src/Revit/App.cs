using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SignoffBIM.Core;
using SignoffBIM.UI;

namespace SignoffBIM.Revit;

/// <summary>Runs when Revit starts: adds the ribbon tab and buttons.</summary>
public sealed class App : IExternalApplication
{
    public static string Folder => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;

    public static string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);

    public Result OnStartup(UIControlledApplication app)
    {
        const string tab = "SignoffBIM";
        app.CreateRibbonTab(tab);
        RibbonPanel panel = app.CreateRibbonPanel(tab, "Quality");
        string dll = Assembly.GetExecutingAssembly().Location;

        panel.AddItem(new PushButtonData("QaCheck", "Check\nModel", dll, typeof(CheckCommand).FullName)
        {
            ToolTip = "Check the model against a client's BIM requirements, zoom to problems, fix the safe ones and export a report.",
            LargeImage = Icon("\u2713", Colors.SeaGreen)
        });
#if DEMO_TOOL
        panel.AddItem(new PushButtonData("QaDemo", "Plant Demo\nErrors", dll, typeof(DemoErrorsCommand).FullName)
        {
            ToolTip = "Adds known errors to a demo copy. Only runs if the file name contains DEMO.",
            LargeImage = Icon("!", Colors.DarkOrange)
        });
        var bridge = new RevitBridge(); // models can only be shown on screen from here, not from an event
        app.ControlledApplication.ApplicationInitialized += (_, _) => bridge.Run(SelfTest.RunIfAsked);
#endif
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication app) => Result.Succeeded;

    private static BitmapSource Icon(string glyph, System.Windows.Media.Color colour)
    {
        var visual = new DrawingVisual();
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(colour), null, new Rect(1, 1, 30, 30), 6, 6);
            var text = new System.Windows.Media.FormattedText(glyph, System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, new Typeface("Segoe UI Symbol"), 22, Brushes.White, 1.0);
            dc.DrawText(text, new System.Windows.Point(16 - text.Width / 2, 16 - text.Height / 2));
        }
        var bitmap = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class CheckCommand : IExternalCommand
{
    private static QaWindow? _window;

    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        if (_window == null)
        {
            _window = new QaWindow(new RevitBridge(), new RuleLibrary(Path.Combine(App.Folder, "rules"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SignoffBIM", "Rules")));
            new WindowInteropHelper(_window).Owner = data.Application.MainWindowHandle;
            _window.Closed += (_, _) => _window = null;
            _window.Show(); // checks the model as it opens
        }
        else
        {
            if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
            _window.Scan();
        }
        _window.Activate();
        return Result.Succeeded;
    }
}
