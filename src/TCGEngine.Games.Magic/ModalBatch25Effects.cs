// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Distribute two +1/+1 counters among one or two target creatures." (Abzan Charm): the targets are chosen
/// with the cast (CR 601.2d, 115.3), one entry per counter assigned, and each recipient must receive at least
/// one. The repeated entries name the same creature as many times as it gets counters.
/// </summary>
internal sealed class DividedCountersAmongSpec(string counter, int amount, int maxRecipients, TargetSpec single) : ITargetSpec
{
    internal string Counter { get; } = counter;
    internal int Amount { get; } = amount;
    internal int MaxRecipients { get; } = maxRecipients;
    internal TargetSpec Single { get; } = single;

    public string Describe() =>
        $"{Amount} {Counter} counters divided among " + MaxRecipients switch
        {
            2 => "one or two",
            3 => "one, two, or three",
            _ => $"up to {MaxRecipients}",
        } + (Single.Describe().Contains("you control", StringComparison.Ordinal) ? " target creatures you control" : " target creatures");

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        Single.GetLegalTargets(state, chooser);

    internal bool IsLegalPermanentTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && Single.IsLegalTarget(state, id, chooser);

    internal bool HasDivisionShape(IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack,
        IReadOnlyList<PlayerId> players) =>
        stack.Count == 0 && players.Count == 0 && cards.Count == Amount
        && cards.Distinct().Count() is var distinct && distinct >= 1 && distinct <= MaxRecipients;
}

/// <summary>Puts each recipient of a <see cref="DividedCountersAmongSpec"/> one counter per entry naming it.</summary>
internal sealed class DividedCountersAmongEffect(string counter, int amount) : EffectComponent
{
    internal string Counter { get; } = counter;
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"divided-counters-among:{Counter}:{Amount}");
    public override string Describe() => $"put {Amount} {Counter} counters divided as you choose among the targets";

    public override void Resolve(EffectContext context)
    {
        var spec = context.Resolution.Ability.Targets.OfType<DividedCountersAmongSpec>().FirstOrDefault();
        // CR 608.2b: an illegal recipient receives no counters; legal recipients keep their share.
        foreach (var group in context.Resolution.Targets.GroupBy(id => id))
        {
            if (context.State.Cards.TryGet(group.Key) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            if (spec is not null && !spec.IsLegalPermanentTarget(context.State, group.Key, context.Controller)) continue;
            context.Runtime.AddCounter(card.Id, Counter, group.Count());
        }
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateDividedCountersAmongTargets(MatchState state, DividedCountersAmongSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (!spec.HasDivisionShape(cards, stack, players))
            return ActionResult.Rejected($"Distribute {spec.Amount} {spec.Counter} counters among at most {spec.MaxRecipients} target(s), naming each once per counter.");
        return cards.Distinct().All(id => state.Cards.TryGet(id) is not null
                && spec.IsLegalPermanentTarget(state, id, chooser)
                && CanTargetByShroudAndHexproof(state, chooser, id, Teams))
            ? ActionResult.AcceptedResult : ActionResult.Rejected("A selected permanent is not a legal creature target.");
    }

    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateDividedCountersAmongOffers(MatchState state, DividedCountersAmongSpec spec, CardInstanceId source, int budget,
            IReadOnlyList<string>? announcedColors, PlayerId? chosenBy = null)
    {
        var chooser = chosenBy ?? state.PriorityPlayer;
        var candidates = spec.GetLegalTargets(state, chooser)
            .Where(id => state.Cards.TryGet(id) is not null && CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
            .Distinct().ToArray();
        var emitted = 0;
        for (var size = 1; size <= Math.Min(spec.MaxRecipients, Math.Min(spec.Amount, candidates.Length)); size++)
            foreach (var chosen in DividedAmongCombinations(candidates.Length, size))
            foreach (var shares in DividedAmongCompositions(spec.Amount, size))
            {
                if (emitted++ >= budget) yield break;
                var cards = new List<CardInstanceId>();
                for (var i = 0; i < size; i++)
                    for (var n = 0; n < shares[i]; n++)
                        cards.Add(candidates[chosen[i]]);
                yield return (cards, Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
            }
    }
}

/// <summary>"Creatures don't untap during target player's next untap step." (Blinding Beam): the target player's
/// current creatures are fixed as the spell resolves and skip that player's next untap step.</summary>
internal sealed class SkipTargetPlayerCreaturesUntapEffect : EffectComponent
{
    public override string Id => "skip-target-player-creatures-next-untap";
    public override string Describe() => "creatures target player controls don't untap during that player's next untap step";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var group = context.State.Battlefields
            .Where(card => card.Controller == target.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        foreach (var card in group) NextUntapRestriction.Apply(card, target.Id);
        context.Log($"{group.Length} creature(s) won't untap during {target.Id}'s next untap step.");
    }
}

/// <summary>
/// "Put up to two creature cards from your hand onto the battlefield." (Tooth and Nail): a resolution choice
/// over the controller's creature cards in hand; putting none, one, or two onto the battlefield is legal.
/// </summary>
internal sealed class PutUpToTwoCreatureCardsFromHandEffect : ResolutionChoiceEffect
{
    public override string Id => "put-up-to-two-creatures-from-hand";
    public override string Describe() => "put up to two creature cards from your hand onto the battlefield";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put up to two creature cards from your hand onto the battlefield.";
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(2, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = new List<DecisionOption>();
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order)
        {
            var definition = state.Cards.GetDefinition(id);
            if (!definition.HasType(MagicCardTypes.Creature) || definition.HasType(MagicCardTypes.Land)) continue;
            options.Add(new DecisionOption($"card:{id.Value}", definition.Name, id));
        }
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var chosen in selected)
        {
            var card = CardOf(chosen);
            if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Hand } held || held.Controller != controller) continue;
            runtime.MoveCard(card, ZoneId.Battlefield);
            runtime.Log($"{controller} puts {state.Cards.GetDefinition(card).Name} onto the battlefield.");
        }
    }
}

/// <summary>
/// "Draw cards equal to the greatest power among creatures you control. You lose life equal to the number of
/// cards drawn this way." (Rise of the Deathbringer): the life loss counts the actual draws this instruction made
/// (replacement effects that replace a draw instead of drawing are not counted), as the draw events occurring
/// during the draw instruction carry them.
/// </summary>
internal sealed class DrawCardsThenLoseLifeEffect(IDynamicValue count) : EffectComponent
{
    internal IDynamicValue Count { get; } = count;
    public override string Id => "draw-then-lose-life:" + Count.Describe();
    public override string Describe() =>
        $"draw cards equal to {Count.Describe()}, then lose life equal to the number of cards drawn this way";

    public override void Resolve(EffectContext context)
    {
        var amount = Math.Max(0, Count.Amount(context.State, context.Resolution));
        var firstEvent = context.State.Events.Count;
        context.Log($"{context.Controller} is instructed to draw {amount} card(s).");
        context.Runtime.DrawCard(context.Controller, amount);
        var drawn = context.State.Events.Skip(firstEvent).OfType<CardDrawnEvent>()
            .Count(evt => evt.Player == context.Controller);
        if (drawn > 0) context.Runtime.LoseLife(context.Controller, drawn);
        context.Log($"{context.Controller} drew {drawn} card(s) this way and loses {drawn} life.");
    }
}
