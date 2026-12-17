using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>
/// The List Model editor: a grid with one row per <c>ListElement</c> and one column per role. Rows and columns can be
/// added, removed and moved, and roles renamed. Applying is one undo step. Port of <c>list_model_editor.rs</c>.
/// </summary>
public sealed partial class ListModelEditorViewModel : ObservableObject
{
    public ListModelEditorViewModel(ListModelTarget target)
    {
        Title = $"Edit List Model: {target.Name}";
        var roles = ListModels.Roles(target.Elements);
        if (roles.Count == 0)
            roles.Add("name");
        foreach (var role in roles)
            Roles.Add(new ListModelCell(this, role));
        foreach (var element in target.Elements)
            Rows.Add(new ListModelRow(this, roles.Select(r => element.Roles.FirstOrDefault(p => p.Role == r) is { Role: not null } found
                ? ListModels.ValueText(found.Source) : "")));
        if (Rows.Count == 0)
            Rows.Add(new ListModelRow(this, roles.Select(_ => "")));
    }

    public string Title { get; }

    public ObservableCollection<ListModelCell> Roles { get; } = [];
    public ObservableCollection<ListModelRow> Rows { get; } = [];

    /// <summary>The selected row and column, for removing and moving; a cell's focus selects them.</summary>
    [ObservableProperty]
    public partial int SelectedRow { get; set; }

    [ObservableProperty]
    public partial int SelectedColumn { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>The elements applied, once Apply succeeds.</summary>
    public IReadOnlyList<ListElement>? Result { get; private set; }

    public event EventHandler? Done;

    internal void Focused(ListModelCell cell)
    {
        var column = Roles.IndexOf(cell);
        if (column >= 0)
        {
            SelectedColumn = column;
            return;
        }
        for (var r = 0; r < Rows.Count; r++)
            if (Rows[r].Cells.IndexOf(cell) is var c and >= 0)
                (SelectedRow, SelectedColumn) = (r, c);
    }

    [RelayCommand]
    private void AddRow()
    {
        var at = Math.Clamp(SelectedRow + 1, 0, Rows.Count);
        Rows.Insert(at, new ListModelRow(this, Roles.Select(_ => "")));
        SelectedRow = at;
    }

    [RelayCommand]
    private void RemoveRow()
    {
        if (Rows.Count <= 1 || SelectedRow < 0 || SelectedRow >= Rows.Count)
            return;
        Rows.RemoveAt(SelectedRow);
        SelectedRow = Math.Min(SelectedRow, Rows.Count - 1);
    }

    [RelayCommand]
    private void MoveRow(string? direction)
    {
        var to = SelectedRow + (direction == "Down" ? 1 : -1);
        if (SelectedRow < 0 || SelectedRow >= Rows.Count || to < 0 || to >= Rows.Count)
            return;
        Rows.Move(SelectedRow, to);
        SelectedRow = to;
    }

    [RelayCommand]
    private void AddColumn()
    {
        var n = 1;
        while (Roles.Any(r => r.Text == $"role{n}"))
            n++;
        var at = Math.Clamp(SelectedColumn + 1, 0, Roles.Count);
        Roles.Insert(at, new ListModelCell(this, $"role{n}"));
        foreach (var row in Rows)
            row.Cells.Insert(at, new ListModelCell(this, ""));
        SelectedColumn = at;
    }

    [RelayCommand]
    private void RemoveColumn()
    {
        if (Roles.Count <= 1 || SelectedColumn < 0 || SelectedColumn >= Roles.Count)
            return;
        Roles.RemoveAt(SelectedColumn);
        foreach (var row in Rows)
            row.Cells.RemoveAt(SelectedColumn);
        SelectedColumn = Math.Min(SelectedColumn, Roles.Count - 1);
    }

    [RelayCommand]
    private void MoveColumn(string? direction)
    {
        var to = SelectedColumn + (direction == "Right" ? 1 : -1);
        if (SelectedColumn < 0 || SelectedColumn >= Roles.Count || to < 0 || to >= Roles.Count)
            return;
        Roles.Move(SelectedColumn, to);
        foreach (var row in Rows)
            row.Cells.Move(SelectedColumn, to);
        SelectedColumn = to;
    }

    /// <summary>The grid as elements, or an error naming a role that cannot be one.</summary>
    public IReadOnlyList<ListElement>? Typed(out string? error)
    {
        var roles = Roles.Select(r => r.Text.Trim()).ToList();
        for (var i = 0; i < roles.Count; i++)
        {
            if (!ListModels.ValidRole(roles[i]))
            {
                error = $"\"{roles[i]}\" cannot name a role: start with a lowercase letter and use letters, digits or _";
                return null;
            }
            if (roles.Take(i).Contains(roles[i]))
            {
                error = $"The role \"{roles[i]}\" is used twice";
                return null;
            }
        }
        error = null;
        return Rows.Select(row => new ListElement(roles.Zip(row.Cells, (role, cell) => (role, ListModels.ValueSource(cell.Text))).ToList())).ToList();
    }

    [RelayCommand]
    private void Apply()
    {
        if (Typed(out var error) is not { } elements)
        {
            Error = error;
            return;
        }
        Result = elements;
        Done?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        Done?.Invoke(this, EventArgs.Empty);
    }
}

public sealed partial class ListModelRow(ListModelEditorViewModel editor, IEnumerable<string> values) : ObservableObject
{
    public ObservableCollection<ListModelCell> Cells { get; } = new(values.Select(v => new ListModelCell(editor, v)));
}

/// <summary>A role name or a value in the grid.</summary>
public sealed partial class ListModelCell(ListModelEditorViewModel editor, string text) : ObservableObject
{
    [ObservableProperty]
    public partial string Text { get; set; } = text;

    public void Focus() => editor.Focused(this);
}
