// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Assassin taps and pays one controlled creature before ordinary destruction resolves.</summary>
internal static class StrongholdAssassinRecipe
{
    internal const string Name = "Stronghold Assassin";
    private const string Suffix = ":sacrifice_destroy_nonblack";
    private const string Price = "{1}{B}{B}";
    private const string Subtypes = "Phyrexian Zombie Assassin";
    private const string Tail = ", Sacrifice a creature: Destroy target nonblack creature.";
    private const string CurrentText = "{T}" + Tail;
    private const string LegacyText = "{tap}" + Tail;
    private const string RemasteredText = "<T>" + Tail;

    private static bool MatchesPrinting(string id, string set, string number, string? rarity, string text) =>
        id == XmageCard.Slug(Name) + "|" + XmageCard.Slug(set) && ((set, number) switch
        {
            ("Commander 2013", "93") or ("Seventh Edition", "166") => text is CurrentText or LegacyText,
            ("Stronghold", "21") => rarity == "R" && text == LegacyText,
            ("Tempest Remastered", "120") => text is CurrentText or RemasteredText,
            _ => false,
        });

    internal static bool HasPrintedProgram(XmageCard card) => card.Name == Name
        && card.Types is [MagicCardTypes.Creature, "Zombie Assassin" or Subtypes] && card.ManaCost == Price
        && card.Power == "2" && card.Toughness == "1" && card.Loyalty is null
        && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.OracleText);

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        HasPrintedProgram(card) ? [MagicCardTypes.Creature, Subtypes] : types;

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Destroy target nonblack creature",
            [new TapCost(), new SacrificeCreatureActivationCost()],
            [SealOfDoomRecipe.NonblackCreatureTarget], [new DestroyEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsActivation(ICardAbility ability) => ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && ability is ActivatedAbility
        {
            Text: CurrentText or LegacyText or RemasteredText, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [TapCost, SacrificeCreatureActivationCost { AnotherCreature: false }],
            Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
        } && ReferenceEquals(target, SealOfDoomRecipe.NonblackCreatureTarget);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Creature, Subtypes] && card.PrintedManaCost == Price
        && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 2, Toughness: 1, Extra.Count: 0 }
        && card.SetCode is { } set && card.CollectorNumber is { } number && MatchesPrinting(card.Id, set, number, card.Rarity, card.OracleText)
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        pool.GetManaCost(card) is { Value: 1, Colors: [MagicColors.Black, MagicColors.Black] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Black, MagicColors.Black] } }];
}
