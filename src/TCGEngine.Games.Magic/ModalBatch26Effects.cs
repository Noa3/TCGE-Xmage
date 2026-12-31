// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Double target creature's power and toughness until end of turn." (Epic Fight): the target's
/// current power and toughness as the instruction resolves are added again as turn-bound modifiers,
/// so later pumps and counters are not folded into the doubling (CR 613.4c).
/// </summary>
internal sealed class DoubleTargetPowerToughnessUntilEndOfTurnEffect : EffectComponent
{
    public override string Id => "double-target-power-toughness";
    public override string Describe() => "double target creature's power and toughness until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var power = MagicRules.PowerOf(context.State, target);
        var toughness = MagicRules.ToughnessOf(context.State, target);
        var origin = context.Resolution.Source.IsValid ? context.Resolution.Source.ToString() : "effect";
        if (power != 0)
            context.Runtime.AddCounterModifier(target.Id, new StatModifier("power", power, origin, context.State.TurnNumber));
        if (toughness != 0)
            context.Runtime.AddCounterModifier(target.Id, new StatModifier("toughness", toughness, origin, context.State.TurnNumber));
        context.Log($"{MagicCardNames.Name(context, target)}'s power and toughness are doubled until end of turn.");
    }
}

/// <summary>
/// "Creatures with power N or less can't block this turn." (Temur Charm): a rule change for the turn,
/// not a modifier on the creatures present at resolution, stored on the caster's player resources as
/// the turn and the largest active power ceiling.
/// </summary>
internal sealed class LowPowerBlockRestrictionEffect(int maximumPower) : EffectComponent
{
    internal int MaximumPower { get; } = maximumPower;
    public override string Id => FormattableString.Invariant($"low-power-cannot-block:{MaximumPower}");
    public override string Describe() => $"creatures with power {MaximumPower} or less can't block this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.State.Player(context.Controller);
        var key = LowPowerBlockRestriction.Key;
        var before = player.Resources[key];
        var turn = context.State.TurnNumber;
        var existing = before > 0 && before / 100 == turn ? before % 100 : 0;
        var next = turn * 100 + Math.Max(existing, MaximumPower);
        if (next != before)
        {
            player.Resources.Set(key, next);
            context.Runtime.Emit(new ResourceChangedEvent(player.Id, key, before, next));
        }
        context.Log($"Creatures with power {MaximumPower} or less can't block this turn.");
    }
}

internal static class LowPowerBlockRestriction
{
    internal const string Key = "magic.low-power-block-restriction";

    internal static int? MaximumPower(MatchState state)
    {
        int? maximum = null;
        foreach (var player in state.Players)
        {
            var value = player.Resources[Key];
            if (value > 0 && value / 100 == state.TurnNumber)
                maximum = Math.Max(maximum ?? 0, value % 100);
        }
        return maximum;
    }

    internal static bool Forbids(MatchState state, CardInstance card) =>
        MaximumPower(state) is { } maximum && MagicRules.PowerOf(state, card) <= maximum;

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
        {
            var value = player.Resources[Key];
            if (value <= 0 || value / 100 > state.TurnNumber) continue;
            player.Resources.Set(Key, 0);
            runtime.Emit(new ResourceChangedEvent(player.Id, Key, value, 0));
        }
    }
}

/// <summary>
/// "Creatures target player controls attack this turn if able." (Incite War): stamps every creature
/// that player controls as the instruction resolves with the turn's must-attack requirement.
/// </summary>
internal sealed class TargetPlayersCreaturesAttackThisTurnEffect : EffectComponent
{
    public override string Id => "target-players-creatures-attack-this-turn";
    public override string Describe() => "creatures target player controls attack this turn if able";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == target.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        foreach (var creature in creatures) Goad.Apply(creature, context.State.TurnNumber);
        context.Log($"{creatures.Length} creature(s) controlled by {target.Id} must attack this turn if able.");
    }
}

/// <summary>
/// "Discard up to two cards, then draw that many cards." (Cathartic Pyre): one resolution choice over
/// the controller's hand; discarding none, one, or two cards is legal, then the same number is drawn.
/// </summary>
internal sealed class DiscardUpToTwoThenDrawThatManyEffect : ResolutionChoiceEffect
{
    public override string Id => "discard-up-to-two-then-draw";
    public override string Describe() => "discard up to two cards, then draw that many cards";
    internal override string Prompt(MatchState state, PlayerId controller) => "Discard up to two cards.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(2, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
            .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var cards = selected.Select(CardOf).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card
            && card.Controller == controller).ToArray();
        if (cards.Length > 0) runtime.DiscardCardsTogether(cards);
        runtime.DrawCard(controller, cards.Length);
        runtime.Log($"{controller} discarded {cards.Length} card(s) and drew {cards.Length} card(s).");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Select(option => (Card: CardOf(option), ZoneKind.Graveyard));
}
