using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SignoffBIM.UI;

namespace SignoffBIM.Revit;

/// <summary>
/// One panel on Revit's Add-Ins tab. Autodesk asks for an own tab only when an add-in needs several panels.
/// The arrow below the panel holds what is not needed for a check.
/// </summary>
public sealed class Ribbon
{
    public const string PanelName = "SignoffBIM";

    private readonly List<(PushButton Button, Func<bool, ImageSource> Large, Func<bool, ImageSource> Small)> _buttons = new();

    public Ribbon(UIControlledApplication app)
    {
        RibbonPanel panel = app.CreateRibbonPanel(Tab.AddIns, PanelName);
        PushButtonData check = Data<CheckCommand>("SignoffBIM.Check", "Check\nModel",
            "Checks the model against a client's BIM requirements. You can then zoom to each problem, fix the safe ones and export a report.");
        Add((PushButton)panel.AddItem(check), Icons.CheckLarge, Icons.CheckSmall);
#if DEMO_TOOL
        Add((PushButton)panel.AddItem(Data<DemoErrorsCommand>("SignoffBIM.Demo", "Plant Demo\nErrors",
            "Adds known errors to a demo copy. Only runs if the file name contains DEMO.")), Icons.CheckLarge, Icons.CheckSmall);
#endif
        panel.AddSlideOut();
        IList<RibbonItem> more = panel.AddStackedItems(
            Always<RuleFilesCommand>("SignoffBIM.RuleFiles", "Rule Files", "Opens the folder with your own rule files."),
            Always<HelpCommand>("SignoffBIM.Help", "Help", "Opens the help page. It is on this computer and works without the internet."),
            Always<AboutCommand>("SignoffBIM.About", "About SignoffBIM", "Shows the version, the licence and how your data is handled."));
        Add((PushButton)more[0], dark => Icons.RuleFiles(dark, 32), dark => Icons.RuleFiles(dark, 16));
        Add((PushButton)more[1], dark => Icons.Help(dark, 32), dark => Icons.Help(dark, 16));
        Add((PushButton)more[2], dark => Icons.About(dark, 32), dark => Icons.About(dark, 16));
        Paint();
    }

    /// <summary>Draws the icons for the theme Revit has now.</summary>
    public void Paint()
    {
        bool dark = UIThemeManager.CurrentTheme == UITheme.Dark;
        foreach ((PushButton button, Func<bool, ImageSource> large, Func<bool, ImageSource> small) in _buttons)
        {
            button.LargeImage = large(dark);
            button.Image = small(dark);
        }
    }

    private void Add(PushButton button, Func<bool, ImageSource> large, Func<bool, ImageSource> small)
    {
        button.SetContextualHelp(new ContextualHelp(ContextualHelpType.ChmFile, App.HelpFile)); // F1
        _buttons.Add((button, large, small));
    }

    private static PushButtonData Data<T>(string name, string text, string tip) where T : IExternalCommand =>
        new(name, text, typeof(T).Assembly.Location, typeof(T).FullName) { ToolTip = tip };

    private static PushButtonData Always<T>(string name, string text, string tip) where T : IExternalCommand
    {
        PushButtonData data = Data<T>(name, text, tip);
        data.AvailabilityClassName = typeof(AlwaysAvailable).FullName;
        return data;
    }
}

/// <summary>Without this, Revit turns a button off while no model is open.</summary>
public sealed class AlwaysAvailable : IExternalCommandAvailability
{
    public bool IsCommandAvailable(UIApplication app, CategorySet selected) => true;
}

[Transaction(TransactionMode.Manual)]
public sealed class RuleFilesCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        try
        {
            Directory.CreateDirectory(App.UserRules);
            // By full path, so that a program with the same name in another folder can never run instead.
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{App.UserRules}\""));
            return Result.Succeeded;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            message = $"The folder with your rule files could not be opened. {ex.Message}\n\n{App.UserRules}";
            return Result.Failed;
        }
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class HelpCommand : IExternalCommand
{
    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        if (!File.Exists(App.HelpFile))
        {
            message = $"The help page is missing. Install SignoffBIM again to put it back.\n\n{App.HelpFile}";
            return Result.Failed;
        }
        try { Process.Start(new ProcessStartInfo(App.HelpFile) { UseShellExecute = true }); }
        catch (Win32Exception ex)
        {
            message = $"The help page could not be opened. Open it in your browser instead. {ex.Message}\n\n{App.HelpFile}";
            return Result.Failed;
        }
        return Result.Succeeded;
    }
}

[Transaction(TransactionMode.Manual)]
public sealed class AboutCommand : IExternalCommand
{
    public static readonly string Text =
        "Checks a Revit model against a client's BIM requirements.\n\n"
        + "Nothing leaves your computer. SignoffBIM has no network code and collects nothing.\n\n"
        + "Free under the MIT licence, without any warranty. The full text is in LICENSE.txt, in the folder where SignoffBIM is installed.\n\n"
        + "Autodesk and Revit are trademarks of Autodesk, Inc. SignoffBIM is not made, approved or endorsed by Autodesk.";

    public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
    {
        new TaskDialog("About SignoffBIM") { TitleAutoPrefix = false, MainInstruction = $"SignoffBIM {App.Version}", MainContent = Text }.Show();
        return Result.Succeeded;
    }
}
