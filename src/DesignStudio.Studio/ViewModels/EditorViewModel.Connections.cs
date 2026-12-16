using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Connections view: the selected item's signal handlers, bindings and custom properties.</summary>
public sealed partial class EditorViewModel
{
    [GeneratedRegex(@"^(?<name>on[A-Z]\w*|Component\.on\w+|Keys\.on\w+)\s*:\s*(?<body>[\s\S]*)$")]
    private static partial Regex HandlerMember();

    public ObservableCollection<HandlerRowViewModel> Handlers { get; } = [];
    public ObservableCollection<BindingRowViewModel> Bindings { get; } = [];
    public ObservableCollection<CustomPropertyRowViewModel> CustomProperties { get; } = [];

    /// <summary>The signals the selected item's type has, for "+ Handler".</summary>
    public IReadOnlyList<string> AvailableSignals => Selection is [var id] && Document.Get(id) is { } item
        ? SignalsOf(item.TypeName).Concat(item.Custom.Select(c => $"on{char.ToUpperInvariant(c.Name[0])}{c.Name[1..]}Changed"))
            .Where(s => Handlers.All(h => h.Signal != s)).ToList()
        : [];

    public bool HasSelection => Selection is [_];

    private static IEnumerable<string> SignalsOf(string type)
    {
        IEnumerable<string> own = type switch
        {
            "MouseArea" => ["onClicked", "onPressed", "onReleased", "onDoubleClicked", "onPressAndHold", "onEntered", "onExited", "onPositionChanged", "onWheel"],
            "Button" or "CheckBox" or "Switch" => ["onClicked", "onPressed", "onReleased", "onToggled", "onPressAndHold"],
            "TextField" => ["onAccepted", "onEditingFinished", "onTextChanged"],
            "Slider" => ["onMoved", "onValueChanged"],
            _ => [],
        };
        // A logic helper's outputs change as its inputs do.
        var outputs = Scene.LogicHelpers.Outputs(type).Select(o => $"on{char.ToUpperInvariant(o[0])}{o[1..]}Changed");
        return own.Concat(outputs).Concat(["Component.onCompleted", "onWidthChanged", "onHeightChanged", "onVisibleChanged"]);
    }

    private void RefreshConnections()
    {
        Handlers.Clear();
        Bindings.Clear();
        CustomProperties.Clear();
        OnPropertyChanged(nameof(HasSelection));
        RefreshSignalConnections();
        if (Selection is not [var id] || Document.Get(id) is not { } item)
        {
            OnPropertyChanged(nameof(AvailableSignals));
            return;
        }
        foreach (var member in item.Preserved)
            if (HandlerMember().Match(member) is { Success: true } m)
                Handlers.Add(new HandlerRowViewModel(m.Groups["name"].Value, m.Groups["body"].Value.Trim(), CommitHandler, RemoveHandler, HandlerChoices()));
        foreach (var (prop, value) in item.Props)
            if (value is PropValue.Binding b && !prop.StartsWith("on", StringComparison.Ordinal))
                Bindings.Add(new BindingRowViewModel(prop, b.Source, CommitBinding, RemoveBinding));
        foreach (var custom in item.Custom)
            CustomProperties.Add(new CustomPropertyRowViewModel(custom, CommitCustom, RemoveCustom));
        OnPropertyChanged(nameof(AvailableSignals));
    }

    /// <summary>What the action builder offers for the open file.</summary>
    internal HandlerChoices HandlerChoices()
    {
        var doc = Document;
        IReadOnlyList<string> Functions(string name) => doc.FindByName(name) is { } item
            ? item.Preserved.Select(p => System.Text.RegularExpressions.Regex.Match(p, @"^function\s+(\w+)\s*\(")).Where(m => m.Success)
                .Select(m => m.Groups[1].Value).ToList()
            : [];
        IReadOnlyList<string> Properties(string name)
        {
            if (doc.FindByName(name) is not { } item)
                return [];
            var props = (doc.Types.Get(item.TypeName)?.Props.Select(p => p.Name) ?? [])
                .Concat(["x", "y", "width", "height", "visible", "opacity", "rotation", "scale", "enabled"])
                .Concat(Scene.LogicHelpers.Outputs(item.TypeName))
                .Concat(item.Custom.Select(c => c.Name)).Concat(item.Props.Keys.Where(k => !k.StartsWith("on", StringComparison.Ordinal)));
            return props.Distinct().Order(StringComparer.Ordinal).ToList();
        }
        return new HandlerChoices(doc.AllItems().Select(i => i.Name).Where(n => n.Length > 0).ToList(),
            doc.States.Select(st => st.Name).Prepend("").ToList(), Functions, Properties);
    }

    private List<string> PreservedWith(Item item, string signal, string? code)
    {
        var members = item.Preserved.ToList();
        var index = members.FindIndex(m => HandlerMember().Match(m) is { Success: true } h && h.Groups["name"].Value == signal);
        var text = code is null ? null : $"{signal}: {(code.Contains('\n') && !code.TrimStart().StartsWith('{') ? $"{{\n    {code.Replace("\n", "\n    ")}\n}}" : code)}";
        if (index >= 0 && text is null)
            members.RemoveAt(index);
        else if (index >= 0)
            members[index] = text!;
        else if (text is not null)
            members.Add(text);
        return members;
    }

    private void CommitHandler(HandlerRowViewModel row)
    {
        if (Selection is [var id] && row.Code.Trim() != row.InitialCode)
            Edit($"Edit {row.Signal}", [new Op.SetPreserved(id, PreservedWith(Document[id], row.Signal, row.Code.Trim()))]);
    }

    private void RemoveHandler(HandlerRowViewModel row)
    {
        if (Selection is [var id])
            Edit($"Remove {row.Signal}", [new Op.SetPreserved(id, PreservedWith(Document[id], row.Signal, null))]);
    }

    [RelayCommand]
    private void AddHandler(string? signal)
    {
        if (Selection is [var id] && !string.IsNullOrEmpty(signal))
            Edit($"Add {signal}", [new Op.SetPreserved(id, PreservedWith(Document[id], signal, "console.log(\"" + signal + "\")"))]);
    }

    private void CommitBinding(BindingRowViewModel row)
    {
        if (Selection is [var id] && row.Expression.Trim().Length > 0)
            Edit($"Bind {row.Property}", [new Op.SetProp(id, null, row.Property, new PropValue.Binding(row.Expression.Trim()))]);
    }

    private void RemoveBinding(BindingRowViewModel row)
    {
        if (Selection is [var id])
            Edit($"Remove binding of {row.Property}", [new Op.SetProp(id, null, row.Property, null)]);
    }

    private void ReplaceCustom(string label, Func<List<CustomProperty>, List<CustomProperty>> change)
    {
        if (Selection is [var id])
            Edit(label, [new Op.SetCustomProperties(id, change(Document[id].Custom.ToList()))]);
    }

    private void CommitCustom(CustomPropertyRowViewModel row)
    {
        var name = row.Name.Trim();
        if (!Regex.IsMatch(name, "^[a-z_][A-Za-z0-9_]*$"))
        {
            Status = $"{name} is not a valid property name";
            return;
        }
        var updated = new CustomProperty(row.Type.Trim(), name, row.Value.Trim().Length == 0 ? null : row.Value.Trim(), row.Original.Readonly);
        if (updated != row.Original)
            ReplaceCustom($"Edit property {name}", list => list.Select(c => c == row.Original ? updated : c).ToList());
    }

    private void RemoveCustom(CustomPropertyRowViewModel row) =>
        ReplaceCustom($"Remove property {row.Original.Name}", list => list.Where(c => c != row.Original).ToList());

    [RelayCommand]
    private void AddCustomProperty()
    {
        if (Selection is not [var id])
            return;
        var n = 1;
        while (Document[id].Custom.Any(c => c.Name == $"property{n}"))
            n++;
        ReplaceCustom("Add property", list => [.. list, new CustomProperty("real", $"property{n}", "0")]);
    }
}
