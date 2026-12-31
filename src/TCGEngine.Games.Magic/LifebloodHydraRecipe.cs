// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class LifebloodHydraRecipe
{
    internal const string Name = "Lifeblood Hydra";
    private const string DeathSuffix = ":death-power-life-draw";
    private static readonly LastKnownBattlefieldPower Value = new();

    internal static string DeathText(bool modern) => (modern ? "When this creature dies" : "When Lifeblood Hydra dies")
        + ", you gain life and draw cards equal to its power.";

    internal static TriggeredAbility ReadDeath(XmageCard card, bool modern) => new(card.Id + DeathSuffix,
        "Gain life and draw cards equal to this creature's last power", TriggerType.OnDestroyed, [], [],
        [new ChangeLifeEffect(Value), new DrawCardsEffect(Value)], DeathText(modern), [new DiesAsItselfCondition()]);

    internal static string? DeathSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Targets.Count: 0, Costs.Count: 0,
        Effects: [ChangeLifeEffect { Value: LastKnownBattlefieldPower, Who: null }, DrawCardsEffect { Value: LastKnownBattlefieldPower, Who: null }],
        Conditions: [DiesAsItselfCondition],
    } trigger && trigger.Id.EndsWith(DeathSuffix, StringComparison.Ordinal) ? trigger.Id[..^DeathSuffix.Length] : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility trigger) => definition.Name == Name
        && DeathSource(trigger) == definition.Id && VariableEntryCreatureRecipe.Matches(definition)
        && trigger.Text == definition.OracleText.Split('$')[2];
}
