// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may choose new targets for the copy/copies." (CR 707.10c), asked once for every copy of a spell or ability a resolution
/// puts on the stack (Fork, Twincast, Storm, Replicate, cast-trigger copies, Strionic Resonator, Rings of Brighthearth, ...).
/// The copies are on the stack while their controller answers, and nobody has priority. A batch of several askable copies
/// first gets one question ("keep the targets" or "choose new targets"); only "choose new targets" walks copy by copy and
/// target by target, each question again with "keep". A copy without targets, or whose targets have no legal alternative,
/// asks nothing. Kept targets may be illegal; every changed target is one of the targets legal for the copy now, judged for
/// its controller. Modes, X and divided amounts stay as copied (CR 707.10).
/// </summary>
internal static class CopyTargets
{
    internal const string Prefix = "magic.copy-targets:";
    internal const string BatchPrompt = "Keep the targets of the copies, or choose new targets?";
    internal const string KeepAll = "keep-all";
    internal const string KeepAllLabel = "Keep the targets";
    internal const string ChooseNew = "choose-new";
    internal const string ChooseNewLabel = "Choose new targets";
    internal const string CopyPrompt = "Choose a new target for the copy, or keep the current one.";
    internal const string KeepLabel = "Keep the current target";

    internal static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string BatchKey(IEnumerable<StackItemId> copies) => Prefix + "all:" + Ids(copies);

    internal static string CopyKey(int slot, IEnumerable<StackItemId> copies) =>
        Prefix + "one:" + slot.ToString(CultureInfo.InvariantCulture) + ":" + Ids(copies);

    private static string Ids(IEnumerable<StackItemId> copies) =>
        string.Join(",", copies.Select(copy => copy.Value.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Reads a question key: batch (slot null) or one copy's target slot, and the copies it names (the asked copy first).</summary>
    internal static bool TryParse(string? key, out int? slot, out StackItemId[] copies)
    {
        slot = null;
        copies = [];
        if (key is null || !key.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var parts = key[Prefix.Length..].Split(':');
        string list;
        if (parts is ["all", var all]) list = all;
        else if (parts is ["one", var index, var rest] && int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var value))
        {
            slot = value;
            list = rest;
        }
        else return false;
        var ids = new List<StackItemId>();
        foreach (var id in list.Split(','))
        {
            if (!long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0) return false;
            ids.Add(new StackItemId(number));
        }
        copies = [.. ids];
        return copies.Length > 0 && copies.Distinct().Count() == copies.Length;
    }

    internal enum Channel { Card, Player, Stack }

    /// <param name="Index">Position inside the copy's list of this channel (cards, players or stack items).</param>
    /// <param name="Word">Position of the spec ("target" word) the slot belongs to.</param>
    internal readonly record struct Slot(Channel Channel, int Index, ITargetSpec Spec, int Word = 0);

    /// <summary>The marker a copy carries in its own resolution while its controller still has to be asked (saved with the stack).</summary>
    internal static string WaitMarker(AbilityResolution resolution) => Prefix + "wait:" + resolution.Id.Value.ToString(CultureInfo.InvariantCulture);

    internal static string DoneMarker(AbilityResolution resolution) => Prefix + "done:" + resolution.Id.Value.ToString(CultureInfo.InvariantCulture);

    internal static bool IsWaiting(StackEntry entry) =>
        entry.Resolution.ChosenModes.Contains(WaitMarker(entry.Resolution)) && !entry.Resolution.ChosenModes.Contains(DoneMarker(entry.Resolution));

    /// <summary>
    /// The copy's target slots this question can change, found the way a cast walks its specs (one channel per spec: a card, a
    /// player or a stack item per target, "N target" and "up to N" words several cards). A spec that divides something among its
    /// targets, or whose targets must share a property, keeps its targets (the permitted choice) and is logged.
    /// </summary>
    internal static Slot[] Slots(StackEntry copy)
    {
        var resolution = copy.Resolution;
        var specs = resolution.Ability.Targets;
        var cards = resolution.Targets.Count;
        var players = resolution.PlayerTargets.Count;
        var stack = resolution.StackTargets.Count;
        if (cards + players + stack == 0 || specs.Count == 0) return [];
        if (cards + players + stack == 1 && specs is [var only])
            return [new(cards == 1 ? Channel.Card : players == 1 ? Channel.Player : Channel.Stack, 0, only)];
        var slots = new List<Slot>();
        int card = 0, player = 0, item = 0;
        for (var word = 0; word < specs.Count; word++)
        {
            var spec = specs[word];
            switch (spec)
            {
                case UpToTargetsSpec upTo:
                    var laterMin = specs.Skip(word + 1).Sum(s => s switch { TargetSpec t => t.Count, UpToTargetsSpec u => u.Min, _ => 0 });
                    for (var take = Math.Clamp(cards - card - laterMin, 0, upTo.Max); take > 0; take--) slots.Add(new(Channel.Card, card++, spec, word));
                    break;
                case TargetSpec many:
                    for (var n = 0; n < many.Count; n++) slots.Add(new(Channel.Card, card++, spec, word));
                    break;
                case PlayerTargetSpec:
                    slots.Add(new(Channel.Player, player++, spec, word));
                    break;
                case StackTargetSpec:
                    slots.Add(new(Channel.Stack, item++, spec, word));
                    break;
                case DamageTargetSpec when players == 1:
                    slots.Add(new(Channel.Player, player++, spec, word));
                    break;
                case ISpellOrPermanentTarget:
                    // Spell or permanent: the channel that still has an unread target (both left: not told apart).
                    if (item < stack && card < cards) return [];
                    slots.Add(item < stack ? new(Channel.Stack, item++, spec, word) : new(Channel.Card, card++, spec, word));
                    break;
                case DamageTargetSpec or ArtifactCreatureOrLandTargetSpec or BattlefieldLandTargetSpec or MultiTargetSpec:
                case EntryPermanentTargetSpec { SameControllerAsFirst: false }:
                    slots.Add(new(Channel.Card, card++, spec, word));
                    break;
                default:
                    return [];
            }
        }
        return card == cards && player == players && item == stack && slots.All(slot => slot.Index >= 0) ? [.. slots] : [];
    }

    /// <summary>One "N target" word (a group spec, or a spec of several targets) names different objects (CR 115.3); two words may share one.</summary>
    private static bool OneWord(Slot slot) => slot.Spec is TargetSpec { Count: > 1 } or UpToTargetsSpec || MultiTargetGroup.IsGroup(slot.Spec);

    /// <summary>"Keep" first, then every other target legal for the slot now; empty when nothing else is legal (nothing to ask).</summary>
    internal static DecisionOption[] Options(MatchState state, StackEntry copy, int slotIndex, Func<CardInstanceId, bool>? canTarget = null)
    {
        var slots = Slots(copy);
        if (slotIndex < 0 || slotIndex >= slots.Length) return [];
        var slot = slots[slotIndex];
        var resolution = copy.Resolution;
        var chooser = copy.Controller;
        var key = copy.Id.Value.ToString(CultureInfo.InvariantCulture);
        var options = new List<DecisionOption>();
        // Only the targets of the same "target" word must differ from each other (CR 115.3); another word may name the same object.
        var others = OneWord(slot)
            ? slots.Where(other => other.Channel == Channel.Card && other.Word == slot.Word && other.Index != slot.Index)
                .Select(other => resolution.Targets[other.Index]).ToHashSet()
            : [];
        void Cards(IEnumerable<CardInstanceId> legal, CardInstanceId? current)
        {
            foreach (var other in legal.Where(id => id != current && !others.Contains(id) && (canTarget?.Invoke(id) ?? true)).Distinct().OrderBy(id => id.Value))
                options.Add(new DecisionOption($"retarget:{key}:card:{other.Value}", MagicCardNames.Name(state, state.Cards.Get(other)), other));
        }
        void Players(IEnumerable<PlayerId> legal, PlayerId? current)
        {
            foreach (var other in legal.Where(id => id != current && !PlayerProtection.FromEverything(state, id)).Distinct().OrderBy(id => id.Value))
                options.Add(new DecisionOption($"retarget:{key}:player:{other.Value}", other.ToString(), Amount: other.Value));
        }
        switch (slot.Channel)
        {
            case Channel.Card:
                var card = resolution.Targets[slot.Index];
                options.Add(new DecisionOption(DecisionOptions.Decline, KeepLabel, card));
                Cards(slot.Spec.GetLegalTargets(state, chooser), card);
                // An "any target" spell aimed at a permanent may be aimed at a player instead (CR 115.7d).
                if (slots.Length == 1 && slot.Spec is DamageTargetSpec damage) Players(damage.GetLegalPlayerTargets(state, chooser), null);
                break;
            case Channel.Player:
                var player = resolution.PlayerTargets[slot.Index];
                options.Add(new DecisionOption(DecisionOptions.Decline, KeepLabel, Amount: player.Value));
                if (slot.Spec is PlayerTargetSpec playerSpec) Players(playerSpec.GetLegalPlayerTargets(state, chooser), player);
                else if (slot.Spec is DamageTargetSpec damageSpec)
                {
                    Players(damageSpec.GetLegalPlayerTargets(state, chooser), player);
                    if (slots.Length == 1) Cards(slot.Spec.GetLegalTargets(state, chooser), null);
                }
                break;
            case Channel.Stack:
                var item = resolution.StackTargets[slot.Index];
                options.Add(new DecisionOption(DecisionOptions.Decline, KeepLabel));
                if (slot.Spec is StackTargetSpec or ISpellOrPermanentTarget)
                    // A spell or ability cannot target itself (CR 115.5).
                    foreach (var other in (slot.Spec is StackTargetSpec items ? items.GetLegalStackTargets(state, chooser)
                                 : ((ISpellOrPermanentTarget)slot.Spec).GetLegalStackTargets(state, chooser)).Where(id => id != item && id != copy.Id).Distinct())
                        if (state.Stack.FirstOrDefault(entry => entry.Id == other) is { } target)
                            options.Add(new DecisionOption($"retarget:{key}:stack:{other.Value}", target.Description));
                break;
        }
        return options.Count > 1 ? [.. options] : [];
    }

    /// <summary>The first slot at or after <paramref name="from"/> with something to ask, or -1.</summary>
    internal static int NextAskable(MatchState state, StackEntry copy, int from, Func<CardInstanceId, bool>? canTarget = null)
    {
        var slots = Slots(copy);
        for (var index = Math.Max(0, from); index < slots.Length; index++)
            if (Options(state, copy, index, canTarget).Length > 0) return index;
        return -1;
    }

    internal static bool Apply(StackEntry copy, int slotIndex, string selected)
    {
        var slots = Slots(copy);
        var parts = selected.Split(':');
        if (slotIndex < 0 || slotIndex >= slots.Length || parts is not ["retarget", var item, var channel, var value]
            || item != copy.Id.Value.ToString(CultureInfo.InvariantCulture)
            || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return false;
        var slot = slots[slotIndex];
        var resolution = copy.Resolution;
        return (slot.Channel, channel) switch
        {
            (Channel.Card, "card") => resolution.Retarget(slot.Index, [new CardInstanceId(id)]),
            (Channel.Card, "player") => resolution.RetargetToPlayer(new PlayerId((int)id)),
            (Channel.Player, "player") => resolution.RetargetPlayer(slot.Index, new PlayerId((int)id)),
            (Channel.Player, "card") => resolution.RetargetToCard(new CardInstanceId(id)),
            (Channel.Stack, "stack") => resolution.RetargetStack(slot.Index, [new StackItemId(id)]),
            _ => false,
        };
    }
}

public sealed partial class MagicRules
{
    // A copy whose controller may still choose new targets carries a marker in its own resolution (CopyTargets.WaitMarker), so the
    // wait is part of the saved stack: a snapshot between the copy and its question keeps the choice. The question comes before
    // anybody gets priority (PlacePendingTriggers), after the resolution that made the copy has finished, even when that
    // resolution asked something else first.
    private static void AwaitNewTargets(StackEntry copy) => copy.Resolution.AnnounceChosenMode(CopyTargets.WaitMarker(copy.Resolution));

    private static void CopyTargetsAsked(StackEntry copy) => copy.Resolution.AnnounceChosenMode(CopyTargets.DoneMarker(copy.Resolution));

    private Func<CardInstanceId, bool> CopyTargetFilter(MatchState state, StackEntry copy) =>
        id => CanTargetByShroudAndHexproof(state, copy.Controller, id, Teams);

    /// <summary>Asks the first open copy-target question, if the last resolution left copies with something to choose.</summary>
    private bool OfferCopyTargets(MatchState state, IEffectRuntime runtime)
    {
        if (state.PendingDecisions.Count != 0 || state.Stack.All(entry => !CopyTargets.IsWaiting(entry))) return false;
        var waiting = state.Stack.Where(entry => !entry.Countered && CopyTargets.IsWaiting(entry)).ToList();
        while (waiting.Count > 0)
        {
            var controller = waiting[0].Controller;
            var batch = waiting.Where(entry => entry.Controller == controller).ToList();
            waiting.RemoveAll(entry => entry.Controller == controller);
            foreach (var entry in batch) CopyTargetsAsked(entry);
            if (!state.TryGetPlayer(controller, out var asked) || asked.HasLost) continue;
            foreach (var kept in batch.Where(entry => CopyTargets.Slots(entry).Length == 0
                         && entry.Resolution.Targets.Count + entry.Resolution.PlayerTargets.Count + entry.Resolution.StackTargets.Count > 1))
                runtime.Log($"{kept.Description} keeps its targets.");
            var askable = batch.Where(entry => CopyTargets.NextAskable(state, entry, 0, CopyTargetFilter(state, entry)) >= 0).ToList();
            if (askable.Count == 0) continue;
            if (askable.Count == 1) AskCopyTarget(state, runtime, askable[0], CopyTargets.NextAskable(state, askable[0], 0, CopyTargetFilter(state, askable[0])), []);
            else
                runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), controller, DecisionKind.ChooseOne, CopyTargets.BatchPrompt,
                    [new DecisionOption(CopyTargets.KeepAll, CopyTargets.KeepAllLabel), new DecisionOption(CopyTargets.ChooseNew, CopyTargets.ChooseNewLabel)],
                    1, 1, CopyTargets.BatchKey(askable.Select(entry => entry.Id))));
            return true;
        }
        return false;
    }

    private void AskCopyTarget(MatchState state, IEffectRuntime runtime, StackEntry copy, int slot, IEnumerable<StackItemId> queued) =>
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), copy.Controller, DecisionKind.ChooseOne, CopyTargets.CopyPrompt,
            CopyTargets.Options(state, copy, slot, CopyTargetFilter(state, copy)), 1, 1, CopyTargets.CopyKey(slot, [copy.Id, .. queued])));

    // Asks the next copy (from the queue, in order) with something to choose; false when none is left.
    private bool AskNextCopyTarget(MatchState state, IEffectRuntime runtime, IReadOnlyList<StackItemId> queue)
    {
        for (var index = 0; index < queue.Count; index++)
        {
            if (state.Stack.FirstOrDefault(entry => entry.Id == queue[index]) is not { Countered: false } copy) continue;
            var slot = CopyTargets.NextAskable(state, copy, 0, CopyTargetFilter(state, copy));
            if (slot < 0) continue;
            AskCopyTarget(state, runtime, copy, slot, queue.Skip(index + 1));
            return true;
        }
        return false;
    }

    private DecisionValidation ApplyCopyTargets(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That choice of new targets is no longer available.";
        if (!CopyTargets.TryParse(request.AbilityId, out var slot, out var copies) || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != (slot is null ? CopyTargets.BatchPrompt : CopyTargets.CopyPrompt))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var selected = answer.SelectedOptionIds[0];
        if (slot is null)
        {
            if (selected is not (CopyTargets.KeepAll or CopyTargets.ChooseNew)) return DecisionValidation.Fail(unavailable);
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            if (selected == CopyTargets.KeepAll || !AskNextCopyTarget(state, runtime, copies))
                runtime.Log($"{request.Player} keeps the targets of the copies.");
            return DecisionValidation.Ok;
        }
        if (state.Stack.FirstOrDefault(entry => entry.Id == copies[0]) is not { Countered: false } copy || copy.Controller != request.Player)
            return DecisionValidation.Fail(unavailable);
        // A changed target must be legal for the copy now (CR 707.10c); keeping is always allowed.
        if (selected != DecisionOptions.Decline
            && !CopyTargets.Options(state, copy, slot.Value, CopyTargetFilter(state, copy)).Any(option => option.Id == selected))
            return DecisionValidation.Fail("That target is not legal for the copy.");
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (selected != DecisionOptions.Decline && CopyTargets.Apply(copy, slot.Value, selected))
            runtime.Log($"The target of '{copy.Description}' changed.");
        var next = CopyTargets.NextAskable(state, copy, slot.Value + 1, CopyTargetFilter(state, copy));
        if (next >= 0) AskCopyTarget(state, runtime, copy, next, copies.Skip(1));
        else AskNextCopyTarget(state, runtime, copies[1..]);
        return DecisionValidation.Ok;
    }

    private void RetireDepartedCopyTargets(MatchState state)
    {
        foreach (var question in state.PendingDecisions.Where(request => CopyTargets.IsChoice(request)
                     && (!state.TryGetPlayer(request.Player, out var player) || player.HasLost)).ToArray())
            state.RemovePendingDecision(question.Id);
        foreach (var copy in state.Stack.Where(CopyTargets.IsWaiting).Where(copy => !state.TryGetPlayer(copy.Controller, out var controller) || controller.HasLost))
            CopyTargetsAsked(copy);
    }

    // A saved copy-target question names copies on the stack controlled by the player it asks.
    private static bool TryValidateCopyTargetSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid choice of new targets for a copy.";
        foreach (var decision in state.PendingDecisions.Where(decision => decision.AbilityId?.StartsWith(CopyTargets.Prefix, StringComparison.Ordinal) == true))
        {
            if (!CopyTargets.TryParse(decision.AbilityId, out var slot, out var copies)
                || decision.Kind != nameof(DecisionKind.ChooseOne) || decision.MinSelections != 1 || decision.MaxSelections != 1
                || decision.RequiresOrdering || decision.MoveToZone is not null || decision.TapOnArrival
                || decision.Prompt != (slot is null ? CopyTargets.BatchPrompt : CopyTargets.CopyPrompt)
                || state.PendingDecisions.Count != 1
                || copies.Any(id => state.Stack.FirstOrDefault(entry => entry.Id == id.Value) is not { } entry
                    || entry.Controller != decision.Player
                    || !(entry.Kind == StackItemKind.Spell && entry.SourceCard == 0 || entry.Description.StartsWith("Copy of ", StringComparison.Ordinal))))
                return false;
        }
        error = null;
        return true;
    }
}
