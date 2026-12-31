// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put a +1/+1 counter on target creature that saddled it this turn" (Giant Beaver): the rider is
/// one of the creatures recorded as saddling the source this turn, chosen as the trigger resolves.
/// </summary>
internal sealed class RiderCounterChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "saddled-by-counter";

    public override string Describe() => "put a +1/+1 counter on target creature that saddled it this turn";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a creature that saddled this creature this turn.";

    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        Saddle.SaddledBy(state, source)
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen]) return;
        var rider = CardOf(chosen);
        if (state.Cards.TryGet(rider) is { Zone.Kind: ZoneKind.Battlefield })
            runtime.AddCounter(rider, MagicCounters.PlusOnePlusOne, 1);
    }
}

/// <summary>
/// "You lose N life unless you attacked with a creature this turn" (Bellowing Saddlebrute, raid
/// inverted): the loss happens only when no creature the controller controls attacked this turn.
/// </summary>
internal sealed class LoseLifeUnlessAttackedEffect(int amount) : EffectComponent
{
    public override string Id => $"lose-life-unless-attacked:{amount}";

    public override string Describe() => $"you lose {amount} life unless you attacked with a creature this turn";

    public override void Resolve(EffectContext context)
    {
        if (Amount <= 0) return;
        var attacked = context.State.Battlefields.Any(card => card.Controller == context.Controller
            && card.TurnBound.Any(mark => mark.Kind == AttackedThisTurnCondition.Kind
                && mark.ExpiresOnTurn == context.State.TurnNumber));
        if (!attacked) context.Runtime.LoseLife(context.Controller, Amount);
    }

    internal int Amount { get; } = amount;
}

/// <summary>
/// "Then you may return any number of creatures that saddled it this turn to their owner's hand"
/// (Rambling Possum): any subset of the recorded riders, or none.
/// </summary>
internal sealed class RiderReturnChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "saddled-by-return";

    public override string Describe() => "return any number of creatures that saddled it this turn to their owner's hand";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Return any number of creatures that saddled this creature this turn to their owner's hand?";

    internal override int MinSelections(int options) => 0;

    internal override int MaxSelections(int options) => options;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var riders = Saddle.SaddledBy(state, source)
            .Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield })
            .OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return [.. riders, new DecisionOption("none", "Return none")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var choice in selected)
        {
            if (choice == "none") continue;
            var rider = CardOf(choice);
            if (state.Cards.TryGet(rider) is { Zone.Kind: ZoneKind.Battlefield } card)
                runtime.MoveCard(rider, ZoneId.Of(ZoneKind.Hand, card.Owner));
        }
    }
}
