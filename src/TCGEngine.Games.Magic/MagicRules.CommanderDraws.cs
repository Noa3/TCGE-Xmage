// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderDrawReplacementPrefix = "magic.commander.draw-replacement:";

    private static bool IsCommanderDrawReplacement(DecisionRequest request) =>
        request.AbilityId?.StartsWith(CommanderDrawReplacementPrefix, StringComparison.Ordinal) == true;

    private static bool IsCommanderFixedDrawProgram(ICardAbility ability) =>
        ability.Targets.Count == 0 && ability.Effects is [DrawCardsEffect { Count: 2 or 3 or 4, Who: null }];

    private static bool IsCommanderDrawTokenProgram(ICardAbility ability) =>
        AdditionalSacrificeDrawRecipe.IsDrawMapProgram(ability) || AdditionalDiscardTreasureRecipe.IsDrawTreasureProgram(ability)
        || ability.Targets.Count == 0
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }, CreateTokenEffect treasure]
        && TreasureSpellRecipe.IsSingleTreasureEffect(treasure);

    private static bool IsCommanderDrawLifeProgram(ICardAbility ability) =>
        ability.Targets.Count == 0
        && (ability.Effects is [DrawCardsEffect { Count: 2 or 3, Who: null } draw, ChangeLifeEffect { Who: null } life]
            && life.Amount == -draw.Count
            || ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 4 }, Who: null },
                ChangeLifeEffect { Who: null, Value: ScaledValue { Factor: -1, Base: HalfControllerLifeRoundedUp } }]
            || ScryTwoRequest.IsDrawTwoLifeLossProgram(ability) || ArtifactEntryGraveyardDrawRecipe.HasLifeTail(ability));

    private static bool IsCommanderTargetDrawProgram(ICardAbility ability) =>
        ability.Targets is [PlayerTargetSpec]
        && (ability.Effects is [DrawTargetPlayerEffect { Count: 2 or 4 }]
            or [DrawTargetPlayerEffect { Count: 2 }, LoseLifeTargetPlayerEffect { Amount: 2 }]);

    private static bool IsCommanderLifeBeforeDrawProgram(ICardAbility ability) =>
        ability.Targets is [PlayerTargetSpec]
        && (ability.Effects is
            [GainLifeTargetPlayerEffect { Value: StaticValue { Value: 4 } }, DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }]
            or [GainLifeTargetPlayerEffect { Value: StaticValue { Value: 7 } }, DrawTargetPlayerEffect { Count: 2 }]);

    private static bool IsTargetedGraveyardExileDraw(ICardAbility? ability) =>
        ScrabblingClawsRecipe.IsExileDraw(ability) || PhyrexianFurnaceRecipe.IsExileDraw(ability);

    private static bool IsCommanderGraveyardExileDraw(ICardAbility ability) =>
        RelicOfProgenitusRecipe.IsSweep(ability) || LanternOfTheLostRecipe.IsSweep(ability) || IsTargetedGraveyardExileDraw(ability);

    private static int CommanderSequentialDrawCount(ICardAbility ability) => ability.Effects[0] switch
    {
        DrawTargetPlayerEffect draw => draw.Count,
        ScryTwoEffect => ((DrawCardsEffect)ability.Effects[1]).Count,
        GainLifeTargetPlayerEffect when ability.Effects[1] is DrawTargetPlayerEffect draw => draw.Count,
        GainLifeTargetPlayerEffect => ((DrawCardsEffect)ability.Effects[1]).Count,
        CastingSacrificeManaValueLifeEffect => ((DrawCardsEffect)ability.Effects[1]).Count,
        ChangeLifeEffect when VampiricRitesRecipe.IsActivation(ability) || ScrySacrificeArtifactRecipe.IsCandyActivation(ability) => 1,
        RegenerateTargetEffect when SpellRestrictionRecipe.IsDarkDabblingProgram(ability) => 1,
        SpellbombDrawPaymentEffect => 1,
        ExileAllGraveyardsEffect or ExileEffect when IsCommanderGraveyardExileDraw(ability) => 1,
        _ => ((DrawCardsEffect)ability.Effects[0]).Count,
    };

    private static bool IsTargetedActivatedDrawDiscardProgram(ICardAbility? ability) =>
        TargetTapDrawDiscardRecipe.IsProgram(ability) || ThresholdLandRecipe.IsTargetedDrawDiscardProgram(ability);

    private static bool CommanderDrawsForPlayerTarget(ICardAbility ability) =>
        IsCommanderTargetDrawProgram(ability) || BraingeyserRecipe.IsProgram(ability)
        || IsCommanderLifeBeforeDrawProgram(ability) && ability.Effects[1] is DrawTargetPlayerEffect
        || IsTargetedActivatedDrawDiscardProgram(ability);

    private static PlayerId CommanderDrawRecipient(StackEntry entry) =>
        IsHowlingMineDraw(entry) ? entry.Resolution.EventController!.Player
        : CommanderDrawsForPlayerTarget(entry.Resolution.Ability) ? entry.Resolution.PlayerTargets[0] : entry.Controller;

    private static void ExecuteCommanderDrawAttempt(EffectContext context, StackEntry entry)
    {
        IEffect draw = CommanderDrawsForPlayerTarget(entry.Resolution.Ability)
            ? new DrawTargetPlayerEffect(1) : IsHowlingMineDraw(entry) ? entry.Resolution.Ability.Effects[0] : new DrawCardsEffect(1);
        EffectExecutor.Execute(draw, context);
    }

    private static bool IsCommanderDrawDiscardProgram(ICardAbility ability) =>
        ability.Targets.Count == 0
        && ability.Effects is [DrawCardsEffect { Who: null } draw, DiscardEffect { Whom: null } discard]
        && ((draw.Count, discard.Count) is (2, 1) or (2, 2) or (3, 1) or (4, 2)
            || IsCommanderActivatedDrawDiscardProgram(ability) || EntryLootRecipe.Source(ability) is not null)
        || IsTargetedActivatedDrawDiscardProgram(ability);

    private static bool IsCommanderSequentialDrawProgram(StackEntry entry) =>
        !entry.Countered && BraingeyserRecipe.TryGetDrawCount(entry, out _)
        || IsOptionalTriggerDraw(entry) || IsHowlingMineDraw(entry) || IsCommanderCountedEntryDrawProgram(entry) || IsCommanderSpellbombDrawProgram(entry) || !entry.Countered && (entry.Kind == StackItemKind.Spell
            || entry.Kind == StackItemKind.ActivatedAbility && IsCommanderIndependentActivatedDrawProgram(entry.Resolution.Ability))
        && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.Targets.Count == (IsTargetedGraveyardExileDraw(entry.Resolution.Ability)
            || SpellRestrictionRecipe.IsDarkDabblingProgram(entry.Resolution.Ability) ? 1 : 0)
        && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.ChosenModes.Count == 0
        && (entry.Resolution.PlayerTargets.Count == 0
            && (IsCommanderFixedDrawProgram(entry.Resolution.Ability) || IsCommanderDrawLifeProgram(entry.Resolution.Ability)
                || IsCommanderDrawTokenProgram(entry.Resolution.Ability)
                || SpellRestrictionRecipe.IsDarkDabblingProgram(entry.Resolution.Ability)
                || SacrificeManaValueDrawRecipe.IsProgram(entry.Resolution.Ability)
                || entry.Kind == StackItemKind.ActivatedAbility && IsCommanderActivatedFixedDrawProgram(entry.Resolution.Ability)
                || entry.Kind == StackItemKind.ActivatedAbility && VampiricRitesRecipe.IsActivation(entry.Resolution.Ability)
                || entry.Kind == StackItemKind.ActivatedAbility && ScrySacrificeArtifactRecipe.IsCandyActivation(entry.Resolution.Ability)
                || entry.Kind == StackItemKind.ActivatedAbility && IsCommanderGraveyardExileDraw(entry.Resolution.Ability)
                || IsCommanderDrawDiscardProgram(entry.Resolution.Ability) || HandLibraryTopRequest.IsProgram(entry.Resolution.Ability))
            || entry.Resolution.PlayerTargets.Count == 1
                && (IsCommanderTargetDrawProgram(entry.Resolution.Ability) || IsCommanderLifeBeforeDrawProgram(entry.Resolution.Ability)
                    || IsTargetedActivatedDrawDiscardProgram(entry.Resolution.Ability)));

    // Single-draw tails resume at effect 1 without replaying their completed prefix.
    private static bool IsCommanderDrawReplacementProgram(StackEntry entry) =>
        IsCommanderHandReplacementProgram(entry)
            && entry.Resolution.Ability.Effects is [ReturnToHandEffect, DrawCardsEffect { Count: 1, Who: null }]
        || entry is { Kind: StackItemKind.Spell, Countered: false }
            && (AdditionalSacrificeDamageRecipe.IsPowerDrawProgram(entry.Resolution.Ability) || IsRemand(entry.Resolution.Ability))
            && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
            && entry.Resolution.ChosenModes.Count == 0
            && SpellRestrictionRecipe.HasPrintedTargets(entry.Resolution.Ability, entry.Resolution.Targets,
                entry.Resolution.StackTargets, entry.Resolution.PlayerTargets)
        || entry is { Kind: StackItemKind.Spell, Countered: false }
            && ExploreSpellRecipe.IsProgram(entry.Resolution.Ability)
            && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
            && entry.Resolution.ChosenModes.Count == 0
            && VariableEntryCreatureRecipe.HasNoTargets(entry.Resolution.Targets, entry.Resolution.StackTargets, entry.Resolution.PlayerTargets)
        || IsManipulateFateDrawProgram(entry) || IsCommanderSequentialDrawProgram(entry);

    private static bool IsManipulateFateDrawProgram(StackEntry entry) => entry is { Kind: StackItemKind.Spell, Countered: false }
        && ManipulateFateRecipe.IsProgram(entry.Resolution.Ability) && entry.Resolution.Source == entry.SourceCard
        && entry.Controller == entry.Resolution.Controller && entry.Resolution.ChosenModes.Count == 0
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0 && entry.Resolution.PlayerTargets.Count == 0;

    private static string CommanderDrawReplacementKey(StackEntry entry, CardInstanceId card, long version,
        PlayerId sourceOwner, int remaining = 0, long sourceVersion = 0)
    {
        var ownership = sourceOwner.Value.ToString(CultureInfo.InvariantCulture);
        if (HandLibraryTopRequest.IsProgram(entry.Resolution.Ability))
            ownership += "," + sourceVersion.ToString(CultureInfo.InvariantCulture);
        var key = CommanderDrawBaseKey(entry.Resolution.Id.Value, card, version, ownership);
        return remaining == 0 ? key : FormattableString.Invariant($"{key}:{remaining}");
    }

    private static string CommanderDrawBaseKey(long resolution, CardInstanceId card, long version, string ownership) =>
        FormattableString.Invariant($"{CommanderDrawReplacementPrefix}{resolution}:{card.Value}:{version}:{ownership}");

    private bool OfferCommanderDrawReplacement(EffectContext context, StackEntry entry, PlayerId? physicalSourceOwner,
        int remaining = 0)
    {
        if (!IsCommanderDrawReplacementProgram(entry)
            || IsCommanderSequentialDrawProgram(entry) != (remaining > 0))
            return false;
        var drawer = CommanderDrawRecipient(entry);
        if (context.State.Player(drawer).HasLost) return false;
        var top = context.State.Zone(ZoneId.Of(ZoneKind.Library, drawer)).Order.FirstOrDefault();
        var card = context.State.Cards.TryGet(top);
        if (card is null || card.Owner != drawer
            || card.Zone != ZoneId.Of(ZoneKind.Library, drawer)
            || Commander?.IsDesignatedCommander(card.Id) != true)
            return false;
        var source = context.State.Cards.TryGet(entry.SourceCard);
        var spellbomb = IsCommanderSpellbombDrawProgram(entry);
        var countedEntry = IsCommanderCountedEntryDrawProgram(entry);
        // A trigger is independent of its permanent. These keys bind its payer or draw controller.
        var optionalDraw = IsOptionalTriggerDraw(entry);
        var mine = IsHowlingMineDraw(entry);
        var sourceOwner = spellbomb || countedEntry || optionalDraw || mine ? entry.Controller
            : entry.Kind == StackItemKind.ActivatedAbility ? CommanderAbilityDrawSourceOwner(context.State, entry)
            : source is { Zone.Kind: ZoneKind.Stack } ? source.Owner : physicalSourceOwner;
        if (sourceOwner is not { } owner || !context.State.TryGetPlayer(owner, out var player)
            || spellbomb && !IsPaidSpellbombDraw(context.State, entry)
            || !spellbomb && !countedEntry && !optionalDraw && !mine && entry.Kind != StackItemKind.ActivatedAbility
                && !(source is { Zone.Kind: ZoneKind.Stack } || source is null && player.HasLost))
            return false;
        var version = _commanderReturnMoves.GetValueOrDefault(card.Id);
        // Reuse the existing complete destination-choice signature and its five-locale presentation.
        var decision = context.Runtime.NewDecisionId();
        if (IsActivatedLoot(entry)) SuspendActivatedLoot(entry, decision, ActivatedLootPhase.DrawReplacement);
        else if (countedEntry && EntryLootRecipe.Source(entry.Resolution.Ability) is not null)
            SuspendEntryLoot(entry, decision, EntryLootPhase.DrawReplacement);
        else if (mine)
        {
            var key = CounterSourceStackKey(entry.Resolution.Id);
            _counterSources[key] = _counterSources[key] with { MineDecision = decision.Value };
            entry.Resolution.SuspendForDecision(decision);
        }
        else if (countedEntry || optionalDraw || IsManipulateFateDrawProgram(entry) || BraingeyserRecipe.IsProgram(entry.Resolution.Ability)
            || ExploreSpellRecipe.IsProgram(entry.Resolution.Ability) || IsRemand(entry.Resolution.Ability))
        {
            if (EntryRummageRecipe.Source(entry.Resolution.Ability) is not null)
                _entryRummagePhases[entry.Resolution.Id.Value] = EntryRummagePhase.DrawReplacement;
            entry.Resolution.SuspendForDecision(decision);
        }
        if (EntryLifeDrawRecipe.Source(entry.Resolution.Ability) is { } lifeDrawPrinting)
            context.Runtime.Emit(new ParkedEntryLifeDrawEvent(entry.Id.Value, entry.Resolution.Id.Value,
                entry.Controller.Value, lifeDrawPrinting, remaining));
        context.Runtime.CreateDecision(new DecisionRequest(decision, card.Owner,
            DecisionKind.YesNo, CommanderHandReplacementPrompt, CommanderDrawReplacementOptions(card.Id),
            abilityId: CommanderDrawReplacementKey(entry, card.Id, version, owner, remaining, IncarnationOf(entry.SourceCard))));
        return true;
    }

    private static DecisionOption[] CommanderDrawReplacementOptions(CardInstanceId card) =>
        [new(CommanderHandReplacementOption, "Put into command zone instead", card),
            new(DecisionOptions.Decline, "Put into owner's hand", card)];

    private void ContinueCommanderFixedDraws(EffectContext context, StackEntry entry, int remaining,
        PlayerId? physicalSourceOwner)
    {
        physicalSourceOwner ??= context.State.Cards.TryGet(entry.SourceCard)?.Owner;
        var drawer = CommanderDrawRecipient(entry);
        // CR 121.2/121.6b: finish each replacement before attempting the next individual draw.
        // Persist progress in the private request, never in the shared registered ability template.
        for (; remaining > 0 && !context.State.Player(drawer).HasLost; remaining--)
        {
            if (OfferCommanderDrawReplacement(context, entry, physicalSourceOwner, remaining))
            {
                context.State.PushStack(entry);
                return;
            }
            var emptyCountedDraw = (IsCommanderCountedEntryDrawProgram(entry) || BraingeyserRecipe.IsProgram(entry.Resolution.Ability))
                && context.State.Zone(ZoneId.Of(ZoneKind.Library, drawer)).IsEmpty;
            ExecuteCommanderDrawAttempt(context, entry);
            // Further attempts from an empty library would only set the same SBA loss flag.
            if (emptyCountedDraw) break;
        }
        if (!context.State.Player(drawer).HasLost && IsCommanderDrawLifeProgram(entry.Resolution.Ability))
            EffectExecutor.Execute(entry.Resolution.Ability.Effects[^1], context);
        if (!context.State.Player(drawer).HasLost && IsCommanderTargetDrawProgram(entry.Resolution.Ability)
            && entry.Resolution.Ability.Effects is [DrawTargetPlayerEffect, LoseLifeTargetPlayerEffect life])
            EffectExecutor.Execute(life, context);
        if (!context.State.Player(entry.Controller).HasLost && IsCommanderDrawTokenProgram(entry.Resolution.Ability))
            EffectExecutor.Execute(entry.Resolution.Ability.Effects[^1], context);
        if (!context.State.Player(entry.Controller).HasLost && SpellRestrictionRecipe.IsDarkDabblingProgram(entry.Resolution.Ability))
            EffectExecutor.Execute(entry.Resolution.Ability.Effects[^1], context);
        if (!context.State.Player(CommanderDrawRecipient(entry)).HasLost && IsCommanderDrawDiscardProgram(entry.Resolution.Ability))
        {
            if (ExecuteDiscardInstruction((DiscardEffect)entry.Resolution.Ability.Effects[1], context, entry)) return;
            CompleteResolution(context.State, entry, context.Runtime);
            return;
        }
        if (!context.State.Player(entry.Controller).HasLost
            && entry.Resolution.Ability.Effects is [DrawCardsEffect, HandLibraryTopEffect tail])
        {
            tail.Resolve(context, physicalSourceOwner, IncarnationOf(entry.SourceCard));
            if (context.State.PendingDecisions.Any(request => HandLibraryTopRequest.IsBoundTo(entry, request)))
            {
                context.State.PushStack(entry);
                return;
            }
        }
        CompleteResolution(context.State, entry, context.Runtime);
    }

    private static bool TryReadCommanderDrawReplacement(StackEntry entry, DecisionRequest request,
        out CardInstanceId card, out long version, out PlayerId sourceOwner, out int remaining, out long sourceVersion)
    {
        card = default;
        version = 0;
        sourceOwner = PlayerId.None;
        remaining = 0;
        sourceVersion = 0;
        if (!IsCommanderDrawReplacement(request) || !IsCommanderDrawReplacementProgram(entry)
            || request.Player != CommanderDrawRecipient(entry)
            || (IsManipulateFateDrawProgram(entry) || BraingeyserRecipe.IsProgram(entry.Resolution.Ability) || ExploreSpellRecipe.IsProgram(entry.Resolution.Ability) || IsRemand(entry.Resolution.Ability))
                && entry.Resolution.SuspendedDecision != request.Id)
            return false;
        var parts = request.AbilityId![CommanderDrawReplacementPrefix.Length..].Split(':');
        var fixedDraw = IsCommanderSequentialDrawProgram(entry);
        if (parts.Length != (fixedDraw ? 5 : 4)) return false;
        var ownership = parts[3].Split(',');
        var tracksSource = HandLibraryTopRequest.IsProgram(entry.Resolution.Ability);
        if (ownership.Length != (tracksSource ? 2 : 1)
            || tracksSource && (!long.TryParse(ownership[1], NumberStyles.None, CultureInfo.InvariantCulture, out sourceVersion)
                || sourceVersion < 0)) return false;
        if (!(parts.Length == (fixedDraw ? 5 : 4)
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) && resolution > 0
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
            && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var move) && move >= 0
            && int.TryParse(ownership[0], NumberStyles.None, CultureInfo.InvariantCulture, out var owner) && owner >= 0
            && resolution == entry.Resolution.Id.Value))
            return false;
        var countedEntry = IsCommanderCountedEntryDrawProgram(entry);
        if (fixedDraw && !(int.TryParse(parts[4], NumberStyles.None, CultureInfo.InvariantCulture, out remaining)
            && remaining > 0 && (countedEntry ? owner == entry.Controller.Value && entry.Resolution.SuspendedDecision == request.Id
                : remaining <= (BraingeyserRecipe.TryGetDrawCount(entry, out var x) ? x : CommanderSequentialDrawCount(entry.Resolution.Ability)))))
            return false;
        if (EntryLifeDrawRecipe.DrawCount(entry.Resolution.Ability) is > 0 and var maximum && remaining > maximum)
            return false;
        if ((IsOptionalTriggerDraw(entry) || IsHowlingMineDraw(entry))
            && (remaining != 1 || owner != entry.Controller.Value || entry.Resolution.SuspendedDecision != request.Id))
            return false;
        if (IsCommanderSpellbombDrawProgram(entry)
            && (owner != entry.Controller.Value || entry.Resolution.SuspendedDecision is not { } payment || request.Id.Value <= payment.Value))
            return false;
        card = new CardInstanceId(id);
        version = move;
        sourceOwner = new PlayerId(owner);
        return request.AbilityId == CommanderDrawReplacementKey(entry, card, version, sourceOwner, remaining, sourceVersion);
    }

    private static bool IsCommanderDrawReplacementContinuation(StackEntry entry, DecisionRequest request) =>
        TryReadCommanderDrawReplacement(entry, request, out _, out _, out _, out _, out _);

    private StackEntry? CommanderDrawReplacementEntry(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || !TryReadCommanderDrawReplacement(entry, request, out var id, out var version, out var sourceOwner, out _, out var sourceVersion)
            || HandLibraryTopRequest.IsProgram(entry.Resolution.Ability) && IncarnationOf(entry.SourceCard) != sourceVersion
            || !state.TryGetPlayer(request.Player, out var drawer) || drawer.HasLost
            || state.Cards.TryGet(id) is not { } card || card.Owner != request.Player
            || card.Zone != ZoneId.Of(ZoneKind.Library, request.Player)
            || state.Zone(card.Zone).Order.FirstOrDefault() != id
            || Commander?.IsDesignatedCommander(id) != true
            || _commanderReturnMoves.GetValueOrDefault(id) != version
            || !state.TryGetPlayer(sourceOwner, out var physicalOwner))
            return null;
        var source = state.Cards.TryGet(entry.SourceCard);
        if (IsCommanderSpellbombDrawProgram(entry))
            return IsPaidSpellbombDraw(state, entry) ? entry : null;
        if (IsCommanderCountedEntryDrawProgram(entry) || IsOptionalTriggerDraw(entry) || IsHowlingMineDraw(entry))
            return sourceOwner == entry.Controller ? entry : null;
        if (entry.Kind == StackItemKind.ActivatedAbility)
            return CommanderAbilityDrawSourceOwner(state, entry) == sourceOwner ? entry : null;
        return source is { Zone.Kind: ZoneKind.Stack } && source.Owner == sourceOwner
            || source is null && physicalOwner.HasLost ? entry : null;
    }

    private DecisionValidation ValidateCommanderDrawReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var entry = CommanderDrawReplacementEntry(state, request);
        if (entry is null || request.Kind != DecisionKind.YesNo || request.RequiresOrdering
            || request.Prompt != CommanderHandReplacementPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderHandReplacementOption, DecisionOptions.Decline })
            || request.Options.Any(option => !option.Enabled || option.Card is not { } card
                || card != state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.FirstOrDefault()
                || option.Amount != 0 || option.Group is not null))
            return DecisionValidation.Fail("This Commander draw replacement is no longer bound to its resolving spell and library object.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyCommanderDrawReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        var validation = ValidateCommanderDrawReplacement(state, request, answer);
        if (!validation.Success) return validation;
        var entry = CommanderDrawReplacementEntry(state, request)!;
        TryReadCommanderDrawReplacement(entry, request, out _, out _, out var sourceOwner, out var remaining, out _);
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        var commander = request.Options[0].Card!.Value;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        if (answer.SelectedOptionIds[0] == CommanderHandReplacementOption)
        {
            // The draw is replaced, not followed by a return or another draw attempt (CR 121.6).
            runtime.MoveCard(commander, ZoneId.Of(ZoneKind.CommandZone, request.Player));
            context.Log($"{request.Player} puts their commander into the command zone instead of drawing it.");
        }
        else if (remaining > 0)
            ExecuteCommanderDrawAttempt(context, entry);
        else
            EffectExecutor.Execute(entry.Resolution.Ability.Effects[1], context);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (remaining > 0)
            ContinueCommanderFixedDraws(context, entry, remaining - 1, sourceOwner);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private static bool IsCommanderDrawDiscardContinuation(StackEntry entry, DecisionRequest request) =>
        IsCommanderSequentialDrawProgram(entry) && IsCommanderDrawDiscardProgram(entry.Resolution.Ability)
        && request.Player == CommanderDrawRecipient(entry) && request.Kind == DecisionKind.ChooseCard
        && request.AbilityId == $"discard:{entry.Resolution.Id.Value}"
        && request.MoveToZone == ZoneId.Of(ZoneKind.Graveyard, request.Player)
        && !request.RequiresOrdering && !request.TapOnArrival
        && request.MinSelections > 0 && request.MinSelections == request.MaxSelections
        && request.MinSelections <= ((DiscardEffect)entry.Resolution.Ability.Effects[1]).Count;

    private static bool IsCommanderActivatedDrawDiscardContinuation(StackEntry entry, DecisionRequest request) =>
        entry.Kind == StackItemKind.ActivatedAbility && IsCommanderDrawDiscardProgram(entry.Resolution.Ability)
        && (request.Kind == DecisionKind.YesNo && IsCommanderDrawReplacementContinuation(entry, request)
            || IsCommanderDrawDiscardContinuation(entry, request));

    private void RetireTerminalCommanderActivatedDrawDiscard(MatchState state)
    {
        if (Commander is null || state.Stack.LastOrDefault() is not { } entry) return;
        var questions = state.PendingDecisions.Where(request => IsCommanderActivatedDrawDiscardContinuation(entry, request)).ToArray();
        if (questions.Length == 0 || !ResolveOutcome(state).Concluded) return;

        // The game ended; the activation did not resolve. Leave the physical source and all cards
        // alone, and drop only the parked ability and its question, without flushing resolution logs.
        foreach (var question in questions) state.RemovePendingDecision(question.Id);
        state.RemoveFromStack(entry.Id);
        _commanderAbilityDrawSources.Remove(entry.Resolution.Id.Value);
    }

    private void CompleteDepartedCommanderDrawDiscards(MatchState state, IEffectRuntime runtime)
    {
        if (!state.Players.Any(player => player.HasLost)) return;
        foreach (var request in state.PendingDecisions.ToArray())
        {
            var entry = state.Stack.LastOrDefault();
            if (entry is null || !IsCommanderDrawDiscardContinuation(entry, request)
                || !state.TryGetPlayer(request.Player, out var chooser) || !chooser.HasLost) continue;
            // The departed chooser's hand is gone. Retire only this bound final instruction,
            // without inventing an answer or removing a surviving physical owner's source.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
    }

    // True only when a terminal departure retired the parked spell, not when a live resolution finished.
    private bool ReconcileDepartedCommanderDrawReplacements(MatchState state, IEffectRuntime runtime)
    {
        if (!state.Players.Any(player => player.HasLost)) return false;
        foreach (var request in state.PendingDecisions.Where(IsCommanderDrawReplacement).ToArray())
        {
            var entry = state.Stack.LastOrDefault();
            if (entry is null || !IsCommanderDrawReplacementContinuation(entry, request))
            {
                state.RemovePendingDecision(request.Id);
                continue;
            }
            var terminalDraw = (BraingeyserRecipe.IsProgram(entry.Resolution.Ability) || IsHowlingMineDraw(entry)
                || ExploreSpellRecipe.IsProgram(entry.Resolution.Ability) || IsRemand(entry.Resolution.Ability))
                && IsMatchConcluded(state);
            if (!terminalDraw && !state.Player(request.Player).HasLost) continue;
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            if (terminalDraw)
            {
                if (ExploreSpellRecipe.IsProgram(entry.Resolution.Ability))
                    _turnLandPlayGrants.Remove(entry.Resolution.Id.Value);
                // CR 104.1: the game ended, not the resolution. Its owner's departure may already
                // have removed the physical spell; retire any surviving stack card without a move.
                if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } spell)
                    RemoveDepartedCardFromGame(state, spell);
                return true;
            }
            // Only the drawer left a live resolution; finish without manufacturing a replacement answer.
            CompleteResolution(state, entry, runtime);
        }
        return false;
    }
}
