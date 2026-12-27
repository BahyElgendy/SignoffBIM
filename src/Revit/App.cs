using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using SignoffBIM.Core;
using SignoffBIM.UI;

namespace SignoffBIM.Revit;

/// <summary>Runs when Revit starts: adds the buttons.</summary>
public sealed class App : IExternalApplication
{
    private Ribbon? _ribbon;

    public static string Folder => Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!;

    public static string HelpFile => Path.Combine(Folder, "help.html");

    /// <summary>The user's own rule files. Updating or removing SignoffBIM never touches them.</summary>
    public static string UserRules => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SignoffBIM", "Rules");

    public static string Version => Assembly.GetExecutingAssembly().GetName().Version!.ToString(3);

    public Result OnStartup(UIControlledApplication app)
    {
        _ribbon = new Ribbon(app);
        Look.Dark = UIThemeManager.CurrentTheme == UITheme.Dark;
        app.ThemeChanged += OnThemeChanged;
#if DEMO_TOOL
        var bridge = new RevitBridge(); // models can only be shown on screen from here, not from an event
        app.ControlledApplication.ApplicationInitialized += (_, _) => bridge.Run(SelfTest.RunIfAsked);
#endif
        return Result.Succeeded;
    }

    public Result OnShutdown(UIControlledApplication app)
    {
        app.ThemeChanged -= OnThemeChanged;
        return Result.Succeeded;
    }

    private void OnThemeChanged(object? sender, ThemeChangedEventArgs e)
    {
        _ribbon?.Paint();
        Look.Dark = UIThemeManager.CurrentTheme == UITheme.Dark;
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
            _window = new QaWindow(new RevitBridge(), new RuleLibrary(Path.Combine(App.Folder, "rules"), App.UserRules));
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
