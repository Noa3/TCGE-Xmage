// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activated abilities of artifacts can't be activated." (Null Rod, Stony Silence, Collector
/// Ouphe): while such a source is on the battlefield, no activated ability of an artifact
/// permanent - mana abilities included - may be activated (CR 602.5a; MagicRules.
/// GetCurrentActivatedAbilities yields none for artifact sources).
/// </summary>
internal static class ArtifactActivationBan
{
    internal const string Line = "Activated abilities of artifacts can't be activated.";

    internal static bool IsLine(string line) => line.Trim() == Line;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && fields[0].Trim() == Line
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;

    private static bool SourceActive(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && IsSource(state.Cards.GetDefinition(source.Id));

    /// <summary>Whether an active ban source is on the battlefield.</summary>
    internal static bool Forbids(MatchState state) => state.Battlefields.Any(source => SourceActive(state, source));
}
