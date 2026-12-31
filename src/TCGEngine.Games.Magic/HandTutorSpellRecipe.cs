// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete fixed hand-tutor spells, including unqualified non-revealing searches.</summary>
internal static class HandTutorSpellRecipe
{
    internal static bool Knows(string name) => name is "Demonic Tutor" or "Diabolic Tutor" or "Fabricate" or "Idyllic Tutor" or "Eladamri's Call";
    private static string PrintedCost(string name) => name switch
    {
        "Demonic Tutor" => "{1}{B}", "Diabolic Tutor" => "{2}{B}{B}", "Fabricate" => "{2}{U}",
        "Idyllic Tutor" => "{2}{W}", "Eladamri's Call" => "{G}{W}",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
    private static string TypeOf(string name) => name == "Eladamri's Call" ? MagicCardTypes.Instant : MagicCardTypes.Sorcery;
    private static string Subject(string name) => name switch
    {
        "Demonic Tutor" or "Diabolic Tutor" => "card", "Fabricate" => "artifact", "Idyllic Tutor" => "enchantment",
        "Eladamri's Call" => "creature", _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
    private static bool Reveals(string name) => name is not ("Demonic Tutor" or "Diabolic Tutor");
    private static bool MatchesText(string name, string text) => name switch
    {
        "Demonic Tutor" or "Diabolic Tutor" => text is
            "Search your library for a card and put that card into your hand. Then shuffle your library."
            or "Search your library for a card, put that card into your hand, then shuffle.",
        "Fabricate" => text is
            "Search your library for an artifact card, reveal it, and put it into your hand. Then shuffle your library."
            or "Search your library for an artifact card, reveal it, put it into your hand, then shuffle.",
        "Idyllic Tutor" => text is
            "Search your library for an enchantment card, reveal it, and put it into your hand. Then shuffle your library."
            or "Search your library for an enchantment card, reveal it, put it into your hand, then shuffle.",
        "Eladamri's Call" => text is
            "Search your library for a creature card, reveal that card, and put it into your hand. Then shuffle your library."
            or "Search your library for a creature card, reveal that card, put it into your hand, then shuffle your library."
            or "Search your library for a creature card, reveal that card, put it into your hand, then shuffle.",
        _ => false,
    };
    private static bool Matches(CardDefinition definition) => Knows(definition.Name)
        && definition.PrintedManaCost == PrintedCost(definition.Name) && definition.Types.SequenceEqual(new[] { TypeOf(definition.Name) })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText);
    internal static MagicMana.ManaCost PriceOf(string name) => name switch
    {
        "Demonic Tutor" => new(1, [MagicColors.Black]), "Diabolic Tutor" => new(2, [MagicColors.Black, MagicColors.Black]),
        "Fabricate" => new(2, [MagicColors.Blue]), "Idyllic Tutor" => new(2, [MagicColors.White]),
        "Eladamri's Call" => new(0, [MagicColors.Green, MagicColors.White]),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Knows(card.Name) && card.ManaCost == PrintedCost(card.Name)
            && card.Types.SequenceEqual(new[] { TypeOf(card.Name) }) && string.IsNullOrEmpty(card.Power)
            && string.IsNullOrEmpty(card.Toughness) && MatchesText(card.Name, card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? PriceOf(definition.Name))], [],
            [new EntryLibrarySearchEffect(Subject(definition.Name), optionalSearch: false, forSpell: true,
                revealSelected: Reveals(definition.Name))], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Matches(definition)
        && ability is ActivatedAbility spell && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == PriceOf(definition.Name).Value
        && mana.Cost.Colors.SequenceEqual(PriceOf(definition.Name).Colors)
        && spell.Effects is [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: false,
            ToBattlefield: false, TapOnArrival: false, ForSpell: true, ForActivation: false, MaximumCards: 1,
            SplitToHand: false, RevealSelected: var reveals, ToLibraryTop: false, ExileTargetController: false }]
        && subject == Subject(definition.Name) && reveals == Reveals(definition.Name);
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptHandTutorSpell(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && HandTutorSpellRecipe.Supports(definition, spell)
        && PriceMatches(pool, definition, spell, HandTutorSpellRecipe.PriceOf(definition.Name).Value, HandTutorSpellRecipe.PriceOf(definition.Name).Colors);
}
