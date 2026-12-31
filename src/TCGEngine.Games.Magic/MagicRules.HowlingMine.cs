// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private static bool IsHowlingMineDraw(StackEntry entry) => entry is { Kind: StackItemKind.TriggeredAbility, Countered: false }
        && HowlingMineRecipe.IsTrigger(entry.Resolution.Ability);

    private void ResolveHowlingMineDraw(EffectContext context, StackEntry entry)
    {
        if (!_counterSources.TryGetValue(CounterSourceStackKey(entry.Resolution.Id), out var binding)
            || binding.Source != entry.SourceCard.Value)
            throw new InvalidOperationException("The Howling Mine trigger has no captured source.");
        var live = context.State.Cards.TryGet(entry.SourceCard);
        var samePermanent = live?.Zone == ZoneId.Battlefield && IncarnationOf(entry.SourceCard) == binding.Incarnation;
        // CR 603.4 / 608.2h: check the original permanent; only use its last known state if it left.
        var tapped = samePermanent ? live!.IsTapped : binding.LastKnown switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidOperationException("The departed Howling Mine has no last-known tap state."),
        };
        if (tapped)
        {
            context.Log("The intervening-if condition is no longer true; the ability does not resolve.");
            return;
        }
        ContinueCommanderFixedDraws(context, entry, 1, physicalSourceOwner: null);
    }

    private bool ValidateHowlingMineBinding(MatchSnapshot.SnapshotState state, CardDefinition definition, CounterSourceBinding binding,
        EventController? witness, long? suspended, MatchSnapshot.SnapshotStackEntry? stack, TriggeredAbility ability,
        MatchSnapshot.SnapshotCard? physical)
    {
        if (!HowlingMineRecipe.Accept(_pool, definition)
            || !EachPlayerUpkeep.HasUpkeepPlayer(witness) || !IsSavedActivePlayer(state, witness!.Player.Value)
            || !state.Players.Any(player => player.Id == witness.Player.Value)
            || state.Phase != nameof(MagicPhase.Draw) || state.SkipFirstDraw && state.TurnNumber == 1
            || binding.Source >= state.NextCardId || !SavedTriggerSourcePlacementMatches(state, binding.Source)
            || binding.CastStack is not null || binding.DamageSource is not null || binding.TeamBoost is not null
            || binding.MineDecision != suspended || binding.LastKnown is not (null or 0 or 1)
            || binding.Incarnation > state.ModuleCounters.GetValueOrDefault(AuraIncarnationSequenceCounter)
            || stack is not null && state.PendingPayments.Any(payment => payment.ResolutionId == stack.Ability)) return false;
        var controller = stack?.Controller;
        if (physical is not null && (!state.Players.Any(player => player.Id == physical.Owner.Value && !player.HasLost)
            || controller is { } seat && state.ModuleCounters.ContainsKey(FixedEntryManaSourceKey(binding.Source, definition.Id, seat))))
            return false;
        var current = state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(new CardInstanceId(binding.Source)));
        var same = physical?.Zone == ZoneId.Battlefield && current == binding.Incarnation;
        if (same ? binding.LastKnown is not null : binding.LastKnown is null || physical is not null && current <= binding.Incarnation)
            return false;
        if (suspended is not { } id)
            return stack is null || !state.PendingDecisions.Any(q => q.AbilityId?.StartsWith(
                FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{stack.Ability}:"), StringComparison.Ordinal) == true);
        if (Commander is null || stack is null || stack.Countered || !ReferenceEquals(stack, state.Stack.LastOrDefault())
            || id <= 0 || id >= state.NextDecisionId || state.PendingDecisions is not [var saved] || saved.Id != id
            || saved.Kind != nameof(DecisionKind.YesNo) || !state.Players.Any(player => player.Id == saved.Player.Value && !player.HasLost)
            || state.PendingPayments.Count != 0 || !same && binding.LastKnown != 0) return false;
        var survivors = state.Players.Where(player => !player.HasLost).Select(player => new PlayerId(player.Id)).ToArray();
        if (MatchResolver.Resolve(state.Players.Count, survivors, Seating, Teams).Concluded) return false;
        var options = JsonSerializer.Deserialize<DecisionOption[]>(saved.OptionsJson);
        if (options is null) return false;
        var resolution = new AbilityResolution(new AbilityInstanceId(stack.Ability), ability, new CardInstanceId(binding.Source),
            stack.Controller, []) { EventController = witness };
        resolution.SuspendForDecision(new DecisionId(id));
        var entry = new StackEntry(new StackItemId(stack.Id), resolution.Source, resolution.Id, stack.Description,
            stack.Controller, resolution, stack.Kind);
        var question = new DecisionRequest(new DecisionId(id), saved.Player, DecisionKind.YesNo, saved.Prompt, options,
            saved.MinSelections, saved.MaxSelections, saved.AbilityId)
            { MoveToZone = saved.MoveToZone, RequiresOrdering = saved.RequiresOrdering, TapOnArrival = saved.TapOnArrival };
        return ValidOptionalTriggerDrawQuestionShape(question, CommanderHandReplacementPrompt)
            && TryReadCommanderDrawReplacement(entry, question, out var card, out var move, out _, out _, out _)
            && options.SequenceEqual(CommanderDrawReplacementOptions(card))
            && HasSavedCommanderDrawLibraryObject(state, question.Player, card, move)
            && SavedTriggerSourcePlacementMatches(state, card.Value);
    }
}
