// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class MagaRecipe
{
    internal const string Name = "Maga, Traitor to Mortals";
    private const string Suffix = ":entry-counter-life-loss";
    internal const string LegacyTrigger = "When Maga enters the battlefield, target player loses life equal to the number of +1/+1 counters on it.";
    internal const string ModernTrigger = "When Maga enters, target player loses life equal to the number of +1/+1 counters on it.";

    internal static TriggeredAbility Read(XmageCard card) => new(card.Id + Suffix, "Maga's life loss", TriggerType.OnEnterBattlefield,
        [], [new PlayerTargetSpec()], [new MagaLifeLossInstruction()], card.OracleText.Split('$')[1]);

    internal static string? TriggerSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
        Targets: [PlayerTargetSpec { OpponentsOnly: false }], Effects: [MagaLifeLossInstruction],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => card.Name == Name
        && TriggerSource(trigger) == card.Id && VariableEntryCreatureRecipe.Matches(card) && trigger.Text == card.OracleText.Split('$')[1];
}

internal sealed class MagaLifeLossInstruction : IEffect
{
    public string Id => "lose-target-player-life:source-plus-one-counters";
    public string Describe() => "target player loses life equal to the number of +1/+1 counters on Maga";
}
