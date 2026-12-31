// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Entomb's unrestricted search moves the chosen card to the graveyard before shuffling.</summary>
internal static class EntombRecipe
{
    private const string Name = "Entomb";
    private const string OldText = "Search your library for a card and put that card into your graveyard. Then shuffle your library.";
    private const string CurrentText = "Search your library for a card, put that card into your graveyard, then shuffle.";
    internal static IReadOnlyList<MagicColors> Colors { get; } = Array.AsReadOnly(new[] { MagicColors.Black });

    internal static bool Knows(string name) => name == Name;

    private static bool MatchesPrinting(string id, string? set, string? number, string text) => (id, set, number) switch
    {
        ("entomb|judge-promo", "Judge Promo", "56") or
        ("entomb|odyssey", "Odyssey", "132") or
        ("entomb|premium-deck-series-graveborn", "Premium Deck Series: Graveborn", "14") or
        ("entomb|eternal-masters", "Eternal Masters", "87") or
        ("entomb|masterpiece-series-amonkhet", "Masterpiece Series Amonkhet", "23") => text == OldText,
        ("entomb|avatar-the-last-airbender-eternal", "Avatar: The Last Airbender Eternal", "310") => text == CurrentText,
        _ => false,
    };

    private static bool Matches(CardDefinition card) => Knows(card.Name) && card.PrintedManaCost == "{B}"
        && card.Types is [MagicCardTypes.Instant] && card.Keywords.Count == 0
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && MatchesPrinting(card.Id, card.SetCode, card.CollectorNumber, card.OracleText);

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Knows(card.Name) && card.ManaCost == "{B}" && card.Types is [MagicCardTypes.Instant]
            && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber, card.OracleText);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name,
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(0, Colors))], [], [new EntombSearchEffect()], card.OracleText)
        : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && ability is ActivatedAbility spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == 0 && mana.Cost.Colors.SequenceEqual(Colors)
        && spell.Effects is [EntombSearchEffect];
}

internal abstract class GraveyardLibrarySearchEffect(StackItemKind source)
    : EntryLibrarySearchEffect("card", optionalSearch: false, forSpell: source == StackItemKind.Spell,
        forActivation: source == StackItemKind.ActivatedAbility, revealSelected: false)
{
    public override string Id => base.Id + ":graveyard";
}

internal sealed class EntombSearchEffect() : GraveyardLibrarySearchEffect(StackItemKind.Spell);

internal static partial class ImportedTextCoverage
{
    private static bool AcceptEntomb(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility spell && EntombRecipe.Supports(card, spell)
        && PriceMatches(pool, card, spell, 0, EntombRecipe.Colors);
}
