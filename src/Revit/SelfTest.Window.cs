#if DEMO_TOOL
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using SignoffBIM.Core;
using SignoffBIM.UI;

namespace SignoffBIM.Revit;

/// <summary>Opens the real window on a test model and presses its buttons. It goes on after DONE, because Revit must be free to answer.</summary>
public sealed partial class SelfTest
{
    private const string WindowRules = """
        { "name": "Window test", "source": "A test", "requirements": [
          { "title": "Same marks", "check": "duplicateMarks", "marks": [ { "category": "OST_StructuralColumns", "prefix": "T-" } ] },
          { "title": "Empty marks", "check": "missingMarks", "marks": [ { "category": "OST_StructuralColumns", "prefix": "T-" } ] },
          { "title": "Pins", "check": "pinned", "targets": [ "grids", "levels" ] },
          { "title": "Families", "check": "unusedFamilies" },
          { "title": "Tags", "check": "emptyElevationTags" },
          { "title": "By hand", "check": "manual", "note": "Ask the client." } ] }
        """;

    private string _said = "";

    private async void WindowChecks()
    {
        RevitBridge? lastBridge = null;
        Action putThemeBack = KeepTheme();
        try
        {
            string file = Path.Combine(_folder, "Sample model.rvt"), rules = Path.Combine(_folder, "window-rules");
            Document doc = OpenCopy("Snowdon Towers Sample Structural.rvt", "Sample model.rvt");
            List<ElementId> columns = Columns(doc).Take(6).Select(c => c.Id).ToList();
            Change(doc, () => { foreach (ElementId c in columns) doc.GetElement(c).get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("SAME"); });
            Change(doc, () => ElevationMarker.CreateElevationMarker(doc, First<ViewFamilyType>(doc, t => t.ViewFamily == ViewFamily.Elevation).Id, XYZ.Zero, 50));
            doc.Save();
            doc.Close(false);
            string copy = Path.Combine(_folder, "Copy of sample model.rvt");
            File.Copy(file, copy, true);
            var ui = new UIApplication(_app);
            ui.OpenAndActivateDocument(copy);
            doc = ui.OpenAndActivateDocument(file).Document;
            Directory.CreateDirectory(rules);
            string first = Path.Combine(rules, "First.json");
            File.WriteAllText(first, WindowRules);
            File.WriteAllText(Path.Combine(rules, "Manual.json"), "{ \"requirements\": [ { \"title\": \"By hand\", \"check\": \"manual\" } ] }");

            RevitBridge bridge = new(), pictureBridge = new();
            lastBridge = new(); // all now: Revit refuses to make one later
            _bridges.AddRange(new[] { bridge, pictureBridge, lastBridge });
            var supplied = new RuleLibrary(Path.Combine(App.Folder, "rules"), Path.Combine(_folder, "own-rules"));
            QaWindow office = new(pictureBridge, supplied);
            office.Profiles.SelectedItem = "Office standard";
            office.Show();
            QaWindow window = new(bridge, new RuleLibrary(Path.Combine(_folder, "none"), rules));
            bridge.ShowError = message => _said = message;
            window.Show();
            bridge.Run(_ => _app.FailuresProcessing += OnFailures); // the other tests have stopped listening by now

            await Until(() => office.Detail.Text.Length > 0);
            office.Requirements.SelectedItem = office.Requirements.Items.Cast<CheckResult>().Single(r => r.Title == "Links are pinned");
            for (int i = 0; i < 3; i++) await Wait(); // the lists fit their columns a moment later
            Picture(office, "check-results");
            Check("window: supplied rules are not called the user's own", Info(office) is { RuleFile: "Office standard", IsUsersFile: false } && !office.Source.Text.EndsWith("(your own rule file)"), office.Source.Text);
            office.Close();
            await Steps(doc, copy, columns, window, bridge, first);

            // A last window stays open for what a test cannot press: Windows' own Save window, Notepad and Excel.
            new QaWindow(lastBridge, supplied).Show();
        }
        catch (Exception ex) { Check("window: ran to the end", false, $"{ex.GetType().Name}: {ex.Message} {ex.StackTrace}"); }
        finally
        {
            lastBridge?.Run(_ => putThemeBack());
            lastBridge?.Run(_ => _app.FailuresProcessing -= OnFailures); // from here on a person answers Revit's messages
            Log("WINDOW DONE");
        }
    }

    private static CheckInfo? Info(QaWindow window) =>
        (CheckInfo?)typeof(QaWindow).GetField("_info", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window);

    private async Task Steps(Document doc, string copy, List<ElementId> columns, QaWindow window, RevitBridge bridge, string rules)
    {
        List<CheckResult> Results() => ((IEnumerable<CheckResult>?)window.Requirements.ItemsSource)?.ToList() ?? new();
        List<FixResult> Logged() => (List<FixResult>)typeof(QaWindow).GetField("_log", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(window)!;
        async Task Answered() { bool done = false; bridge.Run(_ => done = true); await Until(() => done); }
        void Tick(string title) { window.Requirements.SelectedItem = Results().Single(r => r.Title == title); Press(window.TickShown); }

        await Answered();
        Check("window: first check", window.Heading.Text == "Not ready" && window.Detail.Text.EndsWith("automatic checks failed, 1 to confirm by hand") && Results().Count == 6, window.Detail.Text);
        Picture(window, "1-window");
        Check("window: the report will name the user's own rule file", Info(window) is { RuleFile: "First", IsUsersFile: true } info && info.Version == App.Version && window.Source.Text.EndsWith("(your own rule file)"), window.Source.Text);
        window.Requirements.SelectedItem = Results().Single(r => r.Title == "By hand");
        Check("window: manual message", window.Status.Text == "This one needs a person. Ask the client.", window.Status.Text);
        Press(window, "Check again");
        await Answered();
        Check("window: the message is still there after checking again", window.Status.Text == "This one needs a person. Ask the client.", window.Status.Text);
        window.Requirements.SelectedItem = Results().Single(r => r.Title == "Pins");
        Check("window: the message goes with the next choice", window.Status.Text.StartsWith("Checked in"), window.Status.Text);

        async Task Zoom(string title)
        {
            window.Requirements.SelectedItem = Results().Single(r => r.Title == title);
            window.Issues.SelectedIndex = 0;
            Press(window, "Zoom to element");
            await Answered();
        }
        await Zoom("Families");
        Check("window: a family has nothing to zoom to", window.Status.Text.Contains("Purge Unused"), window.Status.Text);
        // Revit asks before it searches closed views, so open one that shows the tag.
        ElementId emptyTag = new(Results().Single(r => r.Title == "Tags").Issues[0].ElementId);
        bridge.Run(app => app.ActiveUIDocument.ActiveView = First<ViewPlan>(doc, v => !v.IsTemplate && new FilteredElementCollector(doc, v.Id).ToElementIds().Contains(emptyTag)));
        await Answered();
        await Zoom("Tags");
        long[] selected = Array.Empty<long>();
        bridge.Run(app => selected = app.ActiveUIDocument.Selection.GetElementIds().Select(i => i.Value).ToArray());
        await Answered();
        Check("window: an empty elevation tag is selected", selected.Length == 1 && selected[0] == emptyTag.Value, window.Status.Text);

        await Looks(window, bridge, Results, Tick, Answered);

        // Look at the list, then cancel.
        Tick("Same marks"); Tick("Pins");
        int ticked = Results().SelectMany(r => r.Issues).Count(i => i.Selected), rows = 0;
        string asked = "";
        WhenChanges(w => { rows = w.Rows.Items.Count; asked = w.Heading.Text; Picture(w, "fix-preview"); Press(w, "Cancel"); });
        Press(window.Review);
        await Answered();
        Check("window: every ticked change is listed", ticked > 8 && rows == ticked && asked == $"Make {ticked} changes?", $"{rows} of {ticked}, {asked}");
        Check("window: Cancel changes nothing", Logged().Count == 0 && Marks(doc, columns).Distinct().Count() == 1);

        // The user confirms fixes for one model while a check of a copy with the same elements is waiting.
        int columnsMarked(Document d) => Marks(d, columns).Count(m => m == "SAME");
        bridge.Run(app => app.OpenAndActivateDocument(copy));
        Press(window, "Check again");
        WhenChanges(w => Press(w, "Apply"));
        Press(window.Review);
        await Answered();
        Document other = _app.Documents.Cast<Document>().Single(d => d.PathName == copy);
        Check("window: fixes chosen for one model never reach its copy", _said.Contains("checked again in the meantime") && columnsMarked(other) == 6 && columnsMarked(doc) == 6 && Logged().Count == 0 && Info(window)!.Model.StartsWith("Copy"), $"{_said} / {Info(window)?.Model}");
        _said = "";
        bridge.Run(app => app.OpenAndActivateDocument(doc.PathName));
        Press(window, "Check again");
        await Answered();
        Tick("Same marks"); Tick("Pins");

        // Apply after one column has changed, and press again before Revit has answered.
        bridge.Run(_ => Change(doc, () => doc.GetElement(columns[3]).get_Parameter(BuiltInParameter.ALL_MODEL_MARK).Set("MINE")));
        await Answered();
        string again = "", reason = "", tip = "";
        WhenChanges(w => Press(w, "Apply"));
        Press(window.Review);
        Press(window.Review);
        again = window.Status.Text;
        WhenChanges(w => { reason = string.Join("; ", w.Rows.Items.Cast<ChangesWindow.Row>().Select(r => r.Reason)); tip = Cells(w).FirstOrDefault(c => c.Text.StartsWith("Skipped"))?.ToolTip as string ?? ""; Picture(w, "3-skipped"); Press(w, "Close"); });
        await Answered();
        Check("window: a second press waits", again.Contains("still waiting"), again);
        Check("window: the skipped fix is shown with its reason", reason == "Skipped: changed since the scan", reason);
        Check("window: a long reason can be read in full", tip == reason, tip);
        Check("window: the result stays in the window", window.Status.Text == $"{ticked - 1} fixed, 1 skipped or failed.", window.Status.Text);
        Check("window: the batch was applied once", Logged().Count == ticked, $"{Logged().Count}");
        Picture(window, "4-after-fixing");

        // Saving, without Windows' own window.
        string report = Path.Combine(_folder, "report.xlsx");
        bool opened = false;
        window.Save(report, Info(window)!, _ => throw new System.ComponentModel.Win32Exception("planned"));
        Check("window: a report that cannot be opened is still saved", File.Exists(report) && window.Status.Text.StartsWith("Saved") && window.Status.Text.Contains("could not be opened"), window.Status.Text);
        using (File.Open(report, FileMode.Open, FileAccess.Read, FileShare.Read)) window.Save(report, Info(window)!, _ => opened = true);
        Check("window: a report that is open elsewhere is not saved", !opened && window.Status.Text.StartsWith("Not saved. The existing report was not changed."), window.Status.Text);

        // One Undo for everything, then the same fixes again.
        bridge.Run(app => app.PostCommand(RevitCommandId.LookupPostableCommandId(PostableCommand.Undo)));
        await Until(() => Marks(doc, columns).Count(m => m == "SAME") == 5);
        Press(window, "Check again");
        await Answered();
        Check("window: one Undo reverses the batch, and the log says so", Logged().Count(r => r.Outcome == FixResult.Reverted) == ticked - 1, Summary(Logged()));
        Tick("Same marks"); Tick("Pins");
        WhenChanges(w => Press(w, "Apply"));
        Press(window.Review);
        await Answered();
        Check("window: fixed again, logged once", Logged().Where(r => r.IsFixed).Select(r => (r.ElementId, r.Kind)).ToList() is var made && made.Count == ticked - 1 && made.Distinct().Count() == made.Count, Summary(Logged()));

        // The rule file breaks between the check and the fix.
        Tick("Empty marks");
        int empty = Results().SelectMany(r => r.Issues).Count(i => i.Selected);
        File.WriteAllText(rules, "{ broken");
        WhenChanges(w => Press(w, "Apply"));
        Press(window.Review);
        await Answered();
        Check("window: fixes are reported although the check failed", empty > 0 && _said.StartsWith($"{empty} fixed") && _said.Contains("did not run") && window.Status.Text.StartsWith($"{empty} fixed"), $"{empty}: {_said}");
        Check("window: no old results", Results().Count == 0 && window.Heading.Text == "Not checked");
        _said = "";
        Press(window, "Export report...");
        await Answered();
        Check("window: nothing to export", _said.Contains("mistake") || _said.Contains("read"), _said);
        File.WriteAllText(rules, WindowRules);
        Press(window, "Check again");
        await Answered();
        Check("window: works again when the file is right", Results().Count == 6 && Logged().Count > 0, window.Heading.Text);

        // The chosen rule file disappears.
        File.Delete(rules);
        _said = "";
        Press(window, "Check again");
        await Answered();
        await Answered();
        Check("window: a deleted rule file clears the results", _said.Contains("no longer exists") && Results().Count == 0 && window.Heading.Text == "Not checked" && window.Status.Text.StartsWith("Choose"), $"{_said} / {window.Status.Text}");
        window.Profiles.SelectedItem = "Manual";
        await Answered();
        Check("window: only manual requirements", window.Heading.Text == "To confirm" && window.Detail.Text == "Nothing was checked automatically, 1 to confirm by hand", window.Detail.Text);

        // Every one of 5,000 changes can be reached.
        var many = Enumerable.Range(1, 5000).Select(i => new Issue { Category = "Column", Element = $"C{i}", Detail = "", ElementId = i, Fix = FixKind.SetMark, Proposed = $"T-{i}" }).ToList();
        bool lastShown = false;
        WhenChanges(w =>
        {
            w.Rows.ScrollIntoView(w.Rows.Items[4999]);
            w.UpdateLayout();
            lastShown = w.Rows.ItemContainerGenerator.ContainerFromIndex(4999) is DataGridRow { IsVisible: true };
            Press(w, "Cancel");
        });
        Check("window: the last of 5,000 changes can be reached", !ChangesWindow.Confirm(window, many) && lastShown);

        // Closed before Revit answers.
        _said = "";
        Press(window, "Check again");
        window.Close();
        await Task.Delay(1500);
        Check("window: closing cancels waiting work without an error", _said == "", _said);
    }

    /// <summary>Ticks, their count, the space bar, both themes and the smallest size. Leaves nothing ticked.</summary>
    private async Task Looks(QaWindow window, RevitBridge bridge, Func<List<CheckResult>> results, Action<string> tick, Func<Task> answered)
    {
        int Ticked() => results().SelectMany(r => r.Issues).Count(i => i.Selected);
        string Main() => (string)window.Review.Content;
        List<string> order = results().Select(r => r.Status).ToList();
        Check("window: what failed comes first, what passed last", order.SequenceEqual(order.OrderBy(o => Array.IndexOf(new[] { "FAIL", "MANUAL", "PASS" }, o))), string.Join(" ", order));
        Check("window: nothing is ticked after a check", Ticked() == 0 && !window.Review.IsEnabled && !window.Clear.IsVisible && window.TickShown.IsChecked == false, Main());

        tick("Same marks");
        int marks = Ticked();
        tick("Pins");
        int both = Ticked();
        Check("window: the main button counts every requirement", marks > 0 && both > marks && Main() == $"Review {both} fixes..." && window.Review.IsEnabled && window.TickShown.IsChecked == true, Main());
        Check("window: it says what comes next", window.Status.Text == "You will see every change before it is made.", window.Status.Text);
        window.Issues.UpdateLayout();
        var pin = (Issue)window.Issues.Items[0];
        void Space() => Descend(window.Issues.ItemContainerGenerator.ContainerFromItem(pin)).OfType<DataGridCell>().First()
            .RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, Key.Space) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        var firstRow = (FrameworkElement)window.Issues.ItemContainerGenerator.ContainerFromItem(pin);
        object? Under(double y) => (window.InputHitTest(firstRow.TranslatePoint(new System.Windows.Point(60, y), window)) as FrameworkElement)?.DataContext;
        Check("window: the mouse reaches all of the first finding", new[] { 4.0, 10, 15, 20, 26 }.All(y => ReferenceEquals(Under(y), pin)));
        Space();
        Check("window: the space bar unticks a finding, and the heading shows that some are ticked", !pin.Selected && window.TickShown.IsChecked == null && Main() == $"Review {both - 1} fixes...", Main());
        Press(window.TickShown);
        Check("window: the heading box then ticks the rest", pin.Selected && Ticked() == both && window.TickShown.IsChecked == true, Main());
        window.Requirements.SelectedItem = results().Single(r => r.Title == "Families");
        Check("window: a requirement without fixes keeps the count", Main() == $"Review {both} fixes..." && !window.TickShown.IsEnabled && window.TickShown.IsChecked == false, Main());

        window.Requirements.SelectedItem = results().Single(r => r.Title == "Same marks");
        List<CheckResult> before = results();
        foreach (UITheme theme in new[] { UITheme.Dark, UITheme.Light })
        {
            bridge.Run(_ => UIThemeManager.CurrentTheme = theme);
            await answered();
            string wanted = theme == UITheme.Dark ? "#FF2B3138" : "#FFF6F7F8";
            Check($"window: an open window follows the {theme} theme and keeps its results and ticks", window.Background.ToString() == wanted && results().SequenceEqual(before) && Ticked() == both, window.Background.ToString());
            Picture(window, $"look-{theme}");
            (double width, double height) = (window.Width, window.Height);
            (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
            for (int i = 0; i < 3; i++) await Wait(); // the lists fit their columns a moment later
            Picture(window, $"look-{theme}-smallest");
            Check($"window: every column fits at the smallest size ({theme})", new[] { window.Requirements, window.Issues }.All(g => g.Columns.Sum(c => c.ActualWidth) <= g.ActualWidth));
            FrameworkElement[] row = { window.StatusBox, window.ExportReport, window.Clear, window.Review };
            double[] edges = row.SelectMany(e => new[] { e.TranslatePoint(new System.Windows.Point(0, 0), window).X, e.TranslatePoint(new System.Windows.Point(e.ActualWidth, 0), window).X }).ToArray();
            double top = window.Heading.TranslatePoint(new System.Windows.Point(0, 0), window).X + window.Detail.ActualWidth, chooser = window.Profiles.TranslatePoint(new System.Windows.Point(0, 0), window).X;
            Check($"window: nothing overlaps at the smallest size ({theme})", edges.SequenceEqual(edges.OrderBy(e => e)) && edges[^1] <= window.ActualWidth && top < chooser && window.Requirements.ActualHeight > 90 && window.Issues.ActualHeight > 60, string.Join(" ", edges.Select(e => $"{e:0}")));
            (window.Width, window.Height) = (width, height);
            for (int i = 0; i < 3; i++) await Wait();
            WhenChanges(w => { Picture(w, $"look-{theme}-changes"); Check($"window: the list of changes follows the {theme} theme", w.Background.ToString() == wanted, w.Background.ToString()); Press(w, "Cancel"); });
            Press(window.Review);
        }

        Press(window.Clear);
        Check("window: Clear unticks every requirement", Ticked() == 0 && !window.Review.IsEnabled && !window.Clear.IsVisible, Main());
        tick("Same marks");
        Press(window, "Check again");
        await answered();
        Check("window: checking again unticks everything", Ticked() == 0 && !window.Review.IsEnabled, Main());

        // 5,000 findings, a page at a time.
        var many = Enumerable.Range(1, 5000).Select(i => new Issue { Category = "Structural Columns", Element = $"C{i}", Detail = "Mark C-1 is already used", ElementId = i, Fix = FixKind.SetMark, Proposed = $"T-{i}" }).ToList();
        System.Collections.IEnumerable shown = window.Issues.ItemsSource;
        window.Issues.ItemsSource = many;
        var timer = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 200; i++) { window.Issues.ScrollIntoView(many[i * 24 + 20]); window.UpdateLayout(); }
        double page = timer.Elapsed.TotalMilliseconds / 200;
        window.Issues.ItemsSource = shown;
        Check("window: 5,000 findings scroll faster than the eye can see", page < 33, $"{page:0.0} ms for each page");
    }

    private static IEnumerable<DependencyObject> Descend(DependencyObject parent) =>
        Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent)).Select(i => System.Windows.Media.VisualTreeHelper.GetChild(parent, i)).SelectMany(c => Descend(c).Prepend(c));

    private static IEnumerable<TextBlock> Cells(DependencyObject parent) =>
        Enumerable.Range(0, System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent)).Select(i => System.Windows.Media.VisualTreeHelper.GetChild(parent, i))
            .SelectMany(c => c is TextBlock t ? new[] { t } : Cells(c));

    private static List<string> Marks(Document doc, IEnumerable<ElementId> ids) => ids.Select(i => Scanner.MarkOf(doc.GetElement(i))).ToList();

    private static async Task Until(Func<bool> ready)
    {
        for (int i = 0; i < 200; i++)
        {
            if (ready()) return;
            await Wait();
        }
        throw new TimeoutException("Revit did not answer in 20 seconds.");
    }

    private static Task Wait()
    {
        var done = new TaskCompletionSource();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(100), DispatcherPriority.Background, (sender, _) => { ((DispatcherTimer)sender!).Stop(); done.TrySetResult(); }, Dispatcher.CurrentDispatcher);
        timer.Start();
        return done.Task;
    }

    /// <summary>The list of changes stops everything until it is answered, so a timer answers it.</summary>
    private static void WhenChanges(Action<ChangesWindow> answer)
    {
        int tries = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            ChangesWindow? open = PresentationSource.CurrentSources.Cast<PresentationSource>().Select(s => s.RootVisual).OfType<ChangesWindow>().FirstOrDefault(w => w.IsVisible);
            if (open == null && ++tries < 100) return;
            timer.Stop();
            if (open != null) answer(open);
        };
        timer.Start();
    }

    private static void Press(Window window, string text) => Press(Buttons(window).Single(b => b.Content as string == text));

    private static void Press(ButtonBase button) =>
        // The real click: raising only the event would not close a dialog on Cancel.
        button.GetType().GetMethod("OnClick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(button, null);

    private static IEnumerable<Button> Buttons(DependencyObject parent) =>
        LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>().SelectMany(c => c is Button b ? new[] { b } : Buttons(c));

    private void Picture(Window window, string name)
    {
        window.UpdateLayout();
        // The part inside the title bar, at twice the size so text stays sharp.
        var inside = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(window, 0);
        var bitmap = new RenderTargetBitmap((int)(inside.ActualWidth * 2), (int)(inside.ActualHeight * 2), 192, 192, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(window);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(bitmap));
        using FileStream file = File.Create(Path.Combine(_folder, name + ".png"));
        png.Save(file);
    }
}
#endif
