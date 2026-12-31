// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class VariableEntryCreatureFollowups
{
    internal const string Goldvein = "Goldvein Hydra";
    internal const string Marketback = "Marketback Walker";
    internal const string Pterafractyl = "Pterafractyl";
    internal const string MarketbackDeath = "When this creature dies, draw a card for each +1/+1 counter on it.";
    internal const string PterafractylEntry = "When this creature enters, you gain 2 life.";
    private const string GoldveinSuffix = ":death-power-treasure";
    private const string PterafractylSuffix = ":entry-two-life";

    internal static string GoldveinDeath(bool modern) => (modern ? "When this creature dies" : "When Goldvein Hydra dies")
        + ", create a number of tapped Treasure tokens equal to its power.";

    internal static TriggeredAbility ReadGoldvein(XmageCard card, bool modern) => new(card.Id + GoldveinSuffix,
        "Create tapped Treasures equal to this creature's last power", TriggerType.OnDestroyed, [], [],
        [new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, new LastKnownBattlefieldPower(), tapped: true)],
        GoldveinDeath(modern), [new DiesAsItselfCondition()]);

    internal static string? GoldveinSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Targets.Count: 0, Costs.Count: 0,
        Conditions: [DiesAsItselfCondition],
        Effects: [CreateTokenEffect { Amount: LastKnownBattlefieldPower, Tapped: true, CounterType: null, CounterAmount: null } tokens],
    } trigger && tokens.TokenDefinitionId == TreasureSpellRecipe.Treasure.DefinitionId
        && trigger.Id.EndsWith(GoldveinSuffix, StringComparison.Ordinal) ? trigger.Id[..^GoldveinSuffix.Length] : null;

    internal static bool SupportsGoldvein(CardDefinition card, TriggeredAbility trigger) => card.Name == Goldvein
        && GoldveinSource(trigger) == card.Id && VariableEntryCreatureRecipe.Matches(card)
        && trigger.Text == card.OracleText.Split('$')[2];

    internal static TriggeredAbility ReadPterafractyl(XmageCard card) => new(card.Id + PterafractylSuffix,
        "Gain 2 life", TriggerType.OnEnterBattlefield, [], [], [new ChangeLifeEffect(2)], PterafractylEntry);

    internal static string? PterafractylSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Targets.Count: 0, Costs.Count: 0,
        Conditions.Count: 0, Text: PterafractylEntry,
        Effects: [ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }],
    } trigger && trigger.Id.EndsWith(PterafractylSuffix, StringComparison.Ordinal) ? trigger.Id[..^PterafractylSuffix.Length] : null;

    internal static bool SupportsPterafractyl(CardDefinition card, TriggeredAbility trigger) => card.Name == Pterafractyl
        && PterafractylSource(trigger) == card.Id && VariableEntryCreatureRecipe.Matches(card);
}

internal sealed class LastKnownBattlefieldPower : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        throw new InvalidOperationException("This death effect requires the source's bound last-known power.");
    public string Describe() => "its power before it died";
}
