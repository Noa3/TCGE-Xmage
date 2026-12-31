// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class PowerSinkRecipe
{
    /// <summary>Whether this definition is Power Sink in either printed wording (the taps-and-empties
    /// rider is what SpellInterpreter.WithPowerSink reads; AnnouncedXSpell cannot own it because its
    /// text carries a braced {X} the announced-X candidate check refuses).</summary>
    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Power Sink"
        && definition.OracleText.Contains("unless its controller pays {X}", StringComparison.Ordinal)
        && definition.OracleText.Contains("lands with mana abilities they control", StringComparison.Ordinal);
}

/// <summary>The announced X of a cast, read from the cast's modes (Power Sink's unless-pay amount).</summary>
internal sealed record AnnouncedXValue : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        XCostActivation.TryRead(resolution.ChosenModes, out var x) ? x : 0;

    public string Describe() => "X";
}

/// <summary>"... that player taps all lands with mana abilities they control and empties their mana
/// pool." (Power Sink): runs as the counter's companion instruction while the countered entry is
/// still the resolution's stack target, so its controller is read from that entry.</summary>
internal sealed class TapLandsAndEmptyPoolEffect : EffectComponent
{
    public override string Id => "tap-lands-empty-pool";
    public override string Describe() => "that player taps all lands with mana abilities they control and empties their mana pool";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(0) is not { } entry) return;
        var player = entry.Controller;
        foreach (var land in context.State.Battlefields
                     .Where(card => card.Controller == player && !card.IsTapped
                         && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land)
                         && HasManaAbility(context.State.Cards.GetDefinition(card.Id))).ToArray())
            context.Runtime.Tap(land.Id);
        MagicMana.EmptyAllPools(context.State, player, context.Runtime);
        context.Log($"{player} taps all lands with mana abilities they control and empties their mana pool.");
    }

    private static bool HasManaAbility(CardDefinition definition) =>
        definition.Types.Any(type => type is "Plains" or "Island" or "Swamp" or "Mountain" or "Forest")
        || definition.OracleText.Contains(": Add ", StringComparison.Ordinal);
}
