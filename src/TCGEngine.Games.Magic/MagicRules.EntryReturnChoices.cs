// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public const string EntryReturnTargetPrefix = "magic.entry-return-target:";
    public const string EntryReturnTargetPrompt = "Choose a card in your graveyard for this triggered ability.";
    public const string OptionalEntryReturnPrefix = "magic.entry-return-optional:";
    public const string OptionalEntryReturnPrompt = "Return the targeted card to your hand?";
    public const string EntryDestructionTargetPrefix = "magic.entry-destruction-target:";
    public const string EntryDestructionTargetPrompt = "Choose a permanent for this triggered ability.";
    public const string OptionalEntryDestructionPrefix = "magic.entry-destruction-optional:";
    public const string OptionalEntryDestructionPrompt = "Destroy the targeted permanent?";
    public const string EntryBounceTargetPrefix = "magic.entry-bounce-target:";
    public const string EntryBounceTargetPrompt = "Choose a permanent to return to its owner's hand for this triggered ability.";
    public const string OptionalEntryBouncePrefix = "magic.entry-bounce-optional:";
    public const string OptionalEntryBouncePrompt = "Return the targeted permanent to its owner's hand?";
    public const string EntryPlayerLifeTargetPrefix = "magic.entry-player-life-target:";
    public const string EntryPlayerLifeTargetPrompt = "Choose a player to lose 1 life for this triggered ability.";
    public const string EntryGraveyardExileTargetPrefix = "magic.entry-player-graveyard-exile:";
    public const string EntryGraveyardExileTargetPrompt = "Choose a player whose graveyard this triggered ability will exile.";
    public const string EntryOpponentDamageTargetPrefix = "magic.entry-opponent-damage:";
    public const string EntryOpponentDamageTargetPrompt = "Choose an opponent to take 1 damage from this triggered ability.";
    internal static string OptionalEntryReturnKey(AbilityResolution resolution) => OptionalEntryReturnPrefix + resolution.Id.Value;
    private static bool IsEntryReturnTargetQuestion(DecisionRequest request) =>
        TargetedEntryPrograms.Protocols.Any(protocol => request.AbilityId?.StartsWith(protocol.TargetPrefix, StringComparison.Ordinal) == true);
    private static bool IsOptionalEntryReturnQuestion(DecisionRequest request) =>
        TargetedEntryPrograms.Protocols.Any(protocol => protocol.IsOptionalKey(request.AbilityId));

    private static IReadOnlyList<string>? TriggerTargetSourceColors(MatchState state, TriggerEngine.Pending pending,
        IReadOnlyDictionary<string, CounterSourceBinding> bindings) =>
        TargetedEntryPrograms.UsesSourceColors(pending.Ability)
        && bindings.TryGetValue(CounterSourcePendingKey(pending.Id), out var binding) && binding.LastKnown is { } mask
            ? DecodeSourceColorMask(mask)
            // A token that died has ceased to exist (CR 704.5d) before its trigger is put on the stack; the trigger's source is
            // still the token as it last existed (CR 113.7a, 608.2h), whose colors are the ones it was created with.
            : state.Cards.TryGet(pending.Source) is null && PrintedProgram.DefinitionOf(state, pending.Ability) is { } lastKnown
                ? ProtectionColorsForDefinition(lastKnown) : null;

    private CardInstanceId[] EntryTargetCandidates(MatchState state, TriggerEngine.Pending pending,
        IReadOnlyDictionary<string, CounterSourceBinding>? bindings)
    {
        // CR 802.2a: "target ... defending player controls" of an attacking creature's trigger is about the player it attacks.
        using var defending = DefendingPlayer.For(state, pending.Source, pending.EventController?.Object);
        return pending.Ability.Targets[0].GetLegalTargets(state, pending.Controller)
            .Where(id => (id != pending.Source || !EntryCreatureAdjustmentRecipe.ExcludesSource(pending.Ability)
                    && !TargetedTriggerBody.ExcludesSource(pending.Ability.Targets[0]))
                // Mentor: "target attacking creature with lesser power" than the trigger's source.
                && Mentor.AllowsTarget(state, pending.Ability, pending.Source, id)
                // "target ... that player controls": the event's player (CR 603.2: the trigger knows its event).
                && (pending.Ability.Targets[0] is not EntryPermanentTargetSpec { ThatPlayer: true }
                    || pending.EventController is { Player.IsValid: true } witness && state.Cards.TryGet(id)?.Controller == witness.Player)
                // "target creature card from that player's graveyard" (Ink-Eyes): the card's
                // owner is the event's player, recorded at collection.
                && (!pending.Ability.Targets[0].Describe().EndsWith("card in that player's graveyard", StringComparison.Ordinal)
                    || pending.EventController is { Player.IsValid: true } graveWitness && state.Cards.TryGet(id)?.Owner == graveWitness.Player)
                && ValidateTargets(state, pending.Ability.Targets, new[] { id }, Array.Empty<StackItemId>(), pending.Controller).Accepted
                && !HasColorProtectedSpellTarget(state, pending.Source, new[] { id },
                    TriggerTargetSourceColors(state, pending, bindings ?? _counterSources))).ToArray();
    }

    private static DecisionOption[] EntryReturnTargetOptions(MatchState state, IEnumerable<CardInstanceId> targets) => targets
        .Select(id => new DecisionOption("target:" + id.Value,
            state.Cards.Get(id) is { IsFaceDown: true, Zone.Kind: ZoneKind.Battlefield } ? "Face-down creature" : state.Cards.GetDefinition(id).Name, id)).ToArray();
    private static string EntryPlayerTargetKey(PlayerId player) => "player:" + player.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private DecisionOption[] EntryTargetOptions(MatchState state, TriggerEngine.Pending pending,
        IReadOnlyDictionary<string, CounterSourceBinding>? bindings = null) =>
        pending.Ability.Targets is [SchemeTargetSlots slots] ? SchemeTargetOptions(state, pending, slots)
        : OracleInterpreter.IsModalTrigger(pending.Ability) ? ModalTriggerOptions(state, pending, bindings)
        : pending.Ability.Targets is [DividedDamageAmongSpec among] ? DividedAmongTriggerOptions(state, pending, among)
        : pending.Ability.Targets is [UpToTargetsSpec upTo] ? UpToTargetTriggerOptions(state, pending, upTo)
        : pending.Ability.Targets is [StackTargetSpec stack]
            ? stack.GetLegalStackTargets(state, pending.Controller).Select(id => new DecisionOption(
                "stack:" + id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                state.Stack.FirstOrDefault(item => item.Id == id)?.Description ?? "a spell")).ToArray()
        : pending.Ability.Targets is [PlayerTargetSpec spec]
            ? spec.GetLegalPlayerTargets(state, pending.Controller, Teams)
                .Where(player => !PlayerHexproofStatics.HoldsFor(state, player, pending.Controller, Teams) && !PlayerShroudStatics.HoldsFor(state, player))
                .Select(player => new DecisionOption(EntryPlayerTargetKey(player), state.Player(player).DisplayName)).ToArray()
            : pending.Ability.Targets is [DamageTargetSpec damage] && (TargetedEntryPrograms.DamageEntrySource(pending.Ability) is not null
                || pending.Ability is TriggeredAbility generic && TargetedTriggerBody.TargetsPlayersToo(generic))
                ? [.. EntryReturnTargetOptions(state, EntryTargetCandidates(state, pending, bindings)),
                    .. damage.GetLegalPlayerTargets(state, pending.Controller)
                        .Where(player => !PlayerHexproofStatics.HoldsFor(state, player, pending.Controller, Teams) && !PlayerShroudStatics.HoldsFor(state, player))
                        .Select(player => new DecisionOption(EntryPlayerTargetKey(player), state.Player(player).DisplayName))]
            : UpToOneTarget.AllowsNone(pending.Ability.Targets)
                ? [.. EntryReturnTargetOptions(state, EntryTargetCandidates(state, pending, bindings)), new DecisionOption(NoTargetOption, "Choose no target")]
            : EntryReturnTargetOptions(state, EntryTargetCandidates(state, pending, bindings));

    /// <summary>The "up to one target" answer that chooses no target.</summary>
    internal const string NoTargetOption = "target:none";

    // One option per untargeted mode, and per legal target of a targeted mode ("mode:<i>[:target:<id>|:player:<p>]").
    private DecisionOption[] ModalTriggerOptions(MatchState state, TriggerEngine.Pending pending,
        IReadOnlyDictionary<string, CounterSourceBinding>? bindings)
    {
        var modal = (TriggeredAbility)pending.Ability;
        var choice = (ModalTriggerModesEffect)modal.Effects[0];
        var modes = choice.Modes;
        var options = new List<DecisionOption>();
        for (var index = 0; index < modes.Count; index++)
        {
            if (choice.Unchosen && ModalTriggerChosenModes.IsChosen(state, pending.Source, modal.Id, index)) continue;
            var key = "mode:" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var mode = OracleInterpreter.ModalTriggerModeAbility(modal, index);
            if (mode.Targets.Count == 0) { options.Add(new DecisionOption(key, modes[index].Label)); continue; }
            var aimed = pending with { Ability = mode };
            if (mode.Targets is [PlayerTargetSpec players])
                options.AddRange(players.GetLegalPlayerTargets(state, pending.Controller, Teams).Select(player =>
                    new DecisionOption(key + ":" + EntryPlayerTargetKey(player), $"{modes[index].Label} \u2014 {state.Player(player).DisplayName}")));
            else
            {
                // "any target": the players beside the permanents.
                if (mode.Targets is [DamageTargetSpec damage])
                    options.AddRange(damage.GetLegalPlayerTargets(state, pending.Controller)
                        .Where(player => !PlayerHexproofStatics.HoldsFor(state, player, pending.Controller, Teams) && !PlayerShroudStatics.HoldsFor(state, player))
                        .Select(player => new DecisionOption(key + ":" + EntryPlayerTargetKey(player), $"{modes[index].Label} \u2014 {state.Player(player).DisplayName}")));
                options.AddRange(EntryTargetCandidates(state, aimed, bindings).Select(id => new DecisionOption(key + ":target:" + id.Value,
                    $"{modes[index].Label} \u2014 {(state.Cards.Get(id) is { IsFaceDown: true, Zone.Kind: ZoneKind.Battlefield } ? "Face-down creature" : state.Cards.GetDefinition(id).Name)}", id)));
            }
        }
        return [.. options];
    }

    private void PlaceModalTriggerMode(MatchState state, IEffectRuntime runtime, TriggerEngine.Pending pending, DecisionOption chosen)
    {
        var parts = chosen.Id.Split(':');
        var index = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        var mode = OracleInterpreter.ModalTriggerModeAbility((TriggeredAbility)pending.Ability, index);
        var aimed = pending with { Ability = mode };
        _waitingTriggers[_waitingTriggers.IndexOf(pending)] = aimed;
        if (((ModalTriggerModesEffect)pending.Ability.Effects[0]).Unchosen)
            ModalTriggerChosenModes.Record(state, pending.Source, pending.Ability.Id, index);
        if (parts.Length == 2) PlaceEntryTrigger(state, runtime, aimed);
        else if (mode.Targets is [PlayerTargetSpec players])
            PlaceEntryTrigger(state, runtime, aimed, playerTargets:
                [players.GetLegalPlayerTargets(state, pending.Controller, Teams).Single(player => EntryPlayerTargetKey(player) == parts[2] + ":" + parts[3])]);
        else if (mode.Targets is [DamageTargetSpec damage] && parts[2] == "player")
            PlaceEntryTrigger(state, runtime, aimed, playerTargets:
                [damage.GetLegalPlayerTargets(state, pending.Controller).Single(player => EntryPlayerTargetKey(player) == parts[2] + ":" + parts[3])]);
        else PlaceEntryTrigger(state, runtime, aimed, [chosen.Card!.Value]);
    }

    private void CreateEntryReturnTargetDecision(IEffectRuntime runtime, TriggerEngine.Pending pending, DecisionOption[] options)
    {
        var decision = runtime.NewDecisionId();
        _waitingTriggers[_waitingTriggers.IndexOf(pending)] = pending with { TargetDecisionId = decision.Value };
        var protocol = TargetedEntryPrograms.For(pending.Ability)!;
        var (min, max) = EntryTargetSelections(pending.Ability, options.Length);
        runtime.CreateDecision(new DecisionRequest(decision, pending.Controller, DecisionKind.ChooseTarget,
            protocol.TargetPrompt, options, min, max, protocol.TargetPrefix + pending.Id));
    }

    private TriggerEngine.Pending? PendingEntryReturnFor(MatchState state, DecisionRequest request)
    {
        if (!IsEntryReturnTargetQuestion(request) || EntryTriggerControllers(state).FirstOrDefault(PlayerId.None) != request.Player) return null;
        var batch = _waitingTriggers.Where(pending => pending.Controller == request.Player).ToArray();
        if (batch.Length == 0 || batch.Length > 1 && !batch.All(pending => pending.PlacementOrder.HasValue)) return null;
        var first = batch.OrderBy(pending => pending.PlacementOrder ?? 0).First();
        var protocol = TargetedEntryPrograms.For(first.Ability);
        // The question asked for this trigger is bound to it (TargetDecisionId); it was asked because the trigger can be put on
        // the stack, and whether it can does not change when its source ceases to exist (CR 113.7a). Deciding that again from
        // the source refused every answer to the target question of a token's dies trigger once the token was gone. Its
        // targets are checked again below by the same function that listed them (EntryTargetOptions, CR 603.3d).
        return protocol is not null && request.AbilityId == protocol.TargetPrefix + first.Id
            && (first.TargetDecisionId == request.Id.Value
                || first.TargetDecisionId is null && IsSupportedAutomaticTrigger(state, first)) ? first : null;
    }
    private DecisionValidation ValidateEntryReturnTarget(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer); if (!shape.Success) return shape;
        var pending = PendingEntryReturnFor(state, request);
        if (pending is null || request.Kind != DecisionKind.ChooseTarget || request.Prompt != TargetedEntryPrograms.For(pending.Ability)!.TargetPrompt
            || (request.MinSelections, request.MaxSelections) != EntryTargetSelections(pending.Ability, request.Options.Count)
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(EntryTargetOptions(state, pending))
            || pending.Ability.Targets is [SchemeTargetSlots slots] && !SchemeTargetSelectionFits(slots, request, answer))
            return DecisionValidation.Fail("This entry trigger no longer has those target choices.");
        return DecisionValidation.Ok;
    }
    private DecisionValidation ApplyEntryReturnTarget(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateEntryReturnTarget(state, request, answer); if (!validation.Success) return validation;
        var pending = PendingEntryReturnFor(state, request)!;
        if (pending.Ability.Targets is [SchemeTargetSlots slots])
        {
            PlaceSchemeTargetedTrigger(state, runtime, pending, slots, request, answer);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            return DecisionValidation.Ok;
        }
        var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]);
        if (OracleInterpreter.IsModalTrigger(pending.Ability))
            PlaceModalTriggerMode(state, runtime, pending, chosen);
        else if (pending.Ability.Targets is [UpToTargetsSpec])
            PlaceEntryTrigger(state, runtime, pending, ParseTargetSet(chosen.Id));
        else if (pending.Ability.Targets is [StackTargetSpec])
            PlaceEntryTrigger(state, runtime, pending, [], null,
                [new StackItemId(long.Parse(chosen.Id["stack:".Length..], System.Globalization.CultureInfo.InvariantCulture))]);
        else if (pending.Ability.Targets is [DividedDamageAmongSpec])
        {
            var (cards, players) = ParseDivisionKey(chosen.Id);
            PlaceEntryTrigger(state, runtime, pending, cards, players);
        }
        else if (pending.Ability.Targets is [PlayerTargetSpec spec])
        {
            var player = spec.GetLegalPlayerTargets(state, pending.Controller, Teams).Single(id => EntryPlayerTargetKey(id) == chosen.Id);
            PlaceEntryTrigger(state, runtime, pending, playerTargets: [player]);
        }
        else if (chosen.Card is null && pending.Ability.Targets is [DamageTargetSpec damage] && (TargetedEntryPrograms.DamageEntrySource(pending.Ability) is not null
                 || pending.Ability is TriggeredAbility generic && TargetedTriggerBody.TargetsPlayersToo(generic)))
        {
            var player = damage.GetLegalPlayerTargets(state, pending.Controller).Single(id => EntryPlayerTargetKey(id) == chosen.Id);
            PlaceEntryTrigger(state, runtime, pending, playerTargets: [player]);
        }
        else if (chosen.Id == NoTargetOption && UpToOneTarget.AllowsNone(pending.Ability.Targets))
            PlaceEntryTrigger(state, runtime, pending, []);
        else
            PlaceEntryTrigger(state, runtime, pending, [chosen.Card!.Value]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    private void RefreshDepartedEntryTargets(MatchState state, Func<TriggeredAbility, bool> matches)
    {
        foreach (var request in state.PendingDecisions.Where(IsEntryReturnTargetQuestion).ToArray())
        {
            if (PendingEntryReturnFor(state, request) is not { } pending || !matches(pending.Ability)
                || request.Options.SequenceEqual(EntryTargetOptions(state, pending)))
                continue;
            // The ability has not been announced yet. Retire only this menu so placement can offer
            // the live roster with a new ID; a previously announced stack target never changes.
            state.RemovePendingDecision(request.Id);
            _waitingTriggers[_waitingTriggers.IndexOf(pending)] = pending with { TargetDecisionId = null };
        }
    }

    private static StackEntry? OptionalEntryReturnFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        return entry is { Kind: StackItemKind.TriggeredAbility, Countered: false } && entry.Controller == request.Player
            && entry.Resolution.Ability is TriggeredAbility { Effects: [OptionalTargetedEntryEffect effect] } ability
            && TargetedEntryPrograms.IsTargeted(ability) && entry.Resolution.Targets.Count == 1
            && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0
            && (entry.Resolution.SuspendedDecision is null || entry.Resolution.SuspendedDecision == request.Id)
            && request.AbilityId == effect.Protocol.OptionalKey(entry.Resolution) ? entry : null;
    }

    // Both the optional instruction and CR 903.9b are choices by the graveyard's owner. The
    // command-zone option means accepting the instruction and replacing its destination.
    private bool CanReplaceGraveyardTopWithCommandZone(MatchState state, StackEntry entry) =>
        state.Cards.TryGet(entry.Resolution.Targets[0]) is { } target && target.Owner == entry.Controller
        && target.Zone == ZoneId.Of(ZoneKind.Graveyard, entry.Controller) && Commander?.IsDesignatedCommander(target.Id) == true;

    private DecisionValidation ValidateOptionalEntryReturn(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer); if (!shape.Success) return shape;
        var entry = OptionalEntryReturnFor(state, request);
        var effect = entry?.Resolution.Ability.Effects[0] as OptionalTargetedEntryEffect;
        if (effect is null || request.Kind != DecisionKind.ChooseOne || request.Prompt != effect.Protocol.OptionalPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(effect is OptionalGraveyardLibraryTopEffect top
                ? top.Options(CanReplaceGraveyardTopWithCommandZone(state, entry!)) : effect.Protocol.OptionalOptions()))
            return DecisionValidation.Fail("This optional effect is not bound to its resolving trigger.");
        if (effect is OptionalGraveyardLibraryTopEffect && (!AuraTargetsHoldTheirIncarnation(entry!.Resolution)
            || !ValidateTargets(state, entry.Resolution.Ability.Targets, entry.Resolution.Targets, [], entry.Controller).Accepted))
            return DecisionValidation.Fail("The saved graveyard target no longer matches the resolving trigger.");
        if (TargetedEntryPrograms.HasColorBoundOptionalCreatureChoice(entry!.Resolution.Ability) && (entry.Resolution.SuspendedDecision != request.Id
            || !AuraTargetsHoldTheirIncarnation(entry.Resolution) || !SourceProtectionPermitsResolution(state, entry.Resolution)
            || !ValidateTargets(state, entry.Resolution.Ability.Targets, entry.Resolution.Targets, [], entry.Controller).Accepted))
            return DecisionValidation.Fail(effect is OptionalCreatureTapEffect
                ? "The saved creature no longer matches the resolving tap trigger."
                : "The saved creature no longer matches the resolving return trigger.");
        return DecisionValidation.Ok;
    }
    private DecisionValidation ApplyOptionalEntryReturn(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateOptionalEntryReturn(state, request, answer); if (!validation.Success) return validation;
        var entry = OptionalEntryReturnFor(state, request)!;
        state.RemovePendingDecision(request.Id); state.PopStack();
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        if (answer.SelectedOptionIds[0] == OptionalGraveyardLibraryTopEffect.CommanderOption)
            runtime.MoveCard(entry.Resolution.Targets[0], ZoneId.Of(ZoneKind.CommandZone, request.Player));
        else if (answer.SelectedOptionIds[0] == "yes")
            EffectExecutor.Execute(((OptionalTargetedEntryEffect)entry.Resolution.Ability.Effects[0]).AcceptedEffect, context);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
