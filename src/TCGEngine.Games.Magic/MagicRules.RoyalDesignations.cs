// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using System.Text.Json;

namespace TCGEngine.Games.Magic;

internal enum RoyalDesignation { Monarch, Initiative }

// This instruction both changes public match state and collects an inherent rule trigger.
// It is dispatched by the owning MagicRules resolution loop, not a card-local listener.
internal sealed record TakeDesignationEffect(RoyalDesignation Designation) : IEffect
{
    public string Id => "take:" + Designation;
    public string Describe() => Designation == RoyalDesignation.Monarch ? "become the monarch" : "take the initiative";
}
internal sealed class VentureUndercityEffect : EffectComponent
{
    public override string Id => "venture:undercity";
    public override string Describe() => "venture into Undercity";
    public override void Resolve(EffectContext ctx) => UndercityRules.Venture(ctx);
}

internal static class RoyalDesignations
{
    internal const string Monarch = "magic.designation.monarch", Initiative = "magic.designation.initiative";
    internal static readonly TriggeredAbility Draw = Rule("monarch.draw", "Monarch draws a card", TriggerType.OnTurnEnd, new DrawCardsEffect(1));
    internal static readonly TriggeredAbility Upkeep = Rule("initiative.upkeep", "Upkeep — venture into Undercity", TriggerType.OnTurnStart, new VentureUndercityEffect());
    internal static readonly TriggeredAbility Taken = Rule("initiative.taken", "Take the initiative — venture into Undercity", TriggerType.OnDesignationTaken, new VentureUndercityEffect());
    internal static readonly TriggeredAbility CrownHit = Rule("monarch.damage", "Combat damage — become the monarch", TriggerType.OnCombatDamageDealt, new TakeDesignationEffect(RoyalDesignation.Monarch));
    internal static readonly TriggeredAbility InitiativeHit = Rule("initiative.damage", "Combat damage — take the initiative", TriggerType.OnCombatDamageDealt, new TakeDesignationEffect(RoyalDesignation.Initiative));
    private static readonly TriggeredAbility[] Rules = [Draw, Upkeep, Taken, CrownHit, InitiativeHit];
    private static TriggeredAbility Rule(string id, string text, TriggerType trigger, IEffect effect) =>
        new("magic.rule." + id, text, trigger, [], [], [effect], text, needsOnBattlefield: false);
    internal static TriggeredAbility? Find(string id, string text) => Rules.FirstOrDefault(rule => rule.Id == id && rule.Text == text);
    internal static bool IsInherent(ICardAbility ability) => ability is TriggeredAbility trigger && Rules.Contains(trigger);
    internal static bool ValidWitness(ICardAbility ability, EventController? witness) => ability == CrownHit
        ? witness is { Player.IsValid: true, Object.Value: >= 0 } : ability == InitiativeHit
        ? witness is { Player.IsValid: true, Object.Value: 0 } : witness is null;
}

public sealed partial class MagicRules
{
    private void QueueRoyal(TriggeredAbility ability, PlayerId controller, EventController? witness = null)
    {
        _waitingTriggers.Add(new TriggerEngine.Pending {
            Id = FormattableString.Invariant($"{ability.Trigger}:{CardInstanceId.None}:{_triggers.NextSequence++}"),
            Ability = ability, Reason = ability.Trigger == TriggerType.OnCombatDamageDealt ? $"damage by {witness!.Player}" : "designation",
            Source = CardInstanceId.None, Controller = controller, EventController = witness });
    }

    private void CollectRoyalStep(MatchState state, string phase)
    {
        // CR 805.4a: with shared team turns the step is every active player's; the designation's holder
        // may be any of them.
        foreach (var activeId in state.ActivePlayers)
        {
            var active = state.Player(activeId);
            if (active.HasLost) continue;
            if (phase == nameof(MagicPhase.End) && active.Resources[RoyalDesignations.Monarch] == 1) QueueRoyal(RoyalDesignations.Draw, active.Id);
            if (phase == nameof(MagicPhase.Upkeep) && active.Resources[RoyalDesignations.Initiative] == 1) QueueRoyal(RoyalDesignations.Upkeep, active.Id);
        }
        CollectSpeedStep(state, phase);
    }

    private void ResolveDesignation(EffectContext ctx, TakeDesignationEffect effect)
    {
        var witness = ctx.Resolution.EventController;
        var taker = witness is { Object.IsValid: true } && ctx.State.Cards.TryGet(witness.Object) is { Zone.Kind: ZoneKind.Battlefield } creature
            ? creature.Controller : witness?.Player ?? ctx.Controller;
        if (ctx.State.TryGetPlayer(taker, out var player) && !player.HasLost) SetDesignation(ctx.State, effect.Designation, taker, ctx.Runtime);
    }

    private void SetDesignation(MatchState state, RoyalDesignation designation, PlayerId holder, IEffectRuntime runtime)
    {
        var key = designation == RoyalDesignation.Monarch ? RoyalDesignations.Monarch : RoyalDesignations.Initiative;
        foreach (var player in state.Players)
        {
            var value = player.Id == holder ? 1 : 0;
            var old = player.Resources[key];
            if (value == old) continue;
            player.Resources.Set(key, value);
            runtime.Emit(new ResourceChangedEvent(player.Id, key, old, value));
        }
        // CR 727.5: even the same holder taking the initiative triggers a new venture.
        if (holder.IsValid && designation == RoyalDesignation.Initiative) QueueRoyal(RoyalDesignations.Taken, holder);
    }

    private void DepartRoyalHolder(MatchState state, PlayerId departed, IEffectRuntime runtime)
    {
        var next = state.TryGetPlayer(state.ActivePlayer, out var active) && !active.HasLost ? active.Id
            : NextPlayerAfter(state, state.TurnOrder.Contains(state.ActivePlayer) ? state.ActivePlayer : departed);
        if (state.Player(departed).Resources[RoyalDesignations.Monarch] == 1) SetDesignation(state, RoyalDesignation.Monarch, next, runtime);
        if (state.Player(departed).Resources[RoyalDesignations.Initiative] == 1) SetDesignation(state, RoyalDesignation.Initiative, next, runtime);
    }

    // The creature's own "deals combat damage to a player" sentence, collected where the damage is dealt (CR 510.2, 603.2).
    private void CollectOwnCombatHit(MatchState state, IEffectRuntime runtime, CardInstanceId creature, PlayerId damaged, long dealt)
    {
        if (state.Cards.TryGet(creature) is not { IsFaceDown: false } card || card.Zone.Kind != ZoneKind.Battlefield) return;
        // Hunter's Insight: a marked creature's combat damage draws for the marking player.
        HuntersInsightCombatDraw.DrawFor(state, runtime, creature, dealt);
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCombatDamageDealt, "dealt combat damage to a player",
                     [creature], include: (definition, ability) => OwnCombatDrawRecipe.Supports(definition, ability)
                         || ExactTriggerFallback.SupportsAnyTargetCombatHit(definition, ability)
                         || GitrogTrigger.Supports(definition, ability)
                         || ExactTriggerFallback.SupportsRenown(definition, ability)
                         || ability is { Trigger: TriggerType.OnCombatDamageDealt, Conditions.Count: 0, Targets.Count: > 0 }
                            && TargetedTriggerBody.Supports(definition, ability)).Where(p => p.Source == creature))
        {
            // "target ... that player controls": the damaged player is the event's player (EventPlayer.Uses).
            // "draw that many cards": the combat damage dealt is the event's amount (EventAmount).
            var hit = EventAmount.With(pending, dealt);
            _waitingTriggers.Add(EventPlayer.Uses(hit.Ability) ? hit with { EventController = new EventController(damaged, creature) } : hit);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
        // "Whenever equipped creature deals combat damage to a player, ..." (the Sword cycle): the
        // Equipment/Aura attached to the fighting creature is the trigger's source.
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCombatDamageDealt, "dealt combat damage to a player",
                     [creature], include: (definition, ability) => AttachedCombatDamageTriggers.Supports(definition, ability))
                 .Where(p => AttachedCombatDamageTriggers.IsAttachedTo(state, p.Source, creature)))
        {
            // "that player" bodies (Body and Mind, Feast and Famine) read the damaged player as the event's player.
            _waitingTriggers.Add(EventPlayer.Uses(pending.Ability) ? pending with { EventController = new EventController(damaged, creature) } : pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }

    // "Whenever ~ deals combat damage to a player or planeswalker": the planeswalker half of the same
    // trigger (CR 510.2, 603.2), collected where the damage to the attacked planeswalker is dealt.
    private void CollectOwnCombatHitToPlaneswalker(MatchState state, IEffectRuntime runtime, CardInstanceId creature, PlayerId controller, long dealt)
    {
        if (state.Cards.TryGet(creature) is not { IsFaceDown: false } card || card.Zone.Kind != ZoneKind.Battlefield) return;
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnCombatDamageDealt, "dealt combat damage to a planeswalker",
                     [creature], include: ExactTriggerFallback.SupportsAnyTargetCombatHit).Where(p => p.Source == creature))
        {
            _waitingTriggers.Add(EventAmount.With(pending, dealt));
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }

    private void CollectRoyalHit(MatchState state, CardInstanceId creature, PlayerId controller, PlayerId defender, HashSet<PlayerId>? initiativeBatch)
    {
        var victim = state.Player(defender);
        if (victim.Resources[RoyalDesignations.Monarch] == 1) QueueRoyal(RoyalDesignations.CrownHit, defender, new(controller, creature));
        if (victim.Resources[RoyalDesignations.Initiative] == 1 && (initiativeBatch?.Add(controller) ?? true))
            QueueRoyal(RoyalDesignations.InitiativeHit, defender, new(controller, CardInstanceId.None));
    }

    // CR 608.2h: an event-object trigger uses the last known controller after departure.
    // Clear the live ID so a returned physical card is not mistaken for the same object.
    private void FreezeTriggerEventController(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { } card) return;
        var frozen = new EventController(card.Controller, CardInstanceId.None);
        for (var i = 0; i < _waitingTriggers.Count; ++i)
            if (_waitingTriggers[i] is { EventController: { } actor } pending && actor.Object == id
                // "return that card to the battlefield" (DiedCardMove) names the card in the zone it went to, not the old object.
                // Heirloom Blade's reveal likewise reads the dead host's types from its graveyard card.
                // Death last-known information keeps the departed object to name the damage source and witness.
                && !pending.Ability.Effects.Any(effect => effect is DiedCardMoveEffect or ReturnDiedCreatureWithCounterEffect or HeirloomRevealEffect or CreatureBondDamageEffect)
                && !DeathLki.Uses(pending.Ability))
                _waitingTriggers[i] = pending with { EventController = frozen };
        foreach (var entry in state.Stack)
            if (entry.Resolution.EventController?.Object == id
                && !entry.Resolution.Ability.Effects.Any(effect => effect is DiedCardMoveEffect or ReturnDiedCreatureWithCounterEffect or HeirloomRevealEffect or CreatureBondDamageEffect)
                && !DeathLki.Uses(entry.Resolution.Ability)) entry.Resolution.EventController = frozen;
    }

    private void FinishDamageWithRoyalTriggers(MatchState state, MagicCombatContext combat, IEffectRuntime runtime)
    {
        // CR 510.3a: every ability that triggered on this damage, the royal ones among them (MagicRules.CombatDamageStepTriggers.cs).
        DispatchCombatDamageTriggers(state, runtime);
        // CR 510.3: the active player gets priority in every combat damage step (MagicRules.CombatStepPriority.cs).
        OpenCombatDamagePriority(state, combat, runtime, emit: true);
    }

    private bool ValidateRoyalSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The snapshot contains an invalid player designation or designation trigger.";
        foreach (var key in new[] { RoyalDesignations.Monarch, RoyalDesignations.Initiative })
        {
            var holders = 0;
            foreach (var player in state.Players)
                foreach (var item in player.Resources.Where(kv => string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)))
                    if (item.Key != key || item.Value is < 0 or > 1 || item.Value == 1 && (player.HasLost || ++holders > 1)) return false;
        }
        bool ValidActor(EventController? actor) => actor is null || state.Players.Any(p => p.Id == actor.Player.Value)
            && (!actor.Object.IsValid || state.Cards.Any(c => c.Id == actor.Object.Value && c.Zone.Kind == ZoneKind.Battlefield));
        foreach (var entry in state.Stack)
        {
            if (ParseCardAbility(entry.AbilityJson) is not { } ability || !(RoyalDesignations.IsInherent(ability) || ability.Effects is [TakeDesignationEffect])) continue;
            try
            {
                var data = ResolutionSerializer.DeserializeResolution(entry.ResolutionJson, JsonSerializerOptions.Default);
                if (data is not { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets.Count: 0, ChosenModes.Count: 0 }
                    || !RoyalDesignations.ValidWitness(ability, data.EventController) || !ValidActor(data.EventController)
                    || entry.Kind != StackItemKind.TriggeredAbility || entry.SourceCard != data.Source.Value
                    || (entry.SourceCard == 0) != RoyalDesignations.IsInherent(ability) || data.Controller != entry.Controller
                    || data.Id.Value != entry.Ability || !state.Players.Any(p => p.Id == entry.Controller.Value && !p.HasLost)) return false;
            }
            catch (JsonException) { return false; }
        }
        error = null; return true;
    }

    private bool IsRegisteredRoyalEntry(TriggeredAbility ability) => ability.Effects is [TakeDesignationEffect]
        && ability.Id.EndsWith(":event0", StringComparison.Ordinal) && _pool.Find(ability.Id[..^7]) is { } card
        && RoyalEntryRecipe.Supports(card, ability);
}
