// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PrimordialHydraRecipe
{
    internal const string Name = "Primordial Hydra";
    private const string UpkeepSuffix = ":upkeep-double-counters";
    private static readonly DoubleCountersEffect Growth = new();

    private static string UpkeepText(bool modern) => "At the beginning of your upkeep, double the number of +1/+1 counters on "
        + (modern ? "this creature" : Name) + ".";

    internal static string OracleTail(bool modern) => "$" + UpkeepText(modern) + "$"
        + (modern ? "This creature" : Name) + " has trample as long as it has ten or more +1/+1 counters on it.";

    internal static TriggeredAbility ReadUpkeep(XmageCard card, bool modern) => new(card.Id + UpkeepSuffix,
        "Double this creature's +1/+1 counters", TriggerType.OnTurnStart, [], [], [Growth], UpkeepText(modern));

    internal static string? UpkeepSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnTurnStart, NeedsOnBattlefield: true, Step: "", Targets.Count: 0,
        Costs.Count: 0, Effects: [DoubleCountersEffect], Conditions.Count: 0,
    } trigger && trigger.Id.EndsWith(UpkeepSuffix, StringComparison.Ordinal) ? trigger.Id[..^UpkeepSuffix.Length] : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility trigger) => definition.Name == Name
        && UpkeepSource(trigger) == definition.Id && VariableEntryCreatureRecipe.Matches(definition)
        && trigger.Text == definition.OracleText.Split('$')[1];

    internal static bool HasTrample(MatchState state, CardInstance card) => !card.IsFaceDown && card.Zone.Kind == ZoneKind.Battlefield
        && state.Cards.GetDefinition(card.Id) is { Name: Name } definition && VariableEntryCreatureRecipe.Matches(definition)
        && ReadCounterTotal(card) >= 10;

    private static long ReadCounterTotal(CardInstance card) => card.CountersOfType(MagicCounters.PlusOnePlusOne).Sum(counter => (long)counter.Amount);

    private sealed class DoubleCountersEffect : EffectComponent
    {
        public override string Id => "double-source-plus-one-counters";
        public override string Describe() => "double the number of +1/+1 counters on this creature";

        public override void Resolve(EffectContext context)
        {
            var source = context.State.Cards.Get(context.Resolution.Source);
            var current = ReadCounterTotal(source);
            // Stay within the engine's Int32 counter-total representation.
            var increase = (int)Math.Max(0, Math.Min(current, int.MaxValue - current));
            if (increase > 0) context.Runtime.AddCounter(source.Id, MagicCounters.PlusOnePlusOne, increase);
        }
    }
}
