using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SignoffBIM.Core;
using SignoffBIM.Revit;

namespace SignoffBIM.UI;

public partial class QaWindow : Window
{
    private readonly RuleLibrary _rules;

    private readonly RevitBridge _bridge;
    private readonly List<FixResult> _log = new();
    private List<CheckResult> _results = new();
    private Document? _doc;
    private CheckInfo? _info;
    private string _checked = "";
    private bool _fixing, _ticking;
    private const string Next = "You will see every change before it is made.";
    private readonly System.Collections.ObjectModel.ObservableCollection<string> _names = new();

    public QaWindow(RevitBridge bridge, RuleLibrary rules)
    {
        InitializeComponent();
        Look.Apply(this);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        _rules = rules;
        _bridge = bridge;
        _bridge.ShowError = message => MessageBox.Show(this, message, "SignoffBIM", MessageBoxButton.OK, MessageBoxImage.Warning);
        Closed += (_, _) => _bridge.Dispose();
        // Sit low on the screen so the zoomed element, centred in Revit's view, stays visible above.
        Left = Math.Max(0, SystemParameters.WorkArea.Right - Width - 20);
        Top = SystemParameters.WorkArea.Bottom - Height - 10;

        Title = $"SignoffBIM {App.Version}";
        Profiles.ItemsSource = _names;
        RefreshNames();
        Profiles.SelectedIndex = 0; // also triggers the first check
    }

    /// <summary>Changes the list in place, so the chosen rule file stays chosen.</summary>
    private void RefreshNames()
    {
        List<string> now = _rules.Names();
        if (_rules.Problem.Length > 0) Status.Text = _rules.Problem;
        foreach (string gone in _names.Except(now).ToList()) _names.Remove(gone);
        for (int i = 0; i < now.Count; i++) if (!_names.Contains(now[i])) _names.Insert(i, now[i]);
    }

    public void Scan() => Ask(ScanNow);

    /// <summary>Says that Revit is busy until it gets to the work. Revit waits for the command or dialog the user has open.</summary>
    private bool Ask(Action<UIApplication> work)
    {
        const string waiting = "Waiting for Revit. If this stays, finish or cancel the command that is open in Revit.";
        string before = Status.Text == waiting ? "" : Status.Text;
        Status.Text = waiting;
        bool accepted = _bridge.Run(app =>
        {
            if (Status.Text == waiting) Status.Text = before;
            work(app);
        });
        if (!accepted) (Status.Text, _fixing) = (before, false); // a refusal forgets all waiting work
        return accepted;
    }

    private void ScanNow(UIApplication app)
    {
        // Clear first: if the check cannot run, old results must not stay on screen as if they were new.
        string? keep = (Requirements.SelectedItem as CheckResult)?.Title;
        _results = new List<CheckResult>();
        _info = null;
        Requirements.ItemsSource = Issues.ItemsSource = null;
        Heading.Text = "Not checked";
        Heading.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        Detail.Text = Source.Text = Status.Text = "";
        ShowTicks();

        if (Profiles.SelectedItem is not string chosen)
        {
            Status.Text = _rules.Problem.Length > 0 ? _rules.Problem
                : _names.Count > 0 ? "Choose the rule file to check against." : $"No rule files found. Add one to {_rules.UserFolder}";
            return;
        }
        Document? doc = app.ActiveUIDocument?.Document;
        if (doc == null || doc.IsFamilyDocument) { Status.Text = "Open a project (not a family) and check again."; return; }
        if (_doc == null || !_doc.IsValidObject || !_doc.Equals(doc)) _log.Clear(); // the log belongs to one model
        _doc = doc;
        // An undo in Revit does not tell us, so re-check the log against the model.
        for (int i = 0; i < _log.Count; i++) _log[i] = Fixer.Verify(doc, _log[i]);

        var timer = Stopwatch.StartNew();
        if (!File.Exists(_rules.PathOf(chosen)))
        {
            RefreshNames();
            throw new InvalidOperationException($"The rule file '{chosen}' no longer exists. Choose another.");
        }
        bool usersFile = _rules.IsUsers(chosen);
        RuleSet profile = RuleSet.Load(_rules.PathOf(chosen), Scanner.CategoryNames);
        _results = new Scanner(doc, profile).Run();
        _info = new CheckInfo(doc.Title, DateTime.Now, profile.Name, profile.Source, chosen, usersFile, App.Version);

        (Heading.Text, string colour) = CheckResult.OverallOf(_results) switch
        {
            Overall.NotReady => ("Not ready", "Fail"),
            Overall.Passed => ("Passed", "Pass"),
            _ => ("To confirm", "Manual")
        };
        Heading.SetResourceReference(TextBlock.ForegroundProperty, colour);
        Detail.Text = CheckResult.Counts(_results);
        Source.Text = $"{_info.Model}. {_info.Source}{(usersFile ? " (your own rule file)" : "")}";
        foreach (Issue i in _results.SelectMany(r => r.Issues).Where(i => i.CanFix)) i.PropertyChanged += (_, _) => { if (!_ticking) ShowTicks(); };
        _checked = $"Checked in {timer.Elapsed.TotalSeconds:0.0} s. Select a requirement to see what was found. Double-click a finding to zoom to it.";
        Status.Text = _checked;
        List<CheckResult> rows = CheckResult.WorkFirst(_results); // the report keeps the order of the rule file
        Requirements.ItemsSource = rows;
        Requirements.SelectedItem = rows.FirstOrDefault(r => r.Title == keep) ?? rows.FirstOrDefault();
        if (_rules.Problem.Length > 0) Status.Text = _rules.Problem;
    }

    private void OnRequirement(object sender, SelectionChangedEventArgs e)
    {
        if (Requirements.SelectedItem is not CheckResult r)
        {
            Issues.ItemsSource = null;
            Chosen.Text = Nothing.Text = "";
            ShowTicks();
            return;
        }
        var view = new ListCollectionView(r.Issues);
        if (r.Issues.Any(i => i.Group.Length > 0)) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Issue.Group)));
        Issues.ItemsSource = view;
        Chosen.Text = r.Title;
        Nothing.Text = r.Issues.Count > 0 ? "" : r.IsManual ? "Nothing to list. Confirm this one by hand." : "Nothing was found.";
        ShowTicks();
        Status.Text = r.IsManual ? "This one needs a person. " + r.Note : r.Note.Length > 0 ? "Note: " + r.Note : Review.IsEnabled ? Next : _checked;
    }

    /// <summary>Stops results from one model being applied to another.</summary>
    /// <param name="shown">The results the user was looking at. A check that was waiting may have replaced them since.</param>
    private UIDocument RequireScannedModel(UIApplication app, CheckInfo? shown)
    {
        if (!ReferenceEquals(shown, _info)) throw new InvalidOperationException("The model was checked again in the meantime, so nothing was done. Look at the new results and try again.");
        if (_info == null) throw new InvalidOperationException("There are no results. Check the model first.");
        UIDocument? ui = app.ActiveUIDocument;
        if (_doc == null || !_doc.IsValidObject || ui == null || !_doc.Equals(ui.Document))
            throw new InvalidOperationException($"These results are for '{_info.Model}'. Switch back to that model or check again.");
        return ui;
    }

    private void ZoomTo(Issue issue)
    {
        if (issue.ElementId < 0) { Status.Text = "This finding is not one element, so there is nothing to zoom to."; return; }
        CheckInfo? shown = _info;
        Ask(app =>
        {
            UIDocument ui = RequireScannedModel(app, shown);
            Document doc = ui.Document;
            IEnumerable<long> wanted = issue.AllIds.Count > 0 ? issue.AllIds : new[] { issue.ElementId };
            List<Element> found = wanted.Select(id => doc.GetElement(new ElementId(id))).Where(x => x != null).ToList();
            if (found.Count == 0) { Status.Text = "That element no longer exists. Check again."; return; }
            if (found.All(x => x is Family or ElementType)) { Status.Text = "A family or type has no place in the model, so there is nothing to zoom to. Find it in the Project Browser or in Purge Unused."; return; }
            if (found[0] is Autodesk.Revit.DB.View view) { ui.ActiveView = view; return; }
            if (doc.GetElement(found[0].OwnerViewId) is Autodesk.Revit.DB.View owner) ui.ActiveView = owner;
            List<ElementId> ids = found.Select(x => x.Id).ToList();
            ui.Selection.SetElementIds(ids);
            ui.ShowElements(ids);

            // A view that has just opened has no usable size yet, so pan once Revit is idle.
            void PanOnce(object? sender, Autodesk.Revit.UI.Events.IdlingEventArgs args)
            {
                app.Idling -= PanOnce;
                if (app.ActiveUIDocument is { } current) LiftAboveWindow(current);
            }
            app.Idling += PanOnce;
        });
    }

    /// <summary>Revit centres what it shows, which is behind this window. Pan so it appears in the gap above.</summary>
    private static void LiftAboveWindow(UIDocument ui)
    {
        Autodesk.Revit.DB.View active = ui.ActiveView;
        if (active is View3D { IsPerspective: true }) return;
        UIView? open = ui.GetOpenUIViews().FirstOrDefault(v => v.ViewId == active.Id);
        if (open == null) return;
        IList<XYZ> corners = open.GetZoomCorners();
        XYZ across = corners[1] - corners[0];
        double height = across.DotProduct(active.UpDirection);
        if (height < 0.01 || Math.Abs(across.DotProduct(active.RightDirection)) < 0.01) return;
        XYZ shift = active.UpDirection * height * 0.3;
        open.ZoomAndCenterRectangle(corners[0] - shift, corners[1] - shift);
    }

    private void OnFix(object sender, RoutedEventArgs e)
    {
        if (_fixing) { Status.Text = "The last fixes are still waiting for Revit. Finish or cancel the command that is open there, or close this window to cancel the fixes."; return; }
        List<Issue> ticked = _results.SelectMany(r => r.Issues).Where(i => i.Selected).ToList();
        if (ticked.Count == 0) return; // the button is off
        CheckInfo? shown = _info;
        if (!ChangesWindow.Confirm(this, ticked)) return;

        _fixing = true;
        _fixing = Ask(app =>
        {
            _fixing = false;
            List<FixResult> done = Fixer.Apply(RequireScannedModel(app, shown).Document, ticked);
            FixLog.Add(_log, done);
            string summary = FixLog.Summary(done);
            // The fixes are in the model now, so say so even if the rule file has been broken since.
            string problem = "";
            try { ScanNow(app); }
            catch (Exception ex) { problem = $"\n\nThe check that followed did not run. {ex.Message}"; }
            Status.Text = problem.Length > 0 ? summary + " The check that followed did not run." : summary;
            if (done.Any(r => !r.IsFixed)) ChangesWindow.ShowSkipped(this, summary, done);
            if (problem.Length > 0) _bridge.ShowError(summary + problem);
        });
    }

    // Check first, so the report always matches the model as it is now.
    private void OnExport(object sender, RoutedEventArgs e) => Ask(app =>
    {
        if (_info != null) RequireScannedModel(app, _info);
        ScanNow(app);
        if (_info != null) Export(_info);
    });

    private void Export(CheckInfo info)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "Excel workbook|*.xlsx", FileName = Report.FileName(info) };
        if (dialog.ShowDialog(this) == true) Save(dialog.FileName, info, path => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }));
    }

    internal void Save(string path, CheckInfo info, Action<string> open)
    {
        try { XlsxWriter.Write(path, Report.Sheets(info, _results, _log)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Not saved. {(File.Exists(path) ? "The existing report was not changed. If it is open in Excel, close it. " : "")}{ex.Message}";
            return;
        }
        Status.Text = $"Saved {path}";
        try { open(path); }
        catch (Win32Exception ex) { Status.Text = $"Saved {path}, but it could not be opened: {ex.Message}"; }
    }

    private void OnScan(object sender, RoutedEventArgs e) => Scan();
    private void OnProfile(object sender, SelectionChangedEventArgs e) => Scan();
    private void OnZoom(object sender, RoutedEventArgs e)
    {
        if (Issues.SelectedItem is Issue issue) ZoomTo(issue); else Status.Text = "Select a finding on the right first.";
    }
    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Ignore double-clicks on headers, scroll bars and the Fix tick box.
        if (e.OriginalSource is FrameworkElement { DataContext: Issue issue } and (TextBlock or Border)) ZoomTo(issue);
    }

    private void OnTickShown(object sender, RoutedEventArgs e)
    {
        List<Issue> shown = Issues.Items.OfType<Issue>().Where(i => i.CanFix).ToList();
        Tick(shown, shown.Any(i => !i.Selected));
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        bool byKey = Clear.IsKeyboardFocused; // the link is about to go
        Tick(_results.SelectMany(r => r.Issues), false);
        if (byKey) ExportReport.Focus();
    }

    private void Tick(IEnumerable<Issue> issues, bool on)
    {
        _ticking = true; // count once, not for each of thousands
        try { foreach (Issue i in issues) i.Selected = on; }
        finally { _ticking = false; }
        ShowTicks();
    }

    /// <summary>The main button counts every requirement. The box in the heading is only about the findings shown.</summary>
    private void ShowTicks()
    {
        int all = _results.SelectMany(r => r.Issues).Count(i => i.Selected);
        Review.Content = all switch { 0 => "Review fixes...", 1 => "Review 1 fix...", _ => $"Review {all} fixes..." };
        Review.IsEnabled = all > 0;
        Review.ToolTip = all > 0 ? Next : "Tick at least one finding first.";
        Clear.Visibility = all > 0 ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
        if (Status.Text == (all > 0 ? _checked : Next)) Status.Text = all > 0 ? Next : _checked;

        List<Issue> shown = (Requirements.SelectedItem as CheckResult)?.Issues.Where(i => i.CanFix).ToList() ?? new();
        int ticked = shown.Count(i => i.Selected);
        TickShown.IsEnabled = shown.Count > 0;
        TickShown.IsChecked = ticked == 0 ? false : ticked == shown.Count ? true : null;
    }

    private void OnRequirementKey(object sender, KeyEventArgs e) => Keys.TabOut(e, Again, Zoom);

    private void OnIssueKey(object sender, KeyEventArgs e)
    {
        UIElement rows = Issues.Items.Count > 0 ? Issues : ExportReport;
        if (TickShown.IsKeyboardFocused) { Keys.TabOut(e, Zoom, rows); return; }
        if (Keys.TabOut(e, TickShown.IsEnabled ? TickShown : Zoom, ExportReport) || e.OriginalSource is not DataGridCell { DataContext: Issue issue }) return;
        if (e.Key == Key.Space) issue.Selected = !issue.Selected;
        else if (e.Key == Key.Enter) ZoomTo(issue);
        else return;
        e.Handled = true;
    }

    private void OnRulesMenu(object sender, RoutedEventArgs e)
    {
        Rules.ContextMenu.PlacementTarget = Rules;
        Rules.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        Rules.ContextMenu.IsOpen = true;
    }
    private void OnProfilesOpened(object? sender, EventArgs e) => RefreshNames();

    private void OnNewRules(object sender, RoutedEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(_rules.UserFolder);
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Name the new rule file, for example after the client", Filter = "Rule file|*.json",
                InitialDirectory = _rules.UserFolder, OverwritePrompt = false
            };
            if (dialog.ShowDialog(this) != true) return;
            if (!string.Equals(Path.GetDirectoryName(dialog.FileName), _rules.UserFolder, StringComparison.OrdinalIgnoreCase))
            {
                Status.Text = $"Not created. Rule files must be in {_rules.UserFolder}";
                return;
            }
            string name = RuleLibrary.NameFrom(dialog.FileName);
            string path = _rules.Create(name);
            RefreshNames();
            Profiles.SelectedItem = name;
            OpenInNotepad(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Status.Text = $"Could not create the rule file: {ex.Message}";
        }
    }

    private void OnRules(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedItem is not string chosen) return;
        try
        {
            string path = _rules.PathToEdit(chosen);
            OpenInNotepad(path);
            Status.Text = $"Editing your copy: {path}. Save it, then press Check again.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception)
        {
            Status.Text = $"Could not open the rule file: {ex.Message}";
        }
    }

    /// <summary>By full path, so that a program with the same name in another folder can never run instead.</summary>
    private static void OpenInNotepad(string file) =>
        Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "notepad.exe"), $"\"{file}\""));
}
