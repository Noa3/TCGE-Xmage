// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Suspend N—{cost} (CR 702.62a). From the hand, pay {cost} and exile the card with N time counters (modelled as a hand
/// ability, timed like casting it). At the beginning of its owner's upkeep a time counter is removed (a trigger bound from
/// exile, MagicRules.CollectSuspendUpkeep); when the last one is removed, its owner may cast it without paying its mana
/// cost (a validated resolution choice, cast during that resolution); a creature cast this way has haste.
/// </summary>
internal static partial class Suspend
{
    internal const string Tag = "magic.suspended";
    internal const string LastTag = "magic.suspend-last";
    internal const string HasteTag = "magic.suspend-haste";
    internal const string OfferTag = Cascade.OfferPrefix + "suspend";
    internal const string TimeCounter = "time";

    [GeneratedRegex(@"\ASuspend (?<n>\d{1,2}) ?(?:--|-|\u2014|\u2013|\uFFFD|&mdash;)? ?(?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static (int Count, string Cost)? Read(string line) => Line().Match(line.Trim()) is { Success: true } match
        ? (int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture), match.Groups["cost"].Value) : null;

    internal static bool IsLine(string line) => Read(line) is not null;

    internal static IEnumerable<ICardAbility> Abilities(XmageCard card, int count, IReadOnlyList<ICost> price, string text)
    {
        var instant = card.Types.Contains(MagicCardTypes.Instant) || card.OracleText.Split('$').Any(field => field.Trim() == "Flash");
        yield return new ActivatedAbility($"{card.Id}:suspend", "Suspend", price, [], [new SuspendEffect(count)], text,
            activation: instant ? [FromHandCondition.Instance] : [FromHandCondition.Instance, SorceryTimingCondition.Instance]);
        yield return new TriggeredAbility($"{card.Id}:suspend-upkeep", "Suspend: remove a time counter", TriggerType.OnTurnStart, [], [],
            [new SuspendCounterEffect()], text, [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");
        yield return new TriggeredAbility($"{card.Id}:suspend-cast", "Suspend: cast it", TriggerType.OnTurnStart, [], [],
            [new SuspendCastEffect()], text, [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Conditions: [SelfCastOnlyCondition], Effects: [SuspendCounterEffect or SuspendCastEffect] }
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));
}

internal sealed class SuspendEffect(int count) : EffectComponent
{
    internal int Count { get; } = count;
    public override string Id => FormattableString.Invariant($"suspend:{Count}");
    public override string Describe() => FormattableString.Invariant($"exile this card with {Count} time counters on it");

    public override void Resolve(EffectContext context)
    {
        var id = context.Resolution.Source;
        if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Hand } card || card.Owner != context.Controller) return;
        context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        var exiled = context.State.Cards.Get(id);
        exiled.Tags.Add(Suspend.Tag);
        context.Runtime.AddCounter(id, Suspend.TimeCounter, Count);
        context.Log($"{MagicCardNames.Name(context, exiled)} is suspended with {Count} time counter(s).");
    }
}

internal sealed class SuspendCounterEffect : EffectComponent
{
    public override string Id => "suspend-upkeep";
    public override string Describe() => "remove a time counter from this card";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Exile } card || !card.Tags.Contains(Suspend.Tag)) return;
        if (card.CounterTotal(Suspend.TimeCounter) <= 0) return;
        new RemoveCountersCost(Suspend.TimeCounter, 1).Pay(card);
        if (card.CounterTotal(Suspend.TimeCounter) == 0) card.Tags.Add(Suspend.LastTag);
    }
}

internal sealed class SuspendCastEffect : ResolutionChoiceEffect
{
    public override string Id => "suspend-cast";
    public override string Describe() => "you may cast this card without paying its mana cost";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Suspend: cast this card without paying its mana cost?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Exile } card || card.Owner != controller || !card.Tags.Contains(Suspend.Tag)) return [];
        var options = Cascade.CastOptions(state, controller, source);
        options.Add(new DecisionOption("decline", "Leave it exiled", source));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

public sealed partial class MagicRules
{
    private void CollectSuspendUpkeep(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.Upkeep)) return;
        // CR 805.4a: with shared team turns every active player's upkeep begins.
        foreach (var card in state.ActivePlayers.SelectMany(player => state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player)))
                     .Where(card => card.Tags.Contains(Suspend.Tag) && card.CounterTotal(Suspend.TimeCounter) > 0).OrderBy(card => card.Id.Value).ToArray())
            BindSuspendTrigger(state, card, typeof(SuspendCounterEffect), runtime);
    }

    private void CollectSuspendCast(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Suspend.LastTag)).ToArray())
        {
            card.Tags.Remove(Suspend.LastTag);
            if (card.Zone.Kind == ZoneKind.Exile) BindSuspendTrigger(state, card, typeof(SuspendCastEffect), runtime);
        }
    }

    private void BindSuspendTrigger(MatchState state, CardInstance card, Type effect, IEffectRuntime runtime)
    {
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card.Id))
                     .Where(ability => ability.Effects is [var only] && only.GetType() == effect && Suspend.Supports(state.Cards.GetDefinition(card.Id), ability)))
        {
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{ability.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
                Ability = ability, Source = card.Id, Controller = card.Owner, Reason = "suspend",
            });
            runtime.Log($"{card.Owner} has a waiting trigger: {ability.Name}");
        }
    }

    private void CastSuspendChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (Cascade.TargetsOf(selected) is not var (targets, players) || state.Cards.TryGet(entry.Resolution.Source) is not
            { Zone.Kind: ZoneKind.Exile } card || !card.Tags.Contains(Suspend.Tag)) return;
        var definition = state.Cards.GetDefinition(card.Id);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = card.Id, Targets = targets, PlayerTargets = players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        card.Tags.Add(Suspend.OfferTag);
        card.Tags.Remove(Suspend.Tag);
        if (definition.HasType(MagicCardTypes.Creature)) card.Tags.Add(Suspend.HasteTag);
        CastCard(state, play, runtime);
        state.Cards.Get(card.Id).Tags.Remove(Suspend.OfferTag);
    }
}
