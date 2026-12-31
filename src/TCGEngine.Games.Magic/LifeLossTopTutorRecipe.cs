// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Unrestricted, private top-of-library tutors with a fixed life-loss instruction.</summary>
internal static class LifeLossTopTutorRecipe
{
    private const string LongText = "Search your library for a card, then shuffle your library and put that card on top of it. You lose 2 life.";
    private const string ShortText = "Search your library for a card, then shuffle and put that card on top. You lose 2 life.";
    private static readonly IReadOnlyList<MagicColors> Black = Array.AsReadOnly(new[] { MagicColors.Black });

    internal static bool Knows(string name) => name is "Vampiric Tutor" or "Imperial Seal" or "Cruel Tutor";
    private static string TypeOf(string name) => name == "Vampiric Tutor" ? MagicCardTypes.Instant : MagicCardTypes.Sorcery;
    internal static int GenericOf(string name) => name == "Cruel Tutor" ? 2 : 0;
    private static string PrintedCost(string name) => GenericOf(name) == 2 ? "{2}{B}" : "{B}";
    private static MagicMana.ManaCost PriceOf(string name) => new(GenericOf(name), Black);

    private static bool MatchesPrinting(string name, string id, string? edition, string? number, string text) => (name, id, edition, number) switch
    {
        ("Vampiric Tutor", "vampiric-tutor|visions", "Visions", "72") or
        ("Cruel Tutor", "cruel-tutor|avatar-the-last-airbender-eternal", "Avatar: The Last Airbender Eternal", "24") => text == ShortText,
        ("Vampiric Tutor", "vampiric-tutor|classic-sixth-edition", "Classic Sixth Edition", "161") or
        ("Vampiric Tutor", "vampiric-tutor|judge-promo", "Judge Promo", "6") or
        ("Vampiric Tutor", "vampiric-tutor|vintage-masters", "Vintage Masters", "145") or
        ("Vampiric Tutor", "vampiric-tutor|eternal-masters", "Eternal Masters", "112") or
        ("Vampiric Tutor", "vampiric-tutor|commander-legends", "Commander Legends", "156") or
        ("Vampiric Tutor", "vampiric-tutor|commander-legends#1", "Commander Legends", "656") or
        ("Imperial Seal", "imperial-seal|judge-promo", "Judge Promo", "109") or
        ("Imperial Seal", "imperial-seal|masters-edition-ii", "Masters Edition II", "96") or
        ("Imperial Seal", "imperial-seal|portal-three-kingdoms", "Portal Three Kingdoms", "78") or
        ("Cruel Tutor", "cruel-tutor|portal", "Portal", "9") => text == LongText,
        _ => false,
    };

    private static bool Matches(CardDefinition card) => Knows(card.Name) && card.PrintedManaCost == PrintedCost(card.Name)
        && card.Types is [var type] && type == TypeOf(card.Name) && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.OracleText);

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Knows(card.Name) && card.ManaCost == PrintedCost(card.Name)
            && card.Types is [var type] && type == TypeOf(card.Name) && string.IsNullOrEmpty(card.Power)
            && string.IsNullOrEmpty(card.Toughness) && card.Loyalty is null
            && MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber, card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(cost ?? PriceOf(card.Name))],
            [], [new LifeLossTopTutorSearchEffect()], card.OracleText) : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && ability is ActivatedAbility spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == GenericOf(card.Name) && mana.Cost.Colors.SequenceEqual(Black)
        && spell.Effects is [LifeLossTopTutorSearchEffect];
}

internal sealed class LifeLossTopTutorSearchEffect() : EntryLibrarySearchEffect("card", optionalSearch: false,
    forSpell: true, revealSelected: false, toLibraryTop: true)
{
    internal const int LifeLoss = 2;
    internal override int? AtomicLibraryPlacementIndex => 0;
    public override string Id => base.Id + ":lose-2-life";
    public override string Describe() => "search your library for a card, then shuffle and put that card on top; lose 2 life";
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptLifeLossTopTutor(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility spell && LifeLossTopTutorRecipe.Supports(card, spell)
        && PriceMatches(pool, card, spell, LifeLossTopTutorRecipe.GenericOf(card.Name), [MagicColors.Black]);
}
