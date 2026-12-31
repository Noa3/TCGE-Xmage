// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ deals N damage to each of one or two targets." (Prismari Charm): one or two distinct damage
/// targets, each named once, in the physical-card and player channels (CR 115.1d, 601.2c).
/// </summary>
internal sealed class OneOrTwoDamageTargetsSpec : ITargetSpec
{
    private static readonly DamageTargetSpec Damage = new();

    public string Describe() => "one or two damage targets";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        Damage.GetLegalTargets(state, chooser);

    internal IReadOnlyList<PlayerId> GetLegalPlayerTargets(MatchState state, PlayerId chooser) =>
        Damage.GetLegalPlayerTargets(state, chooser);

    internal bool IsLegalPermanentTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        Damage.IsLegalPermanentTarget(state, id, chooser);

    internal bool HasTargetShape(IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack,
        IReadOnlyList<PlayerId> players) =>
        stack.Count == 0 && cards.Count + players.Count is 1 or 2
        && cards.Distinct().Count() == cards.Count && players.Distinct().Count() == players.Count;
}

internal sealed class OneOrTwoDamageEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"one-or-two-damage:{Amount}");
    public override string Describe() => $"deal {Amount} damage to each of one or two targets";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        foreach (var group in context.Resolution.Targets.GroupBy(id => id))
        {
            if (context.State.Cards.TryGet(group.Key) is not { Zone.Kind: ZoneKind.Battlefield }) continue;
            foreach (var _ in group)
                MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, source, group.Key, Amount, Describe());
        }
        foreach (var player in context.Resolution.PlayerTargets)
        {
            if (!context.State.TryGetPlayer(player, out var statePlayer) || statePlayer.HasLost) continue;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(source, context.Controller, player, Amount));
        }
        context.Log($"{context.Controller} deals {Amount} damage to each of {context.Resolution.Targets.Count + context.Resolution.PlayerTargets.Count} target(s).");
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateOneOrTwoDamageTargets(MatchState state, OneOrTwoDamageTargetsSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (!spec.HasTargetShape(cards, stack, players))
            return ActionResult.Rejected("Choose one or two distinct targets.");
        if (cards.Distinct().Any(id => state.Cards.TryGet(id) is null || !spec.IsLegalPermanentTarget(state, id, chooser)
            || !CanTargetByShroudAndHexproof(state, chooser, id, Teams)))
            return ActionResult.Rejected("A selected permanent is not a legal damage target.");
        var legalPlayers = spec.GetLegalPlayerTargets(state, chooser);
        return players.All(id => legalPlayers.Contains(id)
                && !PlayerProtection.FromEverything(state, id)
                && !GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                && !PlayerHexproofStatics.HoldsFor(state, id, chooser, Teams)
                && !PlayerShroudStatics.HoldsFor(state, id))
            ? ActionResult.AcceptedResult : ActionResult.Rejected("A selected player is not a legal damage target.");
    }

    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateOneOrTwoDamageTargetOffers(MatchState state, OneOrTwoDamageTargetsSpec spec, CardInstanceId source, int budget,
            IReadOnlyList<string>? announcedColors, PlayerId? chosenBy = null)
    {
        var chooser = chosenBy ?? state.PriorityPlayer;
        var recipients = spec.GetLegalPlayerTargets(state, chooser)
            .Where(id => !PlayerProtection.FromEverything(state, id)
                && !GainPlayerHexproofUntilEndOfTurnEffect.Holds(state, id)
                && !PlayerHexproofStatics.HoldsFor(state, id, chooser, Teams)
                && !PlayerShroudStatics.HoldsFor(state, id))
            .Select(player => ((CardInstanceId?)null, (PlayerId?)player))
            .Concat(spec.GetLegalTargets(state, chooser)
                .Where(id => state.Cards.TryGet(id) is not null && CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                    && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
                .Distinct().Select(id => ((CardInstanceId?)id, (PlayerId?)null)))
            .ToArray();
        var emitted = 0;
        for (var size = Math.Min(2, recipients.Length); size >= 1; size--)
            foreach (var chosen in DividedAmongCombinations(recipients.Length, size))
            {
                if (emitted++ >= budget) yield break;
                var cards = new List<CardInstanceId>();
                var players = new List<PlayerId>();
                foreach (var index in chosen)
                {
                    var (card, player) = recipients[index];
                    if (card is { } id) cards.Add(id); else players.Add(player!.Value);
                }
                yield return (cards, Array.Empty<StackItemId>(), players);
            }
    }
}

/// <summary>
/// "Prevent all damage a source of your choice would deal this turn." (Rith's Charm): marks every
/// damage event from the chosen source prevented for the turn. The marker is a turn-bound entry on
/// the source card, so snapshots/replays keep it and it expires with the turn.
/// </summary>
internal static class PreventAllDamageBySource
{
    internal const string Kind = "magic.prevent-all-damage-by-source";

    internal static void Mark(CardInstance card, int turn)
    {
        if (!card.TurnBound.Any(effect => effect.Kind == Kind
                && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn >= turn)))
            card.TurnBound.Add(new TurnBoundEffect(Kind, null, turn));
    }

    internal static bool Applies(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { } card
        && card.TurnBound.Any(effect => effect.Kind == Kind
            && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn >= state.TurnNumber));
}

internal sealed class ChoosePreventAllDamageSourceEffect : ResolutionChoiceEffect
{
    public override string Id => "choose-source-prevent-all-damage";
    public override string Describe() => "prevent all damage a source of your choice would deal this turn";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose a source. Prevent all damage it would deal this turn.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. state.Battlefields.Select(card => card.Id)
            .Concat(state.Stack.Where(entry => entry.Kind == StackItemKind.Spell).Select(entry => entry.SourceCard))
            // The resolving modal spell entry is pushed back while its choice waits; it is not a
            // damage source choice on the stack and must not change the option list between validation passes.
            .Where(id => id.IsValid && id != source && state.Cards.TryGet(id) is not null)
            .Distinct().OrderBy(id => id.Value)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || state.Cards.TryGet(CardOf(chosen)) is not { } card) return;
        PreventAllDamageBySource.Mark(card, state.TurnNumber);
        runtime.Log($"All damage {state.Cards.GetDefinition(card.Id).Name} would deal this turn is prevented.");
    }
}

/// <summary>
/// "Prevent all damage target instant or sorcery spell would deal this turn." (Dromoka's Command):
/// resolves to a marker on the targeted spell's card; the spell's later damage is prevented.
/// </summary>
internal sealed class PreventAllDamageByTargetSpellEffect : EffectComponent
{
    public override string Id => "prevent-all-damage-by-target-spell";
    public override string Describe() => "prevent all damage target instant or sorcery spell would deal this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.StackTargetOrNull(0) is not { } spell || !spell.SourceCard.IsValid
            || context.State.Cards.TryGet(spell.SourceCard) is not { } card) return;
        PreventAllDamageBySource.Mark(card, context.State.TurnNumber);
        context.Log($"All damage {context.State.Cards.GetDefinition(card.Id).Name} would deal this turn is prevented.");
    }
}

/// <summary>
/// "Remove two time counters from target permanent or suspended card." (Fury Charm). Removes as
/// many time counters as are present (up to the printed two); when the last time counter leaves a
/// suspended card, its owner's suspend cast trigger is armed through <see cref="Suspend.LastTag"/>.
/// </summary>
internal sealed class RemoveTimeCountersEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => $"remove-counters:time:{Count}";
    public override string Describe() => $"remove {Count} time counters from target permanent or suspended card";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        var remove = Math.Min(Count, target.CounterTotal(Suspend.TimeCounter));
        if (remove <= 0) return;
        new RemoveCountersCost(Suspend.TimeCounter, remove).Pay(target);
        if (target.Zone.Kind == ZoneKind.Exile && target.Tags.Contains(Suspend.Tag)
            && target.CounterTotal(Suspend.TimeCounter) == 0)
            target.Tags.Add(Suspend.LastTag);
        context.Log($"Removed {remove} time counter(s) from {MagicCardNames.Name(context, target)}.");
    }
}

/// <summary>
/// The trailing resolution choice of Scout the City's "Mill three cards. You may put a permanent
/// card from among them into your hand. You gain 3 life." The milled cards carry a temporary tag so
/// the legal options are exactly the three cards milled by this resolution.
/// </summary>
internal sealed class ScoutTheCityChoiceEffect : ResolutionChoiceEffect
{
    internal const string TagPrefix = "magic.scout-city-milled:";
    private static string TagFor(PlayerId controller) => TagPrefix + controller.Value.ToString(CultureInfo.InvariantCulture);

    public override string Id => "scout-the-city-permanent-choice";
    public override string Describe() => "you may put a permanent card among the milled cards into your hand; you gain 3 life";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "You may put a permanent card from among the milled cards into your hand. You gain 3 life.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(1, options);

    private static CardInstanceId[] Milled(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Where(id => state.Cards.TryGet(id) is { } card && card.Tags.Contains(TagFor(controller))).ToArray();

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
    [
        .. Milled(state, controller)
            .Where(id => MagicCardTypes.IsPermanent(state.Cards.GetDefinition(id).Types))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var milled = Milled(state, controller);
        if (selected is [var chosen])
        {
            var card = CardOf(chosen);
            if (milled.Contains(card)) runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, controller));
        }
        Cleanup(state, controller);
        runtime.GainLife(controller, 3);
        runtime.Log($"{controller} gains 3 life (Scout the City).");
    }

    internal override void NoOptions(EffectContext context)
    {
        Cleanup(context.State, context.Controller);
        context.Runtime.GainLife(context.Controller, 3);
        context.Log($"{context.Controller} gains 3 life (Scout the City).");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller,
        IReadOnlyList<string> selected) =>
        selected is [var chosen] ? [(CardOf(chosen), ZoneKind.Hand)] : [];

    private static void Cleanup(MatchState state, PlayerId controller)
    {
        var tag = TagFor(controller);
        foreach (var card in state.Cards.All())
            if (card.Tags.Contains(tag)) card.Tags.Remove(tag);
    }
}
