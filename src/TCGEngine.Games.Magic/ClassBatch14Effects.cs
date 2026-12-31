// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each Beast, Camel, Horse, Elephant, and Wolf creature you control is a Mount in addition to
/// its other types and has saddle 2." (Jandor, Fortuned Traveler): a live type grant read from
/// the battlefield by the type projection (MagicRules.CurrentTypeSymbols), plus the granted
/// saddle requirement (Saddle.RequirementOf(state, id)).
/// </summary>
internal static partial class JandorMountGrant
{
    [GeneratedRegex(@"\AEach (?<types>.+?) creature you control is a Mount in addition to its other types and has saddle (?<n>\d+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LinePattern();

    internal static bool IsLine(string line, string cardName) => LinePattern().IsMatch(line.Trim());

    private static (string[] Types, int Requirement)? ReadLine(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var match = LinePattern().Match(field.Trim());
            if (!match.Success) continue;
            var types = match.Groups["types"].Value.Split(',')
                .SelectMany(part => part.Split(" and ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                .Select(part => CreatureTypes.Normalize(part.Trim()))
                .Where(part => part.Length > 0 && CreatureTypes.Canonical.ContainsKey(part))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (types.Length == 0
                || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var requirement))
                return null;
            return (types, requirement);
        }
        return null;
    }

    private static bool IsSource(MatchState state, CardInstance candidate, PlayerId controller) =>
        !candidate.IsFaceDown && candidate.Zone.Kind == ZoneKind.Battlefield && candidate.Controller == controller
        && ReadLine(state.Cards.GetDefinition(candidate.Id)) is not null;

    /// <summary>Whether the Mount type grant applies to this permanent right now (layer 4 type addition).</summary>
    internal static bool Applies(MatchState state, CardInstance card, IReadOnlyList<string> types)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
        if (!types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase)) return false;
        if (types.Contains("Mount", StringComparer.OrdinalIgnoreCase)) return false;
        var subtypes = CreatureTypes.Read(types);
        return state.Battlefields.Any(source => IsSource(state, source, card.Controller)
            && ReadLine(state.Cards.GetDefinition(source.Id)) is { } grant
            && grant.Types.Any(subtypes.Contains));
    }

    /// <summary>The saddle requirement this grant gives a permanent, or null when it gives none.</summary>
    internal static int? GrantedRequirement(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } card) return null;
        if (!MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)) return null;
        foreach (var source in state.Battlefields)
        {
            if (!IsSource(state, source, card.Controller) || ReadLine(state.Cards.GetDefinition(source.Id)) is not { } grant) continue;
            if (grant.Types.Any(type => MagicRules.HasCurrentSubtype(state, id, type))) return grant.Requirement;
        }
        return null;
    }
}

/// <summary>
/// "Whenever a saddled creature you control attacks, it gets +2/+2 until end of turn. Draw a
/// card. Create a Food token." (Jandor): one trigger per saddled attacker, collected per
/// declared attacker with that attacker as the event object.
/// </summary>
internal static class JandorWatcher
{
    internal const string Head = "Whenever a saddled creature you control attacks, ";

    internal static IReadOnlyList<IEffect>? Effects(string body)
    {
        var text = ExactActivationBody.WithoutReminder(body.Trim());
        var split = text.IndexOf(". ", StringComparison.Ordinal);
        if (split <= 0) return null;
        if (AttacksAloneTriggers.ObjectBody(text[..(split + 1)]) is not { } pump) return null;
        if (ExactTriggerBody.Read(text[(split + 2)..], "") is not { Count: > 0 } rest
            || rest.Any(ExactTriggerBody.IsQuestion)) return null;
        return [.. pump, .. rest];
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (!text.StartsWith(Head, StringComparison.Ordinal) || Effects(text[Head.Length..]) is not { } effects) return null;
        return new TriggeredAbility(id, Head.TrimEnd(' ', ','), TriggerType.OnAttacks, [], [], effects, text,
            [new SaddledCreatureAttackCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        return ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            && conds is [SaddledCreatureAttackCondition]
            && ability.Text.StartsWith(Head, StringComparison.Ordinal)
            && Effects(ability.Text[Head.Length..]) is { } expected
            && expected.Count == ability.Effects.Count
            && expected.Zip(ability.Effects).All(pair => pair.First.GetType() == pair.Second.GetType() && pair.First.Id == pair.Second.Id);
    }
}
