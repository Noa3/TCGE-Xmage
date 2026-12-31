// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Your opponents play with their hands revealed." (Telepathy): while a face-up Telepathy is
/// on the battlefield, its controller sees opponents' hands - consulted by
/// MagicRules.CanSeeCard for hand zones. Read live from battlefield definitions (the Gloom
/// pattern); the cast entry registers like WinterOrbStatics' (an ability-less enchantment).
/// </summary>
internal static class TelepathyStatics
{
    internal const string Line = "Your opponents play with their hands revealed.";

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
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    /// <summary>Whether this viewer currently sees opponents' hands (a face-up Telepathy they control).</summary>
    internal static bool ViewerSeesHands(MatchState state, PlayerId viewer) =>
        state.Battlefields.Any(source => source.Controller == viewer
            && MagicRules.HasPrintedAbilities(source)
            && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
            && IsSource(state.Cards.GetDefinition(source.Id)));
}
