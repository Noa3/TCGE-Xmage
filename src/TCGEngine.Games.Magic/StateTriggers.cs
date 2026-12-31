// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When you control no Islands, sacrifice ~." - a state trigger (CR 603.8): it triggers whenever the condition is true and
/// does not trigger again until that ability has left the stack. MagicRules collects it each time state-based actions are
/// checked.
/// </summary>
internal static partial class StateTriggers
{
    [GeneratedRegex(@"\AWhen you control no (?<what>[A-Za-z ]+?), (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Head();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (Head().Match(text) is not { Success: true } match || ControlsNoneCondition.Matcher(match.Groups["what"].Value) is null
            || body(match.Groups["body"].Value) is not { } effects) return null;
        var head = text[..(text.IndexOf(',') )];
        return new TriggeredAbility(id, head, TriggerType.OnStateTrigger, [], [], effects, text,
            [new ControlsNoneCondition(match.Groups["what"].Value)], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnStateTrigger, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [ControlsNoneCondition condition] }
        && Head().Match(ability.Text) is { Success: true } match && match.Groups["what"].Value == condition.What
        && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects);
}

/// <summary>"you control no &lt;things&gt;": none of the source controller's permanents is one (the source excluded for "other").</summary>
internal sealed class ControlsNoneCondition(string what) : ICondition
{
    internal string What { get; } = what;

    internal static Func<MatchState, CardInstanceId, bool>? Matcher(string what)
    {
        var words = what.Split(' ');
        var other = words[0] == "other";
        var rest = other ? string.Join(' ', words[1..]) : what;
        Func<MatchState, CardInstanceId, bool>? kind = rest switch
        {
            "Islands" => (s, id) => MagicRules.HasCurrentSubtype(s, id, "Island"),
            "Swamps" => (s, id) => MagicRules.HasCurrentSubtype(s, id, "Swamp"),
            "Forests" => (s, id) => MagicRules.HasCurrentSubtype(s, id, "Forest"),
            "Mountains" => (s, id) => MagicRules.HasCurrentSubtype(s, id, "Mountain"),
            "Plains" => (s, id) => MagicRules.HasCurrentSubtype(s, id, "Plains"),
            "lands" => (s, id) => MagicRules.HasCurrentType(s, id, MagicCardTypes.Land),
            "creatures" => (s, id) => MagicRules.HasCurrentType(s, id, MagicCardTypes.Creature),
            "artifacts" => (s, id) => MagicRules.HasCurrentType(s, id, MagicCardTypes.Artifact),
            "enchantments" => (s, id) => MagicRules.HasCurrentType(s, id, MagicCardTypes.Enchantment),
            _ => null,
        };
        return kind;
    }

    public bool IsMet(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source
            || Matcher(What) is not { } kind) return false;
        var other = What.StartsWith("other ", StringComparison.Ordinal);
        return !ctx.State.Battlefields.Any(permanent => permanent.Controller == source.Controller
            && (!other || permanent.Id != source.Id) && kind(ctx.State, permanent.Id));
    }

    public string Describe() => $"you control no {What}";
}

/// <summary>"~ can't attack unless defending player controls an Island." for any basic land type (MagicRules.ValidateAttack).</summary>
internal static partial class AttackLandRequirement
{
    [GeneratedRegex(@"\A(?<who>.+) can't attack unless defending player controls (?:a|an) (?<type>Plains|Island|Swamp|Mountain|Forest)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static string? Read(string name, string line) =>
        Sentence().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "This creature"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')])
            ? match.Groups["type"].Value : null;

    internal static string? Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).FirstOrDefault(type => type is not null);
}

/// <summary>"~ attacks each combat if able." (CR 508.1d): MagicRules.ValidateAttack refuses a declaration that leaves out such a
/// creature while adding it would be legal and cost nothing.</summary>
internal static partial class AttackRequirement
{
    [GeneratedRegex(@"\A(?<who>.+) attacks each (?:combat|turn) if able\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static bool Read(string name, string line) =>
        Sentence().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "This creature"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')]);

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Contains(" if able.", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(line => Read(definition.Name, line));
}

/// <summary>
/// "~ can't attack alone.", "~ can't block alone." and "~ can't attack or block alone." (CR 506.5): checked by
/// MagicRules.ValidateAttack and ValidateBlockAssignments against the whole declaration.
/// </summary>
internal static partial class AloneRestriction
{
    [GeneratedRegex(@"\A(?<who>.+) can't (?<what>attack|block|attack or block) alone\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static string? Read(string name, string line) =>
        Sentence().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "This creature"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')])
            ? match.Groups["what"].Value : null;

    private static string? Of(CardDefinition definition) =>
        definition.OracleText.Contains(" alone.", StringComparison.Ordinal)
            ? definition.OracleText.Split('$').Select(line => Read(definition.Name, line)).FirstOrDefault(what => what is not null)
            : null;

    internal static bool CantAttackAlone(CardDefinition definition) => Of(definition) is "attack" or "attack or block";

    internal static bool CantBlockAlone(CardDefinition definition) => Of(definition) is "block" or "attack or block";

    internal static bool Has(CardDefinition definition) => Of(definition) is not null;
}
