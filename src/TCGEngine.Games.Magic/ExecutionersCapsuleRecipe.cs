// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Executioner's Capsule pays mana, taps, then sacrifices itself for ordinary destruction.</summary>
internal static class ExecutionersCapsuleRecipe
{
    internal const string Name = "Executioner's Capsule";
    private const string Suffix = ":sacrifice_destroy_nonblack";
    private const string Price = "{B}";
    private const string Tail = ": Destroy target nonblack creature.";
    private const string PrintedText = "{1}{B}, {T}, Sacrifice Executioner's Capsule" + Tail;
    private const string LegacyText = "{1}{B}, {tap}, Sacrifice Executioner's Capsule" + Tail;
    private const string CurrentText = "{1}{B}, {T}, Sacrifice this artifact" + Tail;

    private static bool MatchesPrinting(string id, string set, string number) => (set, number) is
        (("Modern Masters", "83") or ("Shards of Alara", "75") or ("Commander 2016", "109")
            or ("Double Masters", "92") or ("The Brothers' War Commander", "104"))
        && id == XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);

    private static bool HasPrintedProgram(XmageCard card) => card.Name == Name && card.Types is [MagicCardTypes.Artifact]
        && card.ManaCost == Price && card.OracleText is PrintedText or LegacyText or CurrentText
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Destroy target nonblack creature",
            [new MagicManaCost(new(1, [MagicColors.Black])), new TapCost(), new SacrificeCost(1)],
            [SealOfDoomRecipe.NonblackCreatureTarget], [new DestroyEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsActivation(ICardAbility ability) => ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Text: PrintedText or LegacyText or CurrentText,
            Costs: [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Black] } }, TapCost, SacrificeCost { Count: 1 }],
            Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
        } && ReferenceEquals(target, SealOfDoomRecipe.NonblackCreatureTarget);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == Price
        && card.OracleText is PrintedText or LegacyText or CurrentText && card.RulesText == card.OracleText
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.SetCode is { } set && card.CollectorNumber is { } number && MatchesPrinting(card.Id, set, number)
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Black] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Black] } }];
}
