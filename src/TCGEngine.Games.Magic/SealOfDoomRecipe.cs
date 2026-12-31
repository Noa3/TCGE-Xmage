// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Seal of Doom pays with its source; the independent ability destroys its chosen target.</summary>
internal static class SealOfDoomRecipe
{
    internal const string Name = "Seal of Doom";
    private const string Suffix = ":sacrifice_destroy_nonblack";
    private const string Price = "{2}{B}";
    private const string Tail = ": Destroy target nonblack creature. It can't be regenerated.";
    private const string NamedText = "Sacrifice Seal of Doom" + Tail;
    private const string CurrentText = "Sacrifice this enchantment" + Tail;
    internal static readonly TargetSpec NonblackCreatureTarget = new("target nonblack creature", (state, id) =>
        state.Cards.TryGet(id)?.Zone.Kind == ZoneKind.Battlefield
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && !MagicRules.HasCurrentColor(state, id, "black"));

    private static bool MatchesPrinting(string id, string set, string number) => (set, number) is
        (("Dissension", "53") or ("Nemesis", "70") or ("Commander 2015", "135") or ("Modern Masters 2017", "83"))
        && id == XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);

    internal static bool HasPrintedProgram(XmageCard card) => card.Name == Name && card.Types is [MagicCardTypes.Enchantment]
        && card.ManaCost == Price && card.OracleText is NamedText or CurrentText
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Destroy target nonblack creature",
            [new SacrificeCost(1)], [NonblackCreatureTarget], [new DestroyEffect(noRegeneration: true)], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsActivation(ICardAbility ability) => ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Text: NamedText or CurrentText, Costs: [SacrificeCost { Count: 1 }], Targets: [var target],
            Effects: [DestroyEffect { NoRegeneration: true }],
        } && ReferenceEquals(target, NonblackCreatureTarget);

    internal static bool SupportsSelected(CardDefinition card, ICardAbility ability) => card.Name == Name
        && card.Types is [MagicCardTypes.Enchantment] && card.PrintedManaCost == Price
        && card.OracleText is NamedText or CurrentText && card.RulesText == card.OracleText
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.SetCode is { } set && card.CollectorNumber is { } number && MatchesPrinting(card.Id, set, number)
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText && IsActivation(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.Black] }
        && ExactCastCost(card.Costs) && ExactCastCost(pool.CostsEntryOf(card.Id))
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility activation] && SupportsSelected(card, activation);

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Black] } }];
}
