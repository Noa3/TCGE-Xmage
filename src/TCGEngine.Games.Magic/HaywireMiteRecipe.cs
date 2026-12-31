// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The paid exile activation and the independent death trigger form one printed program.</summary>
internal static class HaywireMiteRecipe
{
    internal const string Name = "Haywire Mite";
    private const string Price = "{1}";
    private const string DeathSuffix = ":event0";
    private const string ExileSuffix = ":sacrifice_exile_noncreature";
    private const string NamedDeath = "When Haywire Mite dies, you gain 2 life.";
    private const string OracleDeath = "When this creature dies, you gain 2 life.";
    private const string ExileTail = ": Exile target noncreature artifact or noncreature enchantment.";
    private const string NamedExile = "{G}, Sacrifice Haywire Mite" + ExileTail;
    private const string OracleExile = "{G}, Sacrifice this creature" + ExileTail;
    private static readonly TargetSpec Target = new("target noncreature artifact or noncreature enchantment", (state, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
        && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
        && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)));

    private static bool MatchesPrinting(string id, string set, string number) =>
        id == XmageCard.Slug(Name) + "|" + XmageCard.Slug(set) && (set, number) is
            (("The Brothers' War", "199") or ("Bloomburrow Commander", "274")
            or ("Duskmourn: House of Horror Commander", "247") or ("Secrets of Strixhaven Commander", "349"));

    private static bool TryReadText(string text, out string death, out string exile)
    {
        death = string.Empty;
        exile = string.Empty;
        if (text.Split('$') is not [NamedDeath or OracleDeath, NamedExile or OracleExile] fields) return false;
        (death, exile) = (fields[0], fields[1]);
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Name == Name && card.Types is [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Insect"]
        && card.ManaCost == Price && card.Power == "1" && card.Toughness == "1" && card.Loyalty is null
        && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber) && TryReadText(card.OracleText, out var death, out var exile)
        ? new([
            new TriggeredAbility(card.Id + DeathSuffix, death[..death.IndexOf(',')], TriggerType.OnDestroyed,
                [], [], [new ChangeLifeEffect(2)], death, [new DiesAsItselfCondition()]),
            new ActivatedAbility(card.Id + ExileSuffix, "Exile target noncreature artifact or enchantment",
                [new MagicManaCost(new(0, [MagicColors.Green])), new SacrificeCost(1)], [Target], [new ExileEffect()], exile),
        ], [], [])
        : new([], [card.OracleText], []);

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) =>
        ability.Id == card.Id + ExileSuffix && TryReadText(card.OracleText, out _, out var exile) && ability.Text == exile
        && ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Green] } }, SacrificeCost { Count: 1 }],
            Targets: [var target], Effects: [ExileEffect],
        } && ReferenceEquals(target, Target);

    private static bool SupportsDeath(CardDefinition card, ICardAbility ability) =>
        ability.Id == card.Id + DeathSuffix && TryReadText(card.OracleText, out var death, out _) && ability.Text == death
        && ability is TriggeredAbility
        {
            Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions: [DiesAsItselfCondition], Effects: [ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }],
        };

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (card.Name != Name || card.Types is not [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Insect"]
            || card.PrintedManaCost != Price || card.ManaColors.Count != 0 || card.RulesText != card.OracleText
            || card.Stats is not { Power: 1, Toughness: 1, Extra.Count: 0 } || card.Keywords.Count != 0
            || card.SetCode is not { } set || card.CollectorNumber is not { } number || !MatchesPrinting(card.Id, set, number)
            || pool.GetManaCost(card) is not { Value: 1, Colors.Count: 0 } || !ExactCastCost(card.Costs) || !ExactCastCost(pool.CostsEntryOf(card.Id))
            || MagicCardPool.StaticEffectsOf(card).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null) return false;

        var abilities = pool.GetAbilities(card);
        return abilities.Count == 2 && abilities.Any(ability => SupportsDeath(card, ability))
            && abilities.Any(ability => SupportsActivation(card, ability));
    }

    private static bool ExactCastCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }];
}
