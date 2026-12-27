using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SignoffBIM.UI;

/// <summary>Lets the Tab key leave a list. By itself it would go through every cell, and a list can have thousands.</summary>
internal static class Keys
{
    public static bool TabOut(KeyEventArgs e, UIElement before, UIElement after)
    {
        if (e.Key != Key.Tab || (Keyboard.Modifiers & ModifierKeys.Control) != 0) return false;
        Enter((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? before : after);
        return e.Handled = true;
    }

    /// <summary>Goes to a control. In a list that is the chosen row, or the first one, or the first heading of a grouped list.</summary>
    public static void Enter(UIElement target)
    {
        if (target is not DataGrid { Items.Count: > 0 } list) { target.Focus(); return; }
        object row = list.SelectedItem ?? list.Items[0];
        if (list.Items.Groups == null || list.ItemContainerGenerator.ContainerFromItem(row) != null) list.ScrollIntoView(row);
        list.UpdateLayout();
        if (list.ItemContainerGenerator.ContainerFromItem(row) is DataGridRow { IsVisible: true } shown) shown.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        else if (Find<GroupItem>(list) is { } group) Find<ToggleButton>(group)?.Focus();
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }
}
