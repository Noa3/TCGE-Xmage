// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ManipulateFateRecipe
{
    private const string Name = "Manipulate Fate";
    internal const string Printing = "manipulate-fate|invasion";
    private const string Cost = "{1}{U}";
    private const string LegacyText = "Search your library for three cards, exile them, then shuffle your library.$Draw a card.";
    private const string OracleText = "Search your library for three cards, exile them, then shuffle.$Draw a card.";
    private static readonly IReadOnlyList<MagicColors> Colors = Array.AsReadOnly(new[] { MagicColors.Blue });

    internal static bool Knows(string name) => name == Name;
    private static bool Matches(string name, string id, string? set, string? collector, string? cost,
        string text, IReadOnlyList<string> types) => (name, id, set, collector, cost) == (Name, Printing, "Invasion", "60", Cost)
        && (text is LegacyText or OracleText) && types is [MagicCardTypes.Sorcery];

    private static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText, card.Types)
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText, card.Types)
            && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness) && card.Loyalty is null;
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Name, [new MagicManaCost(cost ?? new MagicMana.ManaCost(1, Colors))],
            [], [new ManipulateFateSearchEffect(), new DrawCardsEffect(1)], card.OracleText) : null;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility spell
        && spell.Id == Printing + ":spell" && (spell.Text is LegacyText or OracleText)
        && !spell.IsManaAbility && spell.Activation.Count == 0 && spell.Targets.Count == 0
        && spell.Costs is [MagicManaCost mana] && mana.Cost.Value == 1 && mana.Cost.Colors.SequenceEqual(Colors)
        && spell.Effects is [ManipulateFateSearchEffect, DrawCardsEffect { Count: 1, Who: null }];

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card) && IsProgram(ability) && ability.Text == card.OracleText;
}

internal sealed class ManipulateFateSearchEffect : ThreeCardLibraryExileEffect
{
    public override string Id => base.Id + ":exile-three";
    public override string Describe() => "exile three cards from your library, then shuffle";
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptManipulateFate(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility spell && ManipulateFateRecipe.Supports(card, spell)
        && PriceMatches(pool, card, spell, 1, [MagicColors.Blue]);
}
