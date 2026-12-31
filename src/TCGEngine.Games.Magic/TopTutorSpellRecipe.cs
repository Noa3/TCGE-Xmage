// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole qualified tutor spells that reveal, shuffle and then place the selected card on top.</summary>
internal static class TopTutorSpellRecipe
{
    internal static bool Knows(string name) => name is "Enlightened Tutor" or "Mystical Tutor" or "Worldly Tutor" or "Personal Tutor" or "Sylvan Tutor";
    private static string PrintedCost(string name) => name switch
    {
        "Enlightened Tutor" => "{W}", "Mystical Tutor" or "Personal Tutor" => "{U}",
        "Worldly Tutor" or "Sylvan Tutor" => "{G}", _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
    private static string TypeOf(string name) => name is "Personal Tutor" or "Sylvan Tutor" ? MagicCardTypes.Sorcery : MagicCardTypes.Instant;
    private static string Subject(string name) => name switch
    {
        "Enlightened Tutor" => "artifact or enchantment", "Mystical Tutor" => "instant or sorcery",
        "Personal Tutor" => "sorcery", "Worldly Tutor" or "Sylvan Tutor" => "creature",
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };
    private static bool MatchesText(string name, string text)
    {
        var subject = name switch
        {
            "Enlightened Tutor" => "an artifact or enchantment card", "Mystical Tutor" => "an instant or sorcery card",
            "Personal Tutor" => "a sorcery card", "Worldly Tutor" or "Sylvan Tutor" => "a creature card",
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
        return text == $"Search your library for {subject} and reveal that card. Shuffle your library, then put the card on top of it."
            || text == $"Search your library for {subject}, reveal it, then shuffle and put {(name == "Worldly Tutor" ? "the" : "that")} card on top.";
    }
    private static bool Matches(CardDefinition definition) => Knows(definition.Name)
        && definition.PrintedManaCost == PrintedCost(definition.Name) && definition.Types.SequenceEqual(new[] { TypeOf(definition.Name) })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText);
    internal static MagicMana.ManaCost PriceOf(string name) => new(0, [name switch
    {
        "Enlightened Tutor" => MagicColors.White, "Mystical Tutor" or "Personal Tutor" => MagicColors.Blue,
        "Worldly Tutor" or "Sylvan Tutor" => MagicColors.Green, _ => throw new ArgumentOutOfRangeException(nameof(name)),
    }]);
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
            [new EntryLibrarySearchEffect(Subject(definition.Name), optionalSearch: false, forSpell: true, toLibraryTop: true)], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Matches(definition)
        && ability is ActivatedAbility spell && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == 0 && mana.Cost.Colors.SequenceEqual(PriceOf(definition.Name).Colors)
        && spell.Effects is [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: false, ToBattlefield: false,
            TapOnArrival: false, ForSpell: true, ForActivation: false, MaximumCards: 1, SplitToHand: false, RevealSelected: true, ToLibraryTop: true, ExileTargetController: false }]
        && subject == Subject(definition.Name);
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptTopTutorSpell(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && TopTutorSpellRecipe.Supports(definition, spell)
        && PriceMatches(pool, definition, spell, 0, TopTutorSpellRecipe.PriceOf(definition.Name).Colors);
}
