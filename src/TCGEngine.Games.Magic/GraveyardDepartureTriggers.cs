// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever one or more [creature] cards leave your graveyard [during your turn], &lt;exact body&gt;." Collected as a card moves
/// out of its owner's graveyard (MagicRules.OnCardZoneChanged). "One or more" is one trigger per event: while the trigger of
/// this source already waits from the same action, further cards leaving with it add nothing.
/// </summary>
internal static class GraveyardDepartureTriggers
{
    private static readonly (string Head, bool Creatures, bool YourTurn)[] Heads =
    [
        ("Whenever one or more cards leave your graveyard, ", false, false),
        ("Whenever one or more creature cards leave your graveyard, ", true, false),
        ("Whenever one or more cards leave your graveyard during your turn, ", false, true),
        ("Whenever one or more creature cards leave your graveyard during your turn, ", true, true),
        // The singular form inside a multi-event sentence (Syr Konrad).
        ("Whenever a creature card leaves your graveyard, ", true, false),
        ("Whenever a card leaves your graveyard, ", false, false),
    ];

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        foreach (var (head, creatures, yourTurn) in Heads)
            if (text.StartsWith(head, StringComparison.Ordinal)
                && ExactTriggerBody.Read(text[head.Length..], card.Name) is { Count: > 0 } effects && !ExactTriggerBody.HasUnanswerableScry(effects))
                return new TriggeredAbility($"{card.Id}:event{index}", head.TrimEnd(' ', ','), TriggerType.OnLeftGraveyard, [], [], effects, text,
                    [new LeftOwnGraveyardCondition(creatures, yourTurn)], needsOnBattlefield: true, step: "");
        return null;
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability)
    {
        // The collector's predicate sees the unstripped ability (a Class band condition may lead).
        var conds = ability.Conditions.Count > 0 && ability.Conditions[0] is LevelBandCondition
            ? ability.Conditions.Skip(1).ToArray() : ability.Conditions;
        if (conds is not [LeftOwnGraveyardCondition condition]
            || ability is not { Trigger: TriggerType.OnLeftGraveyard, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
            || Heads.FirstOrDefault(entry => ability.Text.StartsWith(entry.Head, StringComparison.Ordinal)) is not { Head: { } head } entry
            || entry.Creatures != condition.Creatures || entry.YourTurn != condition.YourTurn) return false;
        return ExactTriggerBody.Matches(ability.Text[head.Length..], definition.Name, ability.Effects)
            && !ExactTriggerBody.HasUnanswerableScry(ability.Effects);
    }
}

/// <summary>The departed card was in its owner's graveyard, owned by this trigger's controller (a creature card; on their turn).</summary>
internal sealed class LeftOwnGraveyardCondition(bool creatures, bool yourTurn) : IEventAwareCondition
{
    internal bool Creatures { get; } = creatures;
    internal bool YourTurn { get; } = yourTurn;
    public bool IsMet(EffectContext context) => false;
    public string Describe() => Creatures ? "one or more creature cards left your graveyard" : "one or more cards left your graveyard";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects is [var departed]
        && context.State.Cards.TryGet(departed) is { } card && card.Owner == context.Controller
        && (!Creatures || context.State.Cards.GetDefinition(departed).HasType(MagicCardTypes.Creature))
        && (!YourTurn || context.State.IsActivePlayer(context.Controller));
}
