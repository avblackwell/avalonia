using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Connections tab: <c>Connections</c> objects that run code when another item signals. Lists those
/// whose target is the selected item or that the selected item holds; adds one for the selection.</summary>
public sealed partial class EditorViewModel
{
    public ObservableCollection<ConnectionRowViewModel> SignalConnectionRows { get; } = [];

    private void RefreshSignalConnections()
    {
        SignalConnectionRows.Clear();
        if (Selection is not [var id])
            return;
        foreach (var (holder, connection) in SignalConnections.All(Document))
        {
            if (holder != id && connection.TargetItem(Document, holder) != id)
                continue;
            var target = connection.TargetItem(Document, holder) is { } t ? Document[t].TypeName : null;
            SignalConnectionRows.Add(new ConnectionRowViewModel(holder, connection, Document[holder].Name,
                target is null ? [] : SignalsOf(target).ToList(), EditConnection, HandlerChoices()));
        }
    }

    /// <summary>Replaces a connection with <paramref name="edited"/>, or removes it when that is null, as one undo step.</summary>
    private void EditConnection(ItemId holder, Connection connection, Connection? edited, string label)
    {
        if (connection.Text is not { } text || !connection.Lossless || !Document.Contains(holder))
            return;
        if (edited is null)
            Edit(label, [new Op.SetPreserved(holder, Document[holder].Preserved.Where(p => p != text).ToList())]);
        else if (!edited.Same(connection))
            Edit(label, [new Op.ReplacePreserved(holder, text, SignalConnections.Write(edited))]);
    }

    /// <summary>Adds <c>Connections { target: selection; function onClicked() {} }</c> to the root.</summary>
    [RelayCommand]
    private void AddSignalConnection()
    {
        if (Selection is not [var id] || Document.Get(id) is not { } item)
            return;
        var signal = SignalsOf(item.TypeName).FirstOrDefault(s => s.StartsWith("on", StringComparison.Ordinal)) ?? "onClicked";
        var text = SignalConnections.Write(new Connection(null, item.Name, [new ConnectionHandler(signal, "", $"console.log(\"{item.Name} {signal[2..].ToLowerInvariant()}\")")]));
        Edit($"Connect {item.Name}", [new Op.SetPreserved(Document.RootId, [.. Document.Root.Preserved, text])]);
    }
}

/// <summary>One <c>Connections</c> object: its target and handlers, editable when the editor can write it back.</summary>
public sealed partial class ConnectionRowViewModel : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
{
    private readonly ItemId _holder;
    private readonly Connection _connection;
    private readonly Action<ItemId, Connection, Connection?, string> _edit;

    public ConnectionRowViewModel(ItemId holder, Connection connection, string holderName, IReadOnlyList<string> signals,
        Action<ItemId, Connection, Connection?, string> edit, HandlerChoices? choices = null)
    {
        _holder = holder;
        _connection = connection;
        _edit = edit;
        HolderName = holderName;
        Target = connection.Target;
        Signals = signals.Where(s => !s.Contains('.') && connection.Handlers.All(h => h.Signal != s)).ToList();
        Handlers = connection.Handlers.Select((h, i) => new HandlerRowViewModel(h.Signal, h.Body,
            row => Replace(i, h with { Body = row.Code.Trim() }, $"Edit {h.Signal}"),
            _ => Replace(i, null, $"Remove {h.Signal}"), choices)).ToList();
    }

    public string HolderName { get; }
    public bool Editable => _connection.Lossless;
    public string Title => $"Connections in {HolderName}";
    public IReadOnlyList<HandlerRowViewModel> Handlers { get; }
    public IReadOnlyList<string> Signals { get; }

    [CommunityToolkit.Mvvm.ComponentModel.ObservableProperty]
    public partial string Target { get; set; }

    [RelayCommand]
    private void CommitTarget()
    {
        if (Target.Trim().Length > 0 && Target.Trim() != _connection.Target)
            _edit(_holder, _connection, _connection with { Target = Target.Trim() }, "Edit connection target");
    }

    [RelayCommand]
    private void AddHandler(string? signal)
    {
        if (signal is null)
            return;
        _edit(_holder, _connection, _connection with { Handlers = [.. _connection.Handlers, new ConnectionHandler(signal, "", "")] }, $"Add {signal}");
    }

    [RelayCommand]
    private void Remove() => _edit(_holder, _connection, null, "Remove connection");

    private void Replace(int index, ConnectionHandler? handler, string label)
    {
        var handlers = _connection.Handlers.ToList();
        if (handler is null)
            handlers.RemoveAt(index);
        else
            handlers[index] = handler;
        _edit(_holder, _connection, _connection with { Handlers = handlers }, label);
    }
}
