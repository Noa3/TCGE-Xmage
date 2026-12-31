// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures with power greater than the number of cards in your hand can't attack."
/// (Ensnaring Bridge): a standing attack prohibition read live from face-up Bridge
/// definitions on the battlefield (the Gloom tax pattern) and consulted by
/// MagicRules.ValidateAttack, where the attacker's current power is compared against its
/// controller's hand size. The cast entry does nothing on resolution, like WinterOrbStatics.
/// </summary>
internal static class EnsnaringBridgeStatics
{
    internal const string Line = "Creatures with power greater than the number of cards in your hand can't attack.";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && IsLine(fields[0])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 }
        && pool.GetAbilities(definition).Count == 0;

    /// <summary>Whether a face-up Ensnaring Bridge with a controller still in the game is out.</summary>
    internal static bool Active(MatchState state) => state.Battlefields.Any(source =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && IsSource(state.Cards.GetDefinition(source.Id)));
}
