// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete exile-then-optional-basic-land program, with captured target control.</summary>
internal static class PathToExileRecipe
{
    internal static bool Knows(string name) => name == "Path to Exile";
    private const string ShortText = "Exile target creature. Its controller may search their library for a basic land card, put that card onto the battlefield tapped, then shuffle.";
    internal const string LongText = "Exile target creature. Its controller may search their library for a basic land card, put that card onto the battlefield tapped, then shuffle their library.";
    private static bool MatchesText(string text) => text is ShortText or LongText;
    private static bool Matches(CardDefinition definition) => Knows(definition.Name)
        && definition.PrintedManaCost == "{W}" && definition.Types.SequenceEqual(new[] { MagicCardTypes.Instant })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.OracleText);
    internal static OracleInterpreter.Result ReadOracle(XmageCard card, string text) => new([], Knows(card.Name)
        && card.ManaCost == "{W}" && card.Types.SequenceEqual(new[] { MagicCardTypes.Instant })
        && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness) && MatchesText(text)
            ? [] : [card.OracleText], []);
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? new MagicMana.ManaCost(0, [MagicColors.White]))],
            [new TargetSpec("target creature", (state, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))],
            [new EntryLibrarySearchEffect("basic land", toBattlefield: true, tapOnArrival: true, forSpell: true,
                revealSelected: false, exileTargetController: true)], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Matches(definition)
        && ability is ActivatedAbility spell && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets is [TargetSpec { Count: 1 } target]
        && target.Describe() == "target creature" && spell.Costs is [MagicManaCost mana]
        && mana.Cost.Value == 0 && mana.Cost.Colors.SequenceEqual(new[] { MagicColors.White })
        && spell.Effects is [EntryLibrarySearchEffect { Subject: "basic land", OptionalSearch: true, ToBattlefield: true,
            TapOnArrival: true, ForSpell: true, ForActivation: false, MaximumCards: 1, SplitToHand: false,
            RevealSelected: false, ToLibraryTop: false, ExileTargetController: true }];
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptPathToExile(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && PathToExileRecipe.Supports(definition, spell)
        && PriceMatches(pool, definition, spell, 0, [MagicColors.White]);
}
