// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When Chasm Skulker dies, create X 1/1 blue Squid creature tokens with islandwalk, where X
/// is the number of +1/+1 counters on Chasm Skulker." — the counted-death-token shape of
/// Hangarback Walker, bound through the counter-source machinery (the count is the departing
/// permanent's last-known +1/+1 counter total).
/// </summary>
internal static class ChasmSkulkerTriggers
{
    internal const string Name = "Chasm Skulker";
    private const string DeathSuffix = ":death-counter-squids";

    internal static TokenDefinitionSpec Squid { get; } =
        TokenDefinitionReader.Read("Create a 1/1 blue Squid creature token with islandwalk.")
        ?? throw new InvalidOperationException("The Chasm Skulker Squid template could not be read.");

    internal static string DeathText(string set) => set switch
    {
        "Magic 2015" => $"When {Name} dies, put X 1/1 blue Squid creature tokens with islandwalk onto the battlefield, where X is the number of +1/+1 counters on {Name}.",
        "Final Fantasy Commander" => "When this creature dies, create X 1/1 blue Squid creature tokens with islandwalk, where X is the number of +1/+1 counters on this creature.",
        _ => $"When {Name} dies, create X 1/1 blue Squid creature tokens with islandwalk, where X is the number of +1/+1 counters on {Name}.",
    };

    internal static TriggeredAbility? Read(XmageCard card, string text, int index) =>
        card.Name == Name && text.Trim() == DeathText(card.SetName)
            ? new TriggeredAbility($"{card.Id}{DeathSuffix}", $"{Name} dies", TriggerType.OnDestroyed, [], [],
                [new CreateTokenEffect(Squid.DefinitionId, new DeathSourceCounterCount(MagicCounters.PlusOnePlusOne))],
                DeathText(card.SetName), [new DiesAsItselfCondition()])
            : null;

    internal static string? DeathSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnDestroyed, NeedsOnBattlefield: true, Step: "", Targets.Count: 0, Costs.Count: 0,
        Effects: [CreateTokenEffect { Amount: DeathSourceCounterCount { Counter: MagicCounters.PlusOnePlusOne },
            Tapped: false, CounterType: null, CounterAmount: null } tokens],
        Conditions: [DiesAsItselfCondition],
    } trigger && tokens.TokenDefinitionId == Squid.DefinitionId && trigger.Id.EndsWith(DeathSuffix, StringComparison.Ordinal)
        ? trigger.Id[..^DeathSuffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => card.Name == Name
        && DeathSource(trigger) == card.Id
        && trigger.Text == card.OracleText.Split('$')[1];

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) =>
        card.Name == Name ? Squid : null;
}
