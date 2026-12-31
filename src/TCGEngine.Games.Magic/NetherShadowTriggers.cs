// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "At the beginning of your upkeep, if Nether Shadow is in your graveyard with
/// three or more creature cards above it, you may put Nether Shadow onto the
/// battlefield." (Nether Shadow): a graveyard upkeep trigger (CR 113.6k) gated
/// on the graveyard order above the card itself.
/// </summary>
internal static partial class NetherShadowTriggers
{
    [GeneratedRegex(@"\AAt the beginning of your upkeep, if (?<who>.+?) is in your graveyard with (?<n>three|\d+) or more creature cards above it, you may put \k<who> onto the battlefield\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string text, int index)
    {
        if (Line().Match(text.Trim()) is not { Success: true } match || match.Groups["who"].Value != card.Name) return null;
        var threshold = match.Groups["n"].Value == "three" ? 3
            : int.Parse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
        return new TriggeredAbility($"{card.Id}:trigger{index}", card.Name, TriggerType.OnTurnStart, [], [],
            [new OptionalTriggerEffect([new ReturnSourceFromGraveyardEffect(ReturnSourceFromGraveyardEffect.Battlefield)])],
            text.Trim(), [new NetherShadowCondition(threshold)], needsOnBattlefield: false, step: nameof(MagicPhase.Upkeep));
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep), Costs.Count: 0, Targets.Count: 0,
            NeedsOnBattlefield: false, Conditions: [NetherShadowCondition condition],
            Effects: [OptionalTriggerEffect { Inner: [ReturnSourceFromGraveyardEffect { Mode: ReturnSourceFromGraveyardEffect.Battlefield }] }] }
        && Line().Match(ability.Text) is { Success: true } match
        && match.Groups["who"].Value == definition.Name
        && (match.Groups["n"].Value == "three" ? 3
            : int.Parse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture)) == condition.Threshold;

    internal static int ThresholdOf(string text) =>
        Line().Match(text.Trim()) is { Success: true } match
            ? match.Groups["n"].Value == "three" ? 3
            : int.Parse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture)
            : 0;
}

/// <summary>"~ is in your graveyard with N or more creature cards above it" at your upkeep.</summary>
internal sealed class NetherShadowCondition(int threshold) : ICondition
{
    internal int Threshold { get; } = threshold;

    public bool IsMet(EffectContext context)
    {
        var state = context.State;
        if (state.Cards.TryGet(context.Resolution.Source) is not { } card
            || card.Zone.Kind != ZoneKind.Graveyard || !state.IsActivePlayer(card.Owner)) return false;
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Owner));
        var index = graveyard.IndexOf(card.Id);
        if (index < 0) return false;
        var above = 0;
        for (var i = 0; i < index; i++)
            if (MagicRules.HasCurrentType(state, graveyard.Order[i], MagicCardTypes.Creature)) above++;
        return above >= Threshold;
    }

    public string Describe() => $"it is in your graveyard with {Threshold} or more creature cards above it";
}
