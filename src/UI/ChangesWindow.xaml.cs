using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using SignoffBIM.Core;

namespace SignoffBIM.UI;

/// <summary>A scrolling list of fixes: every change before it is made, or every fix that was skipped and why.</summary>
public partial class ChangesWindow : Window
{
    public sealed record Row(string Action, string Element, long Id, string Before, string After, string Reason);

    private ChangesWindow(Window owner, string heading, string hint, IEnumerable<Row> rows)
    {
        InitializeComponent();
        Look.Apply(this);
        Owner = owner;
        Heading.Text = heading;
        Hint.Text = hint;
        Rows.ItemsSource = rows.ToList();
    }

    public static bool Confirm(Window owner, IReadOnlyCollection<Issue> ticked)
    {
        var window = new ChangesWindow(owner, ticked.Count == 1 ? "Make 1 change?" : $"Make {ticked.Count} changes?", "One Undo in Revit reverses them all.",
            ticked.Select(i => new Row(Report.ActionName(i.Fix), $"{i.Category}: {i.Element}", i.ElementId, Shown(i.Current), i.Proposed, "")));
        window.Reason.Visibility = Visibility.Collapsed;
        return window.ShowDialog() == true;
    }

    public static void ShowSkipped(Window owner, string summary, IEnumerable<FixResult> done)
    {
        var window = new ChangesWindow(owner, summary, "These were not changed. The fix log in the report lists them too.",
            done.Where(r => !r.IsFixed).Select(r => new Row(Report.ActionName(r.Kind), r.Element, r.ElementId, Shown(r.Before), r.After, r.Outcome)));
        window.Apply.Visibility = Visibility.Collapsed;
        window.Close_.Content = "Close";
        (window.Before.Header, window.After.Header) = ("When checked", "Proposed");
        window.ShowDialog();
    }

    private static string Shown(string value) => value.Trim().Length == 0 ? "(empty)" : value;

    private void OnKey(object sender, KeyEventArgs e) => Keys.TabOut(e, Apply.IsVisible ? Apply : Close_, Close_);
    private void OnApply(object sender, RoutedEventArgs e) => DialogResult = true;
}
