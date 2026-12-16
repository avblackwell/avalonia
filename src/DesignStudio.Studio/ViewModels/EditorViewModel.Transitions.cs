using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Input;
using DesignStudio.Scene;

namespace DesignStudio.Studio.ViewModels;

/// <summary>The Transitions view: the root's <c>transitions</c>, each with a bar per animation. Transitions the
/// editor can write back are edited here (from, to, reversible, each bar's delay, duration and easing) as one
/// undo step each; the rest are shown and kept as written.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>What a transition's from and to can be: any state, the base state, or a named one.</summary>
    public ObservableCollection<string> TransitionStates { get; } = [];

    public IReadOnlyList<string> TransitionEasings => KeyframeEasings;

    private void RefreshTransitions()
    {
        TransitionStates.Clear();
        TransitionStates.Add("any");
        TransitionStates.Add("base");
        foreach (var state in Document.States)
            TransitionStates.Add(state.Name);
        Transitions.Clear();
        var (member, specs) = TransitionSpec.ReadKept(Document.Root);
        for (var i = 0; i < specs.Count; i++)
        {
            var t = specs[i];
            var index = i;
            var bars = t.Animations.Select((a, n) => new TransitionBarViewModel(
                $"{(a.Targets.Count == 0 ? "all" : string.Join(", ", a.Targets))} · {(a.Properties.Count == 0 ? "changed" : string.Join(", ", a.Properties))}",
                a.Delay, a.Duration, a.Easing,
                t.Lossless ? edit => EditTransition(index, spec => spec with { Animations = spec.Animations.Select((x, k) => k == n ? edit(x) : x).ToList() }) : null)).ToList();
            Transitions.Add(new TransitionRowViewModel(i, t.From, t.To, t.Reversible, t.Lossless, bars, EditTransition));
        }
        AddTransitionCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Replaces the root's transitions with <paramref name="specs"/> as one undo step.</summary>
    private bool WriteTransitions(string label, IReadOnlyList<TransitionSpec> specs)
    {
        var (member, read) = TransitionSpec.ReadKept(Document.Root);
        var text = TransitionSpec.WriteMember(specs, read);
        if (text == member)
            return false;
        var preserved = Document.Root.Preserved;
        Op op = (member, text) switch
        {
            (null, { } added) => new Op.SetPreserved(Document.RootId, [.. preserved, added]),
            ({ } removed, null) => new Op.SetPreserved(Document.RootId, preserved.Where(p => p != removed).ToList()),
            _ => new Op.ReplacePreserved(Document.RootId, member!, text!),
        };
        return Edit(label, [op]);
    }

    private void EditTransition(int index, Func<TransitionSpec, TransitionSpec> edit)
    {
        var specs = TransitionSpec.ReadKept(Document.Root).Specs.ToList();
        if (index < 0 || index >= specs.Count || !specs[index].Lossless)
            return;
        specs[index] = edit(specs[index]);
        WriteTransitions("Edit transition", specs);
    }

    /// <summary>Transitions can be added unless the file has them in a form the editor cannot write back.</summary>
    private bool CanAddTransition() =>
        TransitionSpec.ReadKept(Document.Root).Member is not { } member || member.StartsWith("transitions", StringComparison.Ordinal);

    /// <summary>Adds a transition between any states that animates every property a state changes, as Qt Design
    /// Studio does.</summary>
    [RelayCommand(CanExecute = nameof(CanAddTransition))]
    private void AddTransition()
    {
        var specs = TransitionSpec.ReadKept(Document.Root).Specs.ToList();
        var taken = specs.Select(s => s.Name).OfType<string>().ToHashSet();
        var name = "transition";
        for (var n = 1; taken.Contains(name) || Document.FindByName(name) is not null; n++)
            name = $"transition{n}";
        var animations = Document.States.SelectMany(s => s.Overrides.Keys)
            .Distinct()
            .Where(k => Document.Get(k.Item) is not null)
            .Select(k => new TransitionAnimation([Document[k.Item].Name], [k.Prop], 0, 150, "Linear"))
            .ToList();
        specs.Add(new TransitionSpec("*", "*", false, animations, name));
        WriteTransitions($"Add {name}", specs);
    }

    [RelayCommand]
    private void DeleteTransition(TransitionRowViewModel? row)
    {
        var specs = TransitionSpec.ReadKept(Document.Root).Specs.ToList();
        if (row is null || row.Index >= specs.Count || !CanAddTransition())
            return;
        specs.RemoveAt(row.Index);
        WriteTransitions("Delete transition", specs);
    }
}
