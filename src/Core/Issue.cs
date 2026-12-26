using System.Collections.Generic;
using System.ComponentModel;

namespace SignoffBIM.Core;

public enum FixKind { None, SetMark, ApplyViewTemplate, Pin }

/// <summary>One finding: a row in the right-hand grid.</summary>
public sealed class Issue : INotifyPropertyChanged
{
    public required string Category { get; init; }
    public required string Element { get; init; }
    public required string Detail { get; init; }
    public long ElementId { get; init; } = -1;
    /// <summary>Would tell this element from a later one with the same id. A fix is only made if it still matches.</summary>
    public string UniqueId { get; init; } = "";
    /// <summary>How many elements this row counts for. 0 is information only.</summary>
    public int Count { get; init; } = 1;
    /// <summary>Set when one row stands for several elements, such as a warning.</summary>
    public IReadOnlyList<long> AllIds { get; init; } = new List<long>();
    /// <summary>Heading to group rows under, such as the warning text.</summary>
    public string Group { get; init; } = "";

    public FixKind Fix { get; init; } = FixKind.None;
    public string Current { get; init; } = "";
    public string Proposed { get; init; } = "";
    public long ProposedId { get; init; } = -1;
    public bool CanFix => Fix != FixKind.None;

    private bool _selected;
    public bool Selected
    {
        get => _selected;
        set
        {
            bool allowed = value && CanFix;
            if (_selected == allowed) return;
            _selected = allowed;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
