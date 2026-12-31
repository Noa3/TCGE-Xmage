// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Shared targets and token specs for the batch 29 modal modes.</summary>
internal static class ModalBatch29Targets
{
    internal static readonly TargetSpec FlyingCreature = new("target creature with flying",
        (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)
            && MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Flying));

    internal static readonly TargetSpec SagaYouControl = new("target Saga you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser && Saga.IsSaga(MagicRules.CurrentTypeSymbols(state, id)));

    internal static readonly TargetSpec MonocoloredInstantOrSorceryInYourGraveyard =
        new("target monocolored instant or sorcery card in your graveyard",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
                && card.Owner == chooser
                && (state.Cards.GetDefinition(id).HasType(MagicCardTypes.Instant)
                    || state.Cards.GetDefinition(id).HasType(MagicCardTypes.Sorcery))
                && MagicRules.ProtectionSourceColors(state, id).Count == 1);

    internal static readonly TargetSpec OpponentCreatureOrPlaneswalker =
        new("target creature or planeswalker an opponent controls",
            (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
                && card.Controller != chooser
                && state.OpponentsOf(chooser).Any(player => player.Id == card.Controller && !player.HasLost)
                && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                    || MagicRules.HasCurrentType(state, id, MagicCardTypes.Planeswalker)));

    internal static TargetSpec OwnGraveyardCreature(string description, bool human) => new(description,
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser
            && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)
            && CountSubtypePermanents.HasSubtype(state.Cards.GetDefinition(id), "Human") == human);
}

internal static class ModalBatch29Tokens
{
    internal static readonly TokenDefinitionSpec Squirrel =
        TokenDefinitionReader.Read("Create a 1/1 green Squirrel creature token.")!;
}

/// <summary>"~ deals N damage to each creature target player controls." (Ashling's Command, Savage Alliance).</summary>
internal sealed class DamageEachCreatureOfTargetPlayerEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"damage-each-creature-of-target-player:{Amount}");
    public override string Describe() => $"deal {Amount} damage to each creature target player controls";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } player || Amount <= 0) return;
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == player.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id)
            .ToArray();
        if (creatures.Length == 0) return;
        var affected = MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime,
            context.Resolution.Source, creatures, Amount, Describe());
        if (affected > 0) context.Log($"{affected} creature(s) controlled by {player.Id} were dealt damage.");
    }
}

/// <summary>
/// "Exile each creature with power greater/less than the number of cards in your hand."
/// (Nightmare Unmaking): the hand size is read once as the spell resolves.
/// </summary>
internal sealed class ExileCreaturesByPowerVsHandSizeEffect(bool greater) : EffectComponent
{
    internal bool Greater { get; } = greater;
    public override string Id => Greater ? "exile-creatures-power-greater-than-hand" : "exile-creatures-power-less-than-hand";
    public override string Describe() => $"exile each creature with power {(Greater ? "greater" : "less")} than the number of cards in your hand";

    public override void Resolve(EffectContext context)
    {
        var handSize = context.State.Zone(ZoneId.Of(ZoneKind.Hand, context.Controller)).Count;
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && (Greater
                    ? MagicRules.PowerOf(context.State, card) > handSize
                    : MagicRules.PowerOf(context.State, card) < handSize))
            .Select(card => card.Id)
            .ToArray();
        if (creatures.Length == 0) return;
        context.Runtime.ExileCardsTogether(creatures);
        context.Log($"{creatures.Length} creature(s) were exiled.");
    }
}

/// <summary>
/// "Gain control of all creatures with power N or greater/less until end of turn. Untap those
/// creatures. They gain haste until end of turn." (Mob Rule).
/// </summary>
internal sealed class GainControlOfCreaturesByPowerEffect(bool atLeastFour) : EffectComponent
{
    internal bool AtLeastFour { get; } = atLeastFour;
    public override string Id => AtLeastFour ? "gain-control-creatures-power-ge4" : "gain-control-creatures-power-le3";
    public override string Describe() => "gain control of all creatures with power "
        + (AtLeastFour ? "4 or greater" : "3 or less")
        + " until end of turn; untap those creatures and they gain haste";

    public override void Resolve(EffectContext context)
    {
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Where(card => MagicRules.PowerOf(context.State, card) is var power
                && (AtLeastFour ? power >= 4 : power <= 3))
            .OrderBy(card => card.Id.Value)
            .ToArray();
        foreach (var creature in creatures)
        {
            if (creature.IsTapped) context.Runtime.Untap(creature.Id);
            ControlUntilEndOfTurn.Take(context.State, creature, context.Controller, tapWhenControlEnds: false);
            GrantKeywordUntilEndOfTurnEffect.TryGrant(creature, MagicKeywords.Haste, context.State.TurnNumber);
        }
        context.Log($"{creatures.Length} creature(s) matched the power threshold and were taken until end of turn with haste.");
    }
}

/// <summary>"Remove a/one [type] counter from target permanent." (Clash of the Eikons, etc.).</summary>
internal sealed class RemoveTargetCounterEffect(string counterType, int count = 1) : EffectComponent
{
    internal string CounterType { get; } = counterType;
    internal int Count { get; } = count;
    public override string Id => $"remove-target-counter:{CounterType}:{Count}";
    public override string Describe() => $"remove {Count} {CounterType} counter(s) from target permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var remove = Math.Min(Count, target.CounterTotal(CounterType));
        if (remove <= 0) return;
        new RemoveCountersCost(CounterType, remove).Pay(target);
        context.Log($"Removed {remove} {CounterType} counter(s) from {MagicCardNames.Name(context, target)}.");
    }
}

/// <summary>
/// "Exile target player's graveyard. You gain 1 life for each card exiled this way." (Titania's Command).
/// </summary>
internal sealed class ExileTargetPlayerGraveyardGainLifeEachEffect : EffectComponent
{
    public override string Id => "exile-target-player-graveyard-gain-life-each";
    public override string Describe() => "exile target player's graveyard; gain 1 life for each card exiled this way";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } target) return;
        var cards = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, target.Id)).Order
            .Where(id => context.State.Cards.TryGet(id) is { IsToken: false })
            .ToArray();
        if (cards.Length > 0) context.Runtime.ExileCardsTogether(cards);
        if (cards.Length > 0) context.Runtime.GainLife(context.Controller, cards.Length);
        context.Log($"{target.Id}'s graveyard was exiled ({cards.Length} card(s)); {context.Controller} gains {cards.Length} life.");
    }
}

/// <summary>
/// "Target player creates N tapped [token] tokens." (Verdant Command): the tokens arrive under
/// that player's control and already tapped (CR 110.5b, 603.6).
/// </summary>
internal sealed class CreateTappedTokensForPlayerEffect(string tokenDefinitionId, IDynamicValue amount) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    internal IDynamicValue Amount { get; } = amount;
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }
    public override string Id => $"create-tapped-tokens-for-player:{TokenDefinitionId}";
    public override string Describe() => $"target player creates {Amount.Describe()} tapped {TokenDefinitionId} token(s)";

    public override void Resolve(EffectContext context)
    {
        var player = context.Resolution.PlayerTargets.FirstOrDefault();
        if (player == PlayerId.None || !context.State.TryGetPlayer(player, out var seat) || seat.HasLost) return;
        var count = Amount.Amount(context.State, context.Resolution);
        if (count <= 0) return;
        var tokens = context.Runtime.CreateBattlefieldTokensTogether(TokenDefinitionId, player, count, entersTapped: true);
        if (tokens.Count > 0)
            context.Log($"{player} creates {tokens.Count} tapped {context.State.Cards.GetDefinition(tokens[0].Id).Name} token(s).");
    }
}

/// <summary>"Target creature phases out." (Brokers Confluence): the target can belong to any player.</summary>
internal sealed class PhaseOutTargetCreatureEffect : EffectComponent
{
    public override string Id => "phase-out-target-creature";
    public override string Describe() => "target creature phases out";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target || target.PhasedOut) return;
        var phased = new HashSet<CardInstanceId> { target.Id };
        target.PhasedOut = true;
        context.Log($"{context.State.Cards.GetDefinition(target.Id).Name} phases out.");
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var card in context.State.Battlefields)
            {
                if (card.AttachedTo is { } host && phased.Contains(host) && !phased.Contains(card.Id))
                {
                    card.PhasedOut = true;
                    phased.Add(card.Id);
                    changed = true;
                }
            }
        }
    }
}

/// <summary>
/// "Remove two time counters from each permanent and each suspended card" / "Put two time
/// counters on each permanent with a time counter on it and each suspended card" (Dust of Moments).
/// </summary>
internal sealed class AdjustTimeCountersEverywhereEffect(bool add) : EffectComponent
{
    internal bool Add { get; } = add;
    public override string Id => Add ? "add-two-time-counters-everywhere" : "remove-two-time-counters-everywhere";
    public override string Describe() => Add
        ? "put two time counters on each permanent with a time counter on it and each suspended card"
        : "remove two time counters from each permanent and each suspended card";

    public override void Resolve(EffectContext context)
    {
        var suspended = context.State.Cards.All()
            .Where(card => card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(Suspend.Tag)).ToArray();
        if (Add)
        {
            foreach (var permanent in context.State.Battlefields
                .Where(card => card.CounterTotal(Suspend.TimeCounter) > 0).ToArray())
                context.Runtime.AddCounter(permanent.Id, Suspend.TimeCounter, 2);
            foreach (var card in suspended)
                context.Runtime.AddCounter(card.Id, Suspend.TimeCounter, 2);
            context.Log("Put two time counters on each permanent with a time counter and each suspended card.");
            return;
        }
        foreach (var permanent in context.State.Battlefields
            .Where(card => card.CounterTotal(Suspend.TimeCounter) > 0).ToArray())
        {
            new RemoveCountersCost(Suspend.TimeCounter, Math.Min(2, permanent.CounterTotal(Suspend.TimeCounter))).Pay(permanent);
        }
        foreach (var card in suspended)
        {
            var remove = Math.Min(2, card.CounterTotal(Suspend.TimeCounter));
            if (remove <= 0) continue;
            new RemoveCountersCost(Suspend.TimeCounter, remove).Pay(card);
            if (card.CounterTotal(Suspend.TimeCounter) == 0) card.Tags.Add(Suspend.LastTag);
        }
        context.Log("Removed up to two time counters from each permanent with time counters and each suspended card.");
    }
}

/// <summary>
/// "Until end of turn, target creature becomes an artifact in addition to its other types and gains
/// indestructible." (Stone by Sunlight). The type addition is a turn-bound record read by
/// <see cref="MagicRules.CurrentTypeSymbols"/>; the keyword uses the shared temporary grant.
/// </summary>
internal sealed class AddArtifactTypeAndIndestructibleTargetEffect : EffectComponent
{
    internal const string Kind = "magic.temporary-artifact-type";
    public override string Id => "target-becomes-artifact-and-indestructible";
    public override string Describe() => "target creature becomes an artifact in addition to its other types and gains indestructible until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var mark = new TurnBoundEffect(Kind, null, context.State.TurnNumber);
        if (!target.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == context.State.TurnNumber))
            target.TurnBound.Add(mark);
        GrantKeywordUntilEndOfTurnEffect.TryGrant(target, MagicKeywords.Indestructible, context.State.TurnNumber);
        context.Log($"{MagicCardNames.Name(context, target)} becomes an artifact in addition to its other types and gains indestructible until end of turn.");
    }

    internal static bool Applies(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == Kind
            && (effect.ExpiresOnTurn is null || effect.ExpiresOnTurn >= state.TurnNumber));
}
