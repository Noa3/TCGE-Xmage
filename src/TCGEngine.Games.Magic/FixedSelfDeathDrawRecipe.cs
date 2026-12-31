// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Fixed self-death draws collected on the actual battlefield-to-graveyard move.</summary>
internal static class FixedSelfDeathDrawRecipe
{
    private const string CrabPrinting = "purple-crystal-crab|global-series-jiang-yanggu-mu-yanling";
    private const string Edition = "Global Series Jiang Yanggu & Mu Yanling";
    private const string CrabText = "When Purple-Crystal Crab dies, draw a card.";
    private const string TriggerSuffix = ":trigger0";

    internal static string? CorrectText(XmageCard card) => card is
    {
        Id: CrabPrinting, Name: "Purple-Crystal Crab", SetName: Edition, CollectorNumber: "3", Rarity: "C",
        ManaCost: "{1}{U}", Types: [MagicCardTypes.Creature, "Crab"], Power: "1", Toughness: "1",
        OracleText: "When Purple-Crystal Crab dies, draw card.", Variant: "", Loyalty: null,
    } ? CrabText : null;

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: CrabPrinting + TriggerSuffix, Text: CrabText, Trigger: TriggerType.OnDestroyed,
        NeedsOnBattlefield: true, Step: "", Conditions: [DiesAsItselfCondition],
        Costs.Count: 0, Targets.Count: 0, Effects: [DrawCardsEffect { Count: 1, Who: null }],
    } ? CrabPrinting : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => card is
    {
        Id: CrabPrinting, Name: "Purple-Crystal Crab", SetCode: Edition, CollectorNumber: "3", Rarity: "C",
        PrintedManaCost: "{1}{U}", Types: [MagicCardTypes.Creature, "Crab"], Stats: { Power: 1, Toughness: 1 },
        OracleText: CrabText, RulesText: CrabText,
    } && Source(ability) == card.Id;
}
