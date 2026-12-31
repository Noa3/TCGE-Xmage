// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class HangarbackWalkerRecipe
{
    internal const string Name = "Hangarback Walker";
    private const string DeathSuffix = ":death-counter-thopters";
    internal static TokenDefinitionSpec Thopter { get; } =
        TokenDefinitionReader.Read("Create a 1/1 colorless Thopter artifact creature token with flying.")
        ?? throw new InvalidOperationException("The Hangarback Walker Thopter template could not be read.");

    internal static string DeathText(string set, bool modern) => modern
        ? "When this creature dies, create a 1/1 colorless Thopter artifact creature token with flying for each +1/+1 counter on this creature."
        : set switch
        {
            "Magic Origins" => "When Hangarback Walker dies, put a 1/1 colorless Thopter artifact creature token with flying onto the battlefield for each +1/+1 counter on Hangarback Walker.",
            "Masterpiece Series" => "When Hangarback Walker dies, create a 1/1 colorless Thopter artifact creature token for each +1/+1 counter on Hangarback Walker.",
            _ => "When Hangarback Walker dies, create a 1/1 colorless Thopter artifact creature token with flying for each +1/+1 counter on Hangarback Walker.",
        };

    internal static TriggeredAbility ReadDeath(XmageCard card, bool modern) => new(card.Id + DeathSuffix,
        Name + " dies", TriggerType.OnDestroyed, [], [],
        [new CreateTokenEffect(Thopter.DefinitionId, new DeathSourceCounterCount(MagicCounters.PlusOnePlusOne))],
        DeathText(card.SetName, modern), [new DiesAsItselfCondition()]);

    internal static string? DeathSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Targets.Count: 0, Costs.Count: 0,
        Effects: [CreateTokenEffect { Amount: DeathSourceCounterCount { Counter: MagicCounters.PlusOnePlusOne },
            Tapped: false, CounterType: null, CounterAmount: null } tokens],
        Conditions: [DiesAsItselfCondition],
    } trigger && tokens.TokenDefinitionId == Thopter.DefinitionId && trigger.Id.EndsWith(DeathSuffix, StringComparison.Ordinal)
        ? trigger.Id[..^DeathSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => card.Name == Name
        && DeathSource(trigger) == card.Id && VariableEntryCreatureRecipe.Matches(card)
        && trigger.Text == card.OracleText.Split('$')[1];

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) =>
        card.Name == Name && VariableEntryCreatureRecipe.Matches(card) ? Thopter : null;
}
