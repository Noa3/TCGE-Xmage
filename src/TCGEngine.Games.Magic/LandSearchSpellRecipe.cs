// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole fixed land-search sorceries using the existing private search continuation.</summary>
internal static class LandSearchSpellRecipe
{
    internal static bool Knows(string name) => name is "Rampant Growth" or "Farseek" or "Nature's Lore" or "Three Visits"
        or "Lay of the Land" or "Sylvan Scrying" or "Open the Gates"
        or "Explosive Vegetation" or "Skyshroud Claim" or "Ranger's Path" or "Circuitous Route" or "Cultivate" or "Kodama's Reach"
        or ReshapeTheEarth;
    private const string ReshapeTheEarth = "Reshape the Earth";
    private static bool SplitToHand(string name) => name is "Cultivate" or "Kodama's Reach";
    private static int MaximumCards(string name) => name == ReshapeTheEarth ? 10
        : SplitToHand(name) || name is "Explosive Vegetation" or "Skyshroud Claim" or "Ranger's Path" or "Circuitous Route" ? 2 : 1;
    internal static int GenericCost(string name) => name == ReshapeTheEarth ? 6
        : SplitToHand(name) ? 2 : MaximumCards(name) == 2 ? 3 : name is "Lay of the Land" or "Open the Gates" ? 0 : 1;
    private static readonly MagicColors[] SingleGreen = [MagicColors.Green];
    private static readonly MagicColors[] TripleGreen = [MagicColors.Green, MagicColors.Green, MagicColors.Green];
    internal static IReadOnlyList<MagicColors> Colors(string name) => name == ReshapeTheEarth ? TripleGreen : SingleGreen;
    private static string PrintedCost(string name) => GenericCost(name) switch { 0 => "{G}", 2 => "{2}{G}", 3 => "{3}{G}", 6 => "{6}{G}{G}{G}", _ => "{1}{G}" };
    private static string[] Types(string name) => name == "Kodama's Reach" ? [MagicCardTypes.Sorcery, "Arcane"] : [MagicCardTypes.Sorcery];
    private static bool ToBattlefield(string name) => MaximumCards(name) > 1 || name is "Rampant Growth" or "Farseek" or "Nature's Lore" or "Three Visits";
    private static string Subject(string name) => name switch
    {
        "Rampant Growth" => "basic land",
        "Farseek" => "Plains, Island, Swamp, or Mountain",
        "Lay of the Land" => "basic land",
        "Sylvan Scrying" or ReshapeTheEarth => "land",
        "Open the Gates" => "basic land or Gate",
        "Explosive Vegetation" => "basic land",
        "Circuitous Route" => "basic land or Gate",
        "Cultivate" or "Kodama's Reach" => "basic land",
        _ => "Forest",
    };
    private static bool Tapped(string name) => SplitToHand(name) || name is "Rampant Growth" or "Farseek" or "Explosive Vegetation" or "Ranger's Path" or "Circuitous Route" or ReshapeTheEarth;
    private static bool MatchesText(string name, string text) => name switch
    {
        "Rampant Growth" => text is
            "Search your library for a basic land card and put that card onto the battlefield tapped. Then shuffle your library."
            or "Search your library for a basic land card, put that card onto the battlefield tapped, then shuffle.",
        "Farseek" => text is
            "Search your library for a Plains, Island, Swamp or Mountain card and put it onto the battlefield tapped. Then shuffle your library."
            or "Search your library for a Plains, Island, Swamp, or Mountain card and put it onto the battlefield tapped. Then shuffle your library."
            or "Search your library for a Plains, Island, Swamp, or Mountain card, put it onto the battlefield tapped, then shuffle.",
        "Nature's Lore" => text is
            "Search your library for a Forest card and put that card onto the battlefield. Then shuffle your library."
            or "Search your library for a Forest card, put that card onto the battlefield, then shuffle.",
        "Three Visits" => text is
            "Search your library for a Forest card and put that card onto the battlefield. Then shuffle your library."
            or "Search your library for a Forest card, put it onto the battlefield, then shuffle."
            or "Search your library for a Forest card, put that card onto the battlefield, then shuffle.",
        "Lay of the Land" => text is
            "Search your library for a basic land card, reveal it, put it into your hand, then shuffle."
            or "Search your library for a basic land card, reveal it, put it into your hand, then shuffle your library."
            or "Search your library for a basic land card, reveal that card, and put it into your hand. Then shuffle your library.",
        "Sylvan Scrying" => text is
            "Search your library for a land card, reveal it, put it into your hand, then shuffle."
            or "Search your library for a land card, reveal it, and put it into your hand. Then shuffle your library.",
        "Open the Gates" => text is
            "Search your library for a basic land card or Gate card, reveal it, put it into your hand, then shuffle."
            or "Search your library for a basic land card or a Gate card, reveal it, put it into your hand, then shuffle your library.",
        "Explosive Vegetation" => text is
            "Search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle."
            or "Search your library for up to two basic land cards, put them onto the battlefield tapped, then shuffle your library."
            or "Search your library for up to two basic land cards and put them onto the battlefield tapped. Then shuffle your library."
            // Preserve this exact native historical wording; do not rewrite arbitrary imported text.
            or "Search your library for up to two basic lands and put them onto the battlefield tapped. Then shuffle your library.",
        "Skyshroud Claim" => text is
            "Search your library for up to two Forest cards, put them onto the battlefield, then shuffle."
            or "Search your library for up to two Forest cards and put them onto the battlefield. Then shuffle your library.",
        "Ranger's Path" => text is
            "Search your library for up to two Forest cards, put them onto the battlefield tapped, then shuffle."
            or "Search your library for up to two Forest cards and put them onto the battlefield tapped. Then shuffle your library.",
        "Circuitous Route" => text is
            "Search your library for up to two basic land cards and/or Gate cards, put them onto the battlefield tapped, then shuffle."
            or "Search your library for up to two basic land cards and/or Gate cards, put them onto the battlefield tapped, then shuffle your library."
            or "Search your library for up to two basic land cards and/or Gate cards and put them onto the battlefield tapped, then shuffle your library.",
        "Cultivate" or "Kodama's Reach" => text is
            "Search your library for up to two basic land cards, reveal those cards, put one onto the battlefield tapped and the other into your hand, then shuffle."
            or "Search your library for up to two basic land cards, reveal those cards, and put one onto the battlefield tapped and the other into your hand. Then shuffle your library.",
        ReshapeTheEarth => text is "Search your library for up to ten land cards, put them onto the battlefield tapped, then shuffle."
            or "Search your library for up to ten land cards, put them onto the battlefield tapped, then shuffle your library.",
        _ => false,
    };
    private static bool Matches(CardDefinition definition) => Knows(definition.Name)
        && definition.PrintedManaCost == PrintedCost(definition.Name) && definition.Types.SequenceEqual(Types(definition.Name))
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText);
    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Knows(card.Name) && card.ManaCost == PrintedCost(card.Name)
            && card.Types.SequenceEqual(Types(card.Name))
            && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            && MatchesText(card.Name, card.OracleText);
        // The complete spell is registered by the spell reader, not also as a permanent activation.
        return new OracleInterpreter.Result(Array.Empty<ICardAbility>(),
            accepted ? Array.Empty<string>() : new[] { card.OracleText }, Array.Empty<string>());
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(price ?? new MagicMana.ManaCost(GenericCost(definition.Name), Colors(definition.Name).ToArray()))], Array.Empty<ITargetSpec>(),
            [new EntryLibrarySearchEffect(Subject(definition.Name), optionalSearch: false, toBattlefield: ToBattlefield(definition.Name),
                tapOnArrival: Tapped(definition.Name), forSpell: true, maximumCards: MaximumCards(definition.Name), splitToHand: SplitToHand(definition.Name))], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Matches(definition)
        && ability is ActivatedAbility spell && spell.Id == definition.Id + ":spell" && spell.Text == definition.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == GenericCost(definition.Name)
        && mana.Cost.Colors.SequenceEqual(Colors(definition.Name))
        && spell.Effects is [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: false,
            ToBattlefield: var battlefield, TapOnArrival: var tapped, ForSpell: true, ForActivation: false, MaximumCards: var maximum, SplitToHand: var split, RevealSelected: true, ToLibraryTop: false, ExileTargetController: false }]
        && subject == Subject(definition.Name) && battlefield == ToBattlefield(definition.Name) && tapped == Tapped(definition.Name)
        && maximum == MaximumCards(definition.Name) && split == SplitToHand(definition.Name);
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptLandSearchSpell(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && LandSearchSpellRecipe.Supports(definition, spell)
        && PriceMatches(pool, definition, spell, LandSearchSpellRecipe.GenericCost(definition.Name), LandSearchSpellRecipe.Colors(definition.Name));
}
