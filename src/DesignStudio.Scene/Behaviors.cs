using System.Globalization;
using System.Text.RegularExpressions;
using DesignStudio.Scene.Qml;

namespace DesignStudio.Scene;

/// <summary>A <c>Behavior on prop { NumberAnimation { ... } }</c>: each new value of the property animates there.</summary>
/// <param name="Duration">How long the change takes, in milliseconds.</param>
/// <param name="Easing">The easing curve's name, without <c>Easing.</c>.</param>
public sealed record BehaviorSpec(string Property, double Duration, string Easing, string Kind);

/// <summary>Reading the <c>Behavior on</c> members an item keeps as code.</summary>
public static partial class Behaviors
{
    [GeneratedRegex(@"^Behavior\s+on\s+(?<prop>[\w.]+)\s*(?<body>\{[\s\S]*\})\s*$")]
    private static partial Regex Pattern();

    /// <summary>The behaviors on an item, skipping ones set <c>enabled: false</c> and ones that cannot be read.</summary>
    public static IReadOnlyList<BehaviorSpec> Read(Item item)
    {
        var result = new List<BehaviorSpec>();
        foreach (var text in item.Preserved)
        {
            var m = Pattern().Match(text.Trim());
            if (!m.Success)
                continue;
            QmlObject behavior;
            try
            {
                behavior = QmlParser.Parse("Behavior " + m.Groups["body"].Value).Root;
            }
            catch (QmlSyntaxException)
            {
                continue;
            }
            if (TransitionSpec.ExprOf(behavior, "enabled") == "false")
                continue;
            var prop = m.Groups["prop"].Value;
            var animations = TransitionSpec.AnimationsIn(behavior);
            if (animations.Count > 0)
            {
                var length = animations.Max(a => a.Delay + a.Duration);
                result.Add(new BehaviorSpec(prop, length, animations[0].Easing, animations[0].Kind));
                continue;
            }
            // SmoothedAnimation and SpringAnimation follow a speed, not a duration: shown as an eased move.
            var follower = behavior.Members.Select(x => x.Kind).OfType<QmlMemberKind.Object>().Select(o => o.Value)
                .FirstOrDefault(o => QmlReader.Unqualified(o.TypeName) is "SmoothedAnimation" or "SpringAnimation");
            if (follower is not null)
            {
                var duration = TransitionSpec.ExprOf(follower, "duration") is { } d
                    && double.TryParse(d, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v : 300;
                var kind = QmlReader.Unqualified(follower.TypeName);
                result.Add(new BehaviorSpec(prop, duration, kind == "SpringAnimation" ? "OutBack" : "OutQuad", kind));
            }
        }
        return result;
    }
}
