// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string PendingResolutionCounter = "magic.pending-resolution";

    private static MagicMana.ManaCost EffectPaymentCost(OpenPayment payment) =>
        payment.Effect.FixedCost ?? new(payment.Amount, Array.Empty<MagicColors>());

    // A spell's own payment question spends restricted mana that may pay for that spell (CR 106.6).
    private MagicMana.Scope SpendScope(MatchState state, DecisionId question) =>
        _unpaidSpells.TryGetValue(question, out var spell) && state.Cards.TryGet(spell.Card) is not null
            ? MagicMana.ForSpellCost(state.Cards.GetDefinition(spell.Card), spell.Cost) : default;

    private bool TryGetPaymentCost(MatchState state, DecisionId question, out PlayerId payer, out MagicMana.ManaCost cost)
    {
        // A pending announcement retains the future spell cost, but is not yet a mana-payment question.
        if (_unpaidSpells.ContainsKey(question) && !state.PendingPayments.ContainsKey(question))
        {
            payer = PlayerId.None;
            cost = default;
            return false;
        }
        if (_unpaidSpells.TryGetValue(question, out var spell))
        {
            payer = spell.Payer;
            cost = spell.Cost;
            return true;
        }
        if (state.FindPendingDecision(question) is { } request && SpellbombDrawPaymentEffect.IsQuestion(request.AbilityId)
            && TryGetSpellbombPayment(state, request, out _))
        {
            payer = request.Player;
            cost = SpellbombDrawPaymentEffect.Cost;
            return true;
        }
        if (state.FindPendingDecision(question) is { } optionalRequest && OptionalPaymentEffect.IsQuestion(optionalRequest.AbilityId)
            && TryGetOptionalPayment(state, optionalRequest, out var optionalEntry, out var optional))
        {
            payer = optionalRequest.Player;
            cost = optional.CostFor(state, optionalEntry.SourceCard);
            return true;
        }
        if (TryGetOpenPayment(state, question, NullRuntime.Instance, out var effect) && effect.Modal is null)
        {
            payer = effect.Payer;
            cost = EffectPaymentCost(effect);
            return true;
        }
        payer = PlayerId.None;
        cost = default;
        return false;
    }

    private static IEnumerable<IEffect> OrderedEffects(IEnumerable<IEffect> effects)
    {
        foreach (var effect in effects)
        {
            if (effect is CompositeEffect composite)
            {
                foreach (var part in OrderedEffects(composite.Effects))
                    yield return part;
            }
            else if (effect is ChooseOneEffect { NeedsQuestion: false } modal)
            {
                foreach (var part in OrderedEffects(modal.Modes[0].Effects))
                    yield return part;
            }
            else
                yield return effect;
        }
    }

    private void ExecuteResolutionEffects(IEnumerable<IEffect> effects, EffectContext context, StackEntry entry,
        PlayerId? physicalSourceOwner = null)
    {
        var program = BindCounterSourceEffects(OrderedEffects(AnnouncedXProgram.Expand(OrderedEffects(effects), context)).ToArray(), context);
        if (program is [SearchLibraryEffect] && TryBeginIdealSearch(context, entry)) return;


        for (var index = 0; index < program.Length; index++)
        {
            var effect = program[index];
            // CR 903.9b / Oathbreaker 906.10: an instruction about to move a designated commander asks its owner first
            // (MagicRules.CommanderMoveQuestions.cs); the entry waits and continues here.
            if (AskCommanderMoveBeforeInstruction(context, entry, program, index)) return;
            if (effect is SchemeInstruction scheme)
            {
                // A scheme program that asked a question waits on the stack for the answer (MagicRules.Archenemy).
                if (RunSchemeInstruction(context, scheme)) { context.State.PushStack(entry); return; }
                continue;
            }
            if (effect is OptionalTriggerEffect or SurveilEffect or ProliferateEffect or ResolutionChoiceEffect or AnyPlayerMayPayEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.Resolution.SuspendedDecision is { } mayQuestion
                    && context.State.PendingDecisions.Any(question => question.Id == mayQuestion
                        && (question.AbilityId == OptionalTriggerChoice.KeyFor(context.Resolution)
                            || question.AbilityId == SurveilChoice.KeyFor(context.Resolution)
                            || question.AbilityId == ProliferateChoice.KeyFor(context.Resolution)
                            || question.AbilityId == ResolutionChoice.KeyFor(context.Resolution)
                            || question.AbilityId?.StartsWith(AnyPlayerMayPay.Prefix, StringComparison.Ordinal) == true)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ForkRecipe.CopyInstruction)
            {
                CopyForkSpell(context, entry);
                continue;
            }
            if (effect is StormCopyEffect)
            {
                CopyStormSpell(context);
                continue;
            }
            if (effect is SulfurousCopyEffect)
            {
                CopySulfurousBlast(context, entry);
                continue;
            }
            if (effect is ReplicateCopyEffect)
            {
                CopyReplicatedSpell(context);
                continue;
            }
            if (effect is CasualtyCopyEffect)
            {
                CopyCasualtySpell(context);
                continue;
            }
            if (effect is EpicCopyEffect)
            {
                CopyEpicSpell(context);
                continue;
            }
            if (effect is CopyEventSpellEffect copyEvent)
            {
                CopyEventSpell(context, copyEvent.NewTargets);
                continue;
            }
            if (effect is CopyActivatedAbilityEffect)
            {
                CopyActivatedAbility(context);
                continue;
            }
            if (effect is CopyTriggeredAbilityEffect)
            {
                CopyTriggeredAbility(context);
                continue;
            }
            if (effect is JuxtaposeEffect juxtapose)
            {
                // Each player picks their tied highest-cost permanent in turn; the entry
                // waits on the stack until the last answer resumes it (MagicRules.ApplyJuxtapose).
                EffectExecutor.Execute(juxtapose, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Juxtapose.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is CopyTargetSpellEffect)
            {
                CopyTargetedSpell(context);
                continue;
            }
            if (effect is BalanceRecipe.Instruction && program.Length == 1 && entry.Kind == StackItemKind.Spell)
            {
                StartBalance(context.State, entry, context.Runtime);
                return;
            }
            if (effect is TwiddleChoiceEffect)
            {
                BeginTwiddleChoice(context, entry);
                return;
            }
            if (effect is DamagePlayerEffect { Amount: 8, Who: null } && ForceOfNatureRecipe.IsUpkeep(entry.Resolution.Ability))
            {
                DealForceUpkeepDamage(context);
                continue;
            }
            if (effect is PhantasmalForcesRecipe.SacrificeOriginal && PhantasmalForcesRecipe.IsUpkeep(entry.Resolution.Ability))
            {
                SacrificeOriginalPhantasmalForces(context);
                continue;
            }
            if (program.Length == 1 && IsMassDestructionOrderProgram(entry.Kind, entry.Resolution.Ability))
            {
                ExecuteMassDestructionOrderProgram(effect, context, entry);
                return;
            }
            if (effect is BlessingRecipe.PumpInstruction)
            {
                ResolveBlessingPump(context);
                continue;
            }
            if (effect is InstillEnergyRecipe.UntapHost)
            {
                UntapInstillHost(context);
                continue;
            }
            if (effect is TakeDesignationEffect take)
            {
                ResolveDesignation(context, take);
                continue;
            }
            if (effect is VentureIntoDungeonEffect)
            {
                ResolveVenture(context, forceUndercity: false);
                continue;
            }
            if (effect is VentureUndercityEffect)
            {
                ResolveVenture(context, forceUndercity: true);
                continue;
            }

            if (effect is EntrySelfMillEffect mill && program.Length == 1 && entry.Kind == StackItemKind.TriggeredAbility
                && EntrySelfMillRecipe.Source(entry.Resolution.Ability) is not null)
            {
                RecordGraveyardArrivals(context.State, mill.Mill(context).Select(id => (id, context.Controller)));
                CompleteOrParkGraveyardOrder(context, entry);
                return;
            }
            if (effect is EntryPlayerMillEffect playerMill && program.Length == 1 && entry.Kind == StackItemKind.TriggeredAbility
                && EntryPlayerMillRecipe.Source(entry.Resolution.Ability) is not null)
            {
                var spec = (PlayerTargetSpec)entry.Resolution.Ability.Targets[0];
                if (context.PlayerTargetOrNull(0) is { } target
                    && spec.GetLegalPlayerTargets(context.State, context.Controller, Teams).Contains(target.Id))
                    RecordGraveyardArrivals(context.State, playerMill.Mill(context, target.Id).Select(id => (id, target.Id)));
                CompleteOrParkGraveyardOrder(context, entry);
                return;
            }
            if (effect is CastingSacrificeManaValueLifeEffect)
            {
                ExecuteCastingSacrificeValueLife(context);
                continue;
            }
            if (effect is CastingSacrificePowerDamageEffect powerDamage)
            {
                powerDamage.Resolve(context, PaidCastingSacrificeAmount(context));
                continue;
            }
            if (effect is VariableDamageSweepInstruction sweep)
            {
                ExecuteVariableDamageSweep(sweep, context);
                continue;
            }
            if (effect is TargetPowerSweepInstruction powerSweep)
            {
                ExecuteTargetPowerSweep(context, powerSweep.Describe());
                continue;
            }
            if (effect is FixedDamageSweepInstruction fixedSweep)
            {
                ExecuteDamageSweep(fixedSweep.Recipients, context, fixedSweep.Amount, fixedSweep.Describe());
                continue;
            }
            if (effect is SelfExtraTurnRecipe.ExtraTurnInstruction)
            {
                ScheduleExtraTurn(context);
                continue;
            }
            if (effect is TargetPlayerExtraTurnInstruction)
            {
                ScheduleTargetPlayerExtraTurn(context);
                continue;
            }
            if (effect is TurnLandPlayInstruction landPlay)
            {
                GrantTurnLandPlays(context, landPlay, entry.Id);
                continue;
            }
            if (effect is BecomeSaddledTargetEffect)
            {
                var saddledTarget = context.TargetOrNull(0);
                EffectExecutor.Execute(effect, context);
                if (saddledTarget is { } saddledMount)
                    CollectSaddledTriggers(context.State, context.Runtime, saddledMount.Id);
                continue;
            }
            if (effect is BecomeSaddledEventObjectEffect)
            {
                var eventObject = context.Resolution.EventController?.Object;
                EffectExecutor.Execute(effect, context);
                if (eventObject is { } saddledMount)
                    CollectSaddledTriggers(context.State, context.Runtime, saddledMount);
                continue;
            }
            if (effect is BecomeSaddledOrArtifactTargetEffect)
            {
                var armoryTarget = context.TargetOrNull(0);
                EffectExecutor.Execute(effect, context);
                if (armoryTarget is { } chosenMount && Saddle.IsSaddled(context.State, chosenMount.Id))
                    CollectSaddledTriggers(context.State, context.Runtime, chosenMount.Id);
                continue;
            }
            if (effect is AnimateDeadRecipe.ReturnInstruction)
            {
                ResolveAnimateDeadReturn(context);
                continue;
            }
            if (effect is AnimateDeadRecipe.SacrificeInstruction)
            {
                ResolveAnimateDeadSacrifice(context);
                continue;
            }
            if (effect is BerserkRecipe.BoostInstruction)
            {
                ResolveBerserkBoost(context);
                continue;
            }
            if (effect is BerserkRecipe.DestroyInstruction)
            {
                ResolveBerserkDestroy(context);
                continue;
            }
            if (effect is OtherworldlyJourneyRecipe.ExileInstruction or VoyagerStaffRecipe.ExileInstruction)
            {
                ResolveJourneyExile(context);
                continue;
            }
            if (effect is OtherworldlyJourneyRecipe.ReturnInstruction)
            {
                ResolveJourneyReturn(context, entry);
                return;
            }
            if (effect is TawnosEnduresRecipe.ExileInstruction)
            {
                ResolveTawnosExile(context);
                continue;
            }
            if (effect is TawnosEnduresRecipe.UpkeepInstruction)
            {
                ResolveTawnosUpkeep(context, entry);
                return;
            }
            if (effect is MongerDamageInstruction monger)
            {
                ExecuteDamageSweep(new(monger.HitsFlying ? VariableDamageCreatureFilter.WithFlying : VariableDamageCreatureFilter.WithoutFlying),
                    context, 1, monger.Describe(), ObservedDamageSource(context.State, context.Resolution));
                continue;
            }
            if (effect is ClockDamageInstruction)
            {
                ExecuteClockDamage(context);
                continue;
            }
            if (effect is DamageTargetEffect entryDamage && TargetedEntryPrograms.DamageEntrySource(entry.Resolution.Ability) is not null)
            {
                ExecuteEntryDamage(context, entryDamage);
                continue;
            }
            if (effect is DrawCardsEffect { Who: null, Value: CreatureEntryCountDraw { CountsOpponents: true } opponentDraw })
            {
                var count = opponentDraw.Amount(context.State, context.Controller, OpponentsOf(context.State, context.Controller));
                // Bind the live total on this resolution only. Commander choices save the remaining draws,
                // while the registered trigger stays dynamic for later entries and snapshot validation.
                effect = new DrawCardsEffect(count);
            }
            if (Commander is not null && BraingeyserRecipe.TryGetDrawCount(entry, out var announcedX))
            {
                ContinueCommanderFixedDraws(context, entry, announcedX, physicalSourceOwner);
                return;
            }
            // A bounded Scry prefix may already have resolved. Enter only at the remaining draw,
            // never at the prefix or by repeating the original whole program after its question.
            if ((effect is DrawCardsEffect { Who: null } or DrawTargetPlayerEffect)
                && Commander is not null && IsCommanderSequentialDrawProgram(entry))
            {
                var count = IsCommanderCountedEntryDrawProgram(entry) && effect is DrawCardsEffect draw
                    ? draw.Value.Amount(context.State, entry.Resolution)
                    : CommanderSequentialDrawCount(entry.Resolution.Ability);
                ContinueCommanderFixedDraws(context, entry, count, physicalSourceOwner);
                return;
            }
            if (effect is DrawCardsEffect { Count: 1, Who: null }
                && OfferCommanderDrawReplacement(context, entry, physicalSourceOwner))
            {
                context.State.PushStack(entry);
                return;
            }
            // Dredge (CR 702.52): instead of drawing, the controller may mill and return a dredge card.
            if (effect is DrawCardsEffect { Who: null } dredgeDraw
                && OfferDredgeDraw(context, entry, dredgeDraw.Value.Amount(context.State, entry.Resolution)))
            {
                context.State.PushStack(entry);
                return;
            }
            // Abundance: instead of drawing, the drawer may reveal for a land or a nonland.
            if (effect is DrawCardsEffect { Who: null } abundanceDraw
                && Abundance.OfferDraw(context, entry, context.Controller, abundanceDraw.Value.Amount(context.State, entry.Resolution)))
            {
                context.State.PushStack(entry);
                return;
            }
            if (effect is DrawTargetPlayerEffect abundanceTargetDraw
                && context.PlayerTargetOrNull(0) is { } abundanceDrawer
                && Abundance.OfferDraw(context, entry, abundanceDrawer.Id, abundanceTargetDraw.Value.Amount(context.State, entry.Resolution)))
            {
                context.State.PushStack(entry);
                return;
            }
            if (effect is CounterSpellDestinationEffect destination && OfferCounterDestinationReplacement(context, entry, destination)) return;
            if (index == 0 && (effect is ReturnToHandEffect or BounceWithMapEffect or PutCreatureOnOwnersLibraryEffect or PutPermanentOnOwnersLibraryEffect
                    or PutSecondFromTopOfLibraryEffect or PutSecondFromTopWithControllerLifeEffect or PutAttackerOnLibraryBottomEffect
                    || OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability))
                && OfferCommanderBattlefieldReplacement(context, entry))
            {
                context.State.PushStack(entry);
                return;
            }
            if (effect is OptionalTargetedEntryEffect optionalEntry)
            {
                if (optionalEntry is OptionalGraveyardLibraryTopEffect top)
                    top.Ask(context, top.Options(CanReplaceGraveyardTopWithCommandZone(context.State, entry)));
                else EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == optionalEntry.Protocol.OptionalKey(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (program.Length == 1 && ArtifactReanimationRecipe.IsProgram(entry.Resolution.Ability)
                && OfferArtifactEntryChoice(context, entry)) return;
            if (effect is ChaosWarpEffect warp)
            {
                warp.ResolveWithEntry(context, (victim, revealed) => OfferAnimateDeadWarpEntry(context, entry, victim, revealed));
                if (context.Resolution.SuspendedDecision is not null || ChosenTypeWarpEntry.IsWaiting(context.State, context.Resolution)
                    || BlackViseWarpEntry.IsWaiting(context.State, context.Resolution)
                    || AuraWarpEntry.IsWaiting(context.State, context.Resolution))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ChosenTypeTopCardEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == ChosenTypeTopCardRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is CommandBeaconEffect)
            {
                BeginBeaconResolution(context, entry);
                if (entry.Resolution.SuspendedDecision is not null) return;
                continue;
            }
            if (effect is OptionalLandFromHandEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == OptionalLandFromHandEffect.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is EntryRummageEffect && EntryRummageRecipe.Source(entry.Resolution.Ability) is not null)
            {
                EffectExecutor.Execute(effect, context);
                if (entry.Resolution.SuspendedDecision is not null)
                {
                    _entryRummagePhases[entry.Resolution.Id.Value] = EntryRummagePhase.Discard;
                    context.State.PushStack(entry);
                }
                else CompleteResolution(context.State, entry, context.Runtime);
                return; // The draw is conditional on the later selection, never on opening the question.
            }
            if (effect is UnityLibraryChoiceEffect or ExploreTargetEffect or EntryExploreEffect)
            {
                if (effect is EntryExploreEffect) ExecuteEntryExplore(context);
                else EffectExecutor.Execute(effect, context);
                if (entry.Resolution.SuspendedDecision is not null)
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is LibraryPickBottomEffect or ChooseCreatureTypeDrawEffect or HandPickDiscardEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == LibraryPickBottomRequest.KeyFor(context.Resolution)
                    || question.AbilityId == HandPickDiscardRequest.KeyFor(context.Resolution)
                    || question.AbilityId == CreatureTypeDrawRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SelfMillTwoEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == SelfMillTwoRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is RelicGraveyardChoiceEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.Resolution.SuspendedDecision is not null)
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is MillTargetPlayerEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => TargetPlayerMillRequest.IsContinuation(entry, question)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SurveilOneEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == SurveilOneRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is EntryLibrarySearchEffect search)
            {
                // The search can run without an earlier cast (e.g. a reanimated Cleric).
                if (EntryLibrarySearchRecipe.GuardSource(entry.Resolution.Ability) is not null
                    || LibrarySearchDestinationRecipe.IsRepairedSearch(search))
                    context.Runtime.RequireReplayRepairRevision();
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == EntryLibrarySearchRequest.Key(context.Resolution.Id,
                    !search.OptionalSearch, search.ExileTargetController ? question.Player : null)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is EntryLandReturnEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.Resolution.SuspendedDecision is { } landQuestion
                    && context.State.PendingDecisions.Any(question => question.Id == landQuestion
                        && question.AbilityId == EntryLandReturnChoice.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            // Nothing to pay (a source with no power, CR 118.12a) or nobody left to ask: the question is skipped, never parked.
            if (effect is OptionalPaymentEffect askless
                && (askless.PayerOf(context.Resolution) is not { } askee || !context.State.TryGetPlayer(askee, out var asked) || asked.HasLost
                    || askless.SourcePowerCost && askless.CostFor(context.State, context.Resolution.Source).TotalRequired == 0))
            {
                if (askless.SourcePowerCost && askless.Unless)
                    foreach (var instruction in askless.Inner) EffectExecutor.Execute(instruction, context);
                continue;
            }
            if (effect is EntryLandPaymentEffect or SpellbombDrawPaymentEffect or OptionalPaymentEffect)
            {
                EffectExecutor.Execute(effect, context);
                context.State.PushStack(entry);
                return;
            }
            if (effect is EntryScryEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == EntryScryRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ScryTwoEffect)
            {
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == ScryTwoRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is CounterUntapLandsEffect untap)
            {
                if (OfferCounterUntaps(context, entry, untap)) return;
                continue;
            }
            if (effect is ScryOneEffect)
            {
                // The question plus the registered flat ability encode this bounded continuation.
                // No private context graph or mutable effect template is needed for fresh restore.
                EffectExecutor.Execute(effect, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId == ScryOneRequest.KeyFor(context.Resolution)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is HandLibraryTopEffect handTop)
            {
                handTop.Resolve(context, physicalSourceOwner ?? context.State.Cards.TryGet(entry.SourceCard)?.Owner,
                    IncarnationOf(entry.SourceCard));
                if (context.State.PendingDecisions.Any(question => HandLibraryTopRequest.IsBoundTo(entry, question)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is EachOpponentDiscardEffect && index == program.Length - 1)
            {
                StartEachOpponentDiscard(context.State, entry, context.Runtime);
                return;
            }
            if (effect is HeirloomRevealEffect heirloom)
            {
                EffectExecutor.Execute(heirloom, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(FormattableString.Invariant($"{HeirloomRevealEffect.Prefix}{context.Resolution.Id.Value}"), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is WheelOfMisfortuneEffect wheel)
            {
                // Each player picks a number in turn; the entry waits on the stack until the
                // last answer resolves the reveal (MagicRules.ApplyWheelOfMisfortune).
                StartWheelOfMisfortune(context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(WheelOfMisfortune.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is WildRicochetEffect ricochet)
            {
                // Retarget, copy, retarget again in sequence; the entry waits on the stack
                // while a retarget question is open (MagicRules.ApplyWildRicochet).
                StartWildRicochet(context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(WildRicochet.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                // The copy (if any) sits above this entry; take this entry off by id.
                context.State.RemoveFromStack(entry.Id);
                CompleteResolution(context.State, entry, context.Runtime);
                return;
            }
            if (effect is DoomsdayEffect doomsday)
            {
                EffectExecutor.Execute(doomsday, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Doomsday.Prefix, StringComparison.Ordinal)
                    && question.AbilityId.Contains(FormattableString.Invariant($":{context.Resolution.Id.Value}:"), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SylvanLibraryEffect sylvan)
            {
                // The draw-step process asks its questions in sequence; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplySylvanLibrary).
                EffectExecutor.Execute(sylvan, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(SylvanLibrary.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ExpressiveIterationEffect expressive)
            {
                // The look-at-three process asks its questions in sequence; the entry waits
                // on the stack until the last answer resumes it (ApplyExpressiveIteration).
                EffectExecutor.Execute(expressive, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(ExpressiveIteration.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is TellingTimeEffect telling)
            {
                // The hand/top/bottom process asks in sequence; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplyTellingTime).
                EffectExecutor.Execute(telling, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(TellingTime.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DrakusethEffect drakuseth)
            {
                // The 4-then-3s target choices ask in sequence; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplyDrakuseth).
                EffectExecutor.Execute(drakuseth, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Drakuseth.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ExhumeEffect exhume)
            {
                // Each player chooses in turn; the entry waits on the stack until the
                // last answer resumes it (MagicRules.ApplyExhume).
                EffectExecutor.Execute(exhume, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Exhume.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is WildfireEffect wildfire)
            {
                // Each player sacrifices in turn; the entry waits on the stack until
                // the last answer resumes it (MagicRules.ApplyWildfire).
                EffectExecutor.Execute(wildfire, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Wildfire.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SlaughterTheStrongEffect slaughter)
            {
                // Each player keeps creatures in turn; the entry waits on the stack
                // until the last answer resumes it (MagicRules.ApplySlaughterTheStrong).
                EffectExecutor.Execute(slaughter, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Slaughter.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is PlaguecrafterEffect plaguecrafter)
            {
                // Each player sacrifices or discards in turn; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplyPlaguecrafter).
                EffectExecutor.Execute(plaguecrafter, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(PlaguecrafterProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is VeteranExplorerEffect veteranExplorer)
            {
                // Each player searches in turn; the entry waits on the stack until the
                // last answer resumes it (MagicRules.ApplyVeteranExplorer).
                EffectExecutor.Execute(veteranExplorer, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(VeteranExplorerProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is OathOfDruidsEffect oath)
            {
                // The upkeep player's choices happen in turn; the entry waits on the stack
                // until the last answer resumes it (MagicRules.ApplyOathOfDruids).
                EffectExecutor.Execute(oath, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(OathProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is GiftsUngivenEffect gifts)
            {
                // Search and the opponent's choice happen in turn; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplyGiftsUngiven).
                EffectExecutor.Execute(gifts, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(GiftsProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SunforgerEffect sunforger)
            {
                // Search, pick and cast in turn; the entry waits on the stack until the
                // last answer resumes it (MagicRules.ApplySunforger).
                EffectExecutor.Execute(sunforger, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(SunforgerProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DiminishingReturnsEffect diminishingReturns)
            {
                // Each player picks how many to draw in turn; the entry waits on the stack
                // until the last answer resumes it (MagicRules.ApplyDiminishingReturns).
                EffectExecutor.Execute(diminishingReturns, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(DiminishingReturnsProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is FieldOfRuinEffect fieldOfRuin)
            {
                // Each player searches in turn; the entry waits on the stack until the
                // last answer resumes it (MagicRules.ApplyFieldOfRuin).
                EffectExecutor.Execute(fieldOfRuin, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(FieldOfRuinProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is SunderingTitanEffect sunderingTitan)
            {
                // One land of each basic type is chosen in turn; the entry waits on
                // the stack until the last answer resumes it (MagicRules.ApplySunderingTitan).
                EffectExecutor.Execute(sunderingTitan, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(SunderingTitanProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is CataclysmicGearhulkEffect gearhulk)
            {
                // Each player keeps one of each type in turn; the entry waits on
                // the stack until the last answer resumes it (MagicRules.ApplyCataclysmicGearhulk).
                EffectExecutor.Execute(gearhulk, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(CataclysmicGearhulkProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is HuntedWumpusEffect wumpus)
            {
                // Each other player may put a creature in turn; the entry waits on
                // the stack until the last answer resumes it (MagicRules.ApplyHuntedWumpus).
                EffectExecutor.Execute(wumpus, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Wumpus.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is BandTogetherEffect band)
            {
                // The recipient and fighters are chosen on resolution in sequence;
                // the entry waits on the stack until the last answer resumes it
                // (MagicRules.ApplyBandTogether).
                EffectExecutor.Execute(band, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(BandTogetherProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is CullingRitualEffect culling)
            {
                // The sweep runs, then the black/green split question suspends the entry
                // until the last answer resumes it (MagicRules.ApplyCullingRitual).
                EffectExecutor.Execute(culling, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(CullingRitual.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is BrowbeatEffect browbeat)
            {
                // Each player in turn order is asked in sequence; the entry waits on the
                // stack until the last answer resumes it (MagicRules.ApplyBrowbeat).
                EffectExecutor.Execute(browbeat, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(Browbeat.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DrainPowerEffect)
            {
                DrainPowerResolve(context);
                continue;
            }
            if (effect is CometStormEffect comet)
            {
                // The target choice waits on the stack until answered (MagicRules.ApplyCometStorm).
                EffectExecutor.Execute(comet, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(CometProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DividedXEffect thunder)
            {
                // The division choice waits on the stack until answered (MagicRules.ApplyDividedX).
                EffectExecutor.Execute(thunder, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(DividedXProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DemonicHordesUpkeepEffect hordes)
            {
                // The pay-or-suffer process asks in sequence; the entry waits on the stack
                // until the last answer resumes it (MagicRules.ApplyDemonicHordes).
                EffectExecutor.Execute(hordes, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(HordesProcess.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is TapSelfUnlessPayLifeUpkeepEffect tapUnlessPayLife)
            {
                EffectExecutor.Execute(tapUnlessPayLife, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(TapSelfUnlessPayLifeProcess.Prefix + context.Resolution.Id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is ChainLightningContinueEffect chain)
            {
                // The may-pay process asks in sequence; the entry waits on the stack until
                // the last answer resumes it (MagicRules.ApplyChainLightning).
                EffectExecutor.Execute(chain, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(ChainLightning.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is TormentOfHailfireEffect torment)
            {
                // One routed question per opponent per repetition; the entry waits on the stack
                // until the last answer resumes it (MagicRules.ApplyTormentOfHailfire).
                EffectExecutor.Execute(torment, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(TormentOfHailfire.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DeemInferiorEffect deem)
            {
                // The targeted permanent's owner chooses its library position; the entry waits
                // on the stack until they answer (MagicRules.ApplyDeemInferior).
                EffectExecutor.Execute(deem, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(DeemInferior.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is OwnerPutsOnTopOrBottomEffect topOrBottom)
            {
                // The targeted permanent's owner chooses top or bottom; the entry waits on the
                // stack until they answer (MagicRules.ApplyOwnerTopOrBottom).
                EffectExecutor.Execute(topOrBottom, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(TopOrBottomLibrary.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is EachPlayerDiscardEffect eachDiscard)
            {
                // Every player is asked at once; the resolution waits on the stack until the last
                // answer resumes it (MagicRules.ApplyEachPlayerDiscard).
                EffectExecutor.Execute(eachDiscard, context);
                if (context.State.PendingDecisions.Any(question => question.AbilityId is not null
                    && question.AbilityId.StartsWith(EachPlayerDiscard.KeyPrefix(context.Resolution.Id), StringComparison.Ordinal)))
                {
                    context.State.PushStack(entry);
                    return;
                }
                continue;
            }
            if (effect is DiscardEffect discard)
            {
                // A discard asks its question here; mid-program discards resume the remaining instructions
                // when answered (Frantic Search), a final one completes the resolution there.
                if (ExecuteDiscardInstruction(discard, context, entry)) return;
                continue;
            }
            // A reusable ability template cannot share mutable payment state between activations.
            if (effect is UnlessPaymentEffect template)
                effect = template.FreshCopy();
            else if (effect is ChooseOneEffect modal)
                effect = new ChooseOneEffect(modal.Prompt, modal.Modes);
            if (TryOpenPayment(effect, context, entry, program.Skip(index + 1).ToArray()) is not null)
            {
                context.State.PushStack(entry);
                context.Runtime.Log($"{entry.Description} is waiting for a resolution choice.");
                return;
            }
            EffectExecutor.Execute(effect, context);
            // Commit the target incarnation at the actual instruction boundary: later instructions
            // may pause for a choice or move the new target again before this program finishes.
            if (effect is RetargetStackEffect retarget)
            {
                ApplyRetargetedAuraLocks(context.State, entry, retarget);
                ApplyRetargetedEquipmentLock(context.State, entry, retarget);
            }
        }
        if (SuspendUndercityChoice(context, entry)) return;
        if (SuspendPlanarChoice(context, entry)) return;
        CompleteResolution(context.State, entry, context.Runtime);
    }

    private bool ExecuteDiscardInstruction(DiscardEffect discard, EffectContext context, StackEntry entry)
    {
        // Keep the original stack entry until the authoritative selection is answered, without sharing
        // mutable template question state. Returns true when a question is now waiting.
        EffectExecutor.Execute(new DiscardEffect(discard.Count, discard.Whom), context);
        if (context.State.PendingDecisions.FirstOrDefault(question => question.AbilityId == DiscardEffect.KeyFor(context)) is { } request)
        {
            if (IsActivatedLoot(entry)) SuspendActivatedLoot(entry, request.Id, ActivatedLootPhase.Discard);
            else if (entry.Kind == StackItemKind.TriggeredAbility && EntryLootRecipe.Source(entry.Resolution.Ability) is not null)
                SuspendEntryLoot(entry, request.Id, EntryLootPhase.Discard);
            else if (PublicTimedActivationRecipe.IsScepter(entry.Resolution.Ability))
                entry.Resolution.SuspendForDecision(request.Id);
            context.State.PushStack(entry);
            return true;
        }
        return false;
    }

    private void CompleteDiscardResolution(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || request.AbilityId != $"discard:{entry.Resolution.Id.Value}") return;
        if (answer.SelectedOptionIds.Count > 1 && IsTargetPlayerDiscardContinuation(entry, request))
        {
            // The selection has already moved these cards. Do not include anything else in
            // the graveyard or repeat the discard when the owner chooses their order.
            RecordGraveyardArrivals(state, answer.SelectedOptionIds.Select(optionId =>
                (request.Options.Single(option => option.Id == optionId).Card!.Value, request.Player)));
            if (_graveyardOrders.Count > 0 && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack })
            {
                _graveyardOrderResolution = entry.Resolution.Id.Value;
                state.RemovePendingDecision(request.Id);
                ContinueGraveyardOrders(state, runtime);
                return;
            }
        }
        state.PopStack();
        // A discard asked mid-program resumes the instructions after it (Frantic Search: draw, discard,
        // then untap up to three lands); a final discard completes the resolution.
        var program = entry.Resolution.Ability.Effects;
        var discardIndex = program.TakeWhile(effect => effect is not DiscardEffect).Count();
        if (discardIndex < program.Count && program.Skip(discardIndex + 1).Any())
        {
            ExecuteResolutionEffects(program.Skip(discardIndex + 1),
                new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            return;
        }
        CompleteResolution(state, entry, runtime);
    }

    private void CompleteOptionalLandResolution(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = OptionalLandRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private void CompleteLibraryPickBottomResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = LibraryPickBottomRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private void CompleteCreatureTypeDrawResolution(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var entry = CreatureTypeDrawRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        // No priority occurs between choosing the type and executing the draw instruction (CR 117.2e).
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        var type = answer.SelectedOptionIds[0];
        context.Log($"{request.Player} chose creature type {type}.");
        EffectExecutor.Execute(new DrawCardsEffect(new CountSubtypePermanents(type)), context);
        CompleteResolution(state, entry, runtime);
    }

    private void ResumeSelfMillTwoDrawResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = SelfMillTwoRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1),
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
    }

    private void CompleteChosenTypeTopCardResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = ChosenTypeTopCardRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private void ResumeSurveilOneResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = SurveilOneRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        if (entry.Kind != StackItemKind.Spell)
        {
            CompleteResolution(state, entry, runtime);
            return;
        }
        ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1),
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
    }

    private void CompleteEntryScryResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = EntryScryRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        if (OmenEnchantmentRecipe.DrawEntrySource(entry.Resolution.Ability) is not null)
        {
            // The library is already reordered. Resume at the draw without another scry or priority window.
            ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1), new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            return;
        }
        CompleteResolution(state, entry, runtime);
    }

    private void ResumeScryOneDrawResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = ScryOneRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(ScryOneRequest.InstructionIndex(entry.Resolution.Ability) + 1), context, entry);
    }

    private void ResumeScryTwoDrawResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = ScryTwoRequest.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(ScryTwoRequest.InstructionIndex(entry.Resolution.Ability) + 1),
            new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
    }

    private void CompleteAsEntersCopyResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = AsEntersCopy.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime, entryChoiceCompleted: true);
    }

    private void CompleteChosenTypeEntryResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = ChosenTypeEntry.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime, entryChoiceCompleted: true);
    }

    private void CompleteChosenTypeWarpEntryResolution(MatchState state, DecisionRequest request, IEffectRuntime runtime)
    {
        var entry = ChosenTypeWarpEntry.EntryFor(state, request);
        if (entry is null) return;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        CompleteResolution(state, entry, runtime);
    }

    private void CompleteResolution(MatchState state, StackEntry entry, IEffectRuntime runtime, bool entryChoiceCompleted = false)
    {
        if (!entryChoiceCompleted && (ChosenTypeEntry.Offer(state, entry, runtime) || OfferBlackViseEntry(state, entry, runtime)
                || AsEntersCopy.Offer(state, entry, runtime))) return;
        CollectReflexiveTriggers(state, entry, runtime);
        _commanderAbilityDrawSources.Remove(entry.Resolution.Id.Value);
        _castingSacrificeValues.Remove(entry.Resolution.Id.Value);
        ForgetAuraTargetLock(entry.Resolution.Id);
        // CR 117.3b: a completed resolution restarts successive passes at the active survivor.
        state.PriorityChainStart = state.Player(state.ActivePlayer).HasLost
            ? NextPlayerAfter(state, state.ActivePlayer) : state.ActivePlayer;
        state.PriorityPassedTwice = false;
        runtime.Emit(new StackItemResolvedEvent(entry.Id, entry.Description));
        RecordCompletedLandPlayGrant(entry, runtime);
        foreach (var line in entry.Resolution.Log)
            runtime.Log(line);
        if (IsCopiedChannel(entry))
        {
            RecordCopiedChannelGrant(state, entry);
            return;
        }
        // CR 707.10/111.10: a copy of a permanent spell becomes a token permanent with the
        // copied card's characteristics (Reflections of Littjara copying a creature spell).
        // The token is a fresh instance of the copied card's own definition (IsToken marks it):
        // a derived token definition would have to be registered before the match's domain
        // snapshot, which only the copied card's own id already is.
        if (IsSpellCopy(entry) && state.Cards.TryGet(entry.Resolution.Source) is { } copiedCard)
        {
            var copiedDefinition = state.Cards.GetDefinition(copiedCard.Id);
            if (MagicCardTypes.IsPermanent(copiedDefinition.Types))
            {
                var token = runtime.CreateToken(copiedDefinition.Id, entry.Controller, ZoneId.Battlefield);
                if (VariableEntryCreatureRecipe.Accept(_pool, copiedDefinition)
                    && XValue.TryRead(entry.Resolution.ChosenModes, out var copiedX))
                {
                    var counters = VariableEntryCreatureRecipe.EntryCounters(copiedDefinition, copiedX);
                    if (counters > 0) runtime.AddCounter(token.Id, MagicCounters.PlusOnePlusOne, counters);
                }
                runtime.Log($"A copy of {copiedDefinition.Name} enters the battlefield.");
            }
            return;
        }
        var card = state.Cards.TryGet(entry.SourceCard);
        if (entry.Kind != StackItemKind.Spell || card is null || card.Zone.Kind != ZoneKind.Stack)
            return;
        if (state.Player(card.Owner).HasLost)
        {
            RemoveDepartedCardFromGame(state, card);
            return;
        }
        var definition = state.Cards.GetDefinition(card.Id);
        if (entry.Resolution.Ability.Effects is [ChannelPermissionEffect]) RecordChannelGrant(state, entry, definition);
        // CR 608.3a/b: a resolving permanent spell enters under the control of the spell's controller - who is not its owner
        // when it was cast from another player's exile (Ramirez DePietro, Gonti) (CR 601.2a).
        if (MagicCardTypes.IsPermanent(definition.Types)) card.Controller = entry.Controller;
        if (VariableEntryCreatureRecipe.Accept(_pool, definition))
        {
            if (!XValue.TryRead(entry.Resolution.ChosenModes, out var x))
                throw new InvalidOperationException("The resolving X creature has no bound casting announcement.");
            // CR 400.7 and 614.1c: only this stack-to-battlefield move inherits the spell's X.
            var counters = VariableEntryCreatureRecipe.EntryCounters(definition, x);
            runtime.MoveCardToBattlefieldWithCounters(card.Id, counters == 0 ? [] : [(MagicCounters.PlusOnePlusOne, counters)]);
            // CR 107.3m: an entry trigger that refers to X uses the announced X (Stumpsquall Hydra, CastX).
            if (card.Zone.Kind == ZoneKind.Battlefield && x > 0) card.Tags.Add(CastX.Tag(x));
            return;
        }
        if (ExileResolvedAdventure(state, card, runtime)) return;
        var isPermanent = MagicCardTypes.IsPermanent(definition.Types);
        if (!isPermanent && Epic.Has(definition) && _pool.GetTriggeredAbilities(definition).Any(Epic.IsEpic)) MarkEpic(state, entry.Controller, card.Id);
        if (!isPermanent && !card.Tags.Contains(Flashback.CastTag) && ReturnBoughtBack(entry, card, runtime)) return;
        if (!isPermanent && ExileRebounding(state, card, runtime)) return;
        // "You may have ~ enter the battlefield as a copy of ...": the chosen copy is shown before the move (CR 614.1c).
        if (isPermanent) AsEntersCopy.BecomeCopy(state, card, runtime);
        runtime.MoveCard(card.Id, isPermanent ? ZoneId.Battlefield : ZoneId.Of(ZoneKind.Graveyard, card.Owner));
        // CR 107.3m: an entry trigger that refers to X uses the X announced for this spell (CastX).
        if (isPermanent && card.Zone.Kind == ZoneKind.Battlefield && XValue.TryRead(entry.Resolution.ChosenModes, out var castX) && castX > 0)
            card.Tags.Add(CastX.Tag(castX));
    }

    private static bool TryValidateResolutionCounters(IReadOnlyDictionary<string, long> counters, out string? error)
    {
        // Do not pretend a private instruction/context graph was restored from the visible question.
        if (counters.TryGetValue(PendingResolutionCounter, out var pending) && pending != 0)
        {
            error = "Restoring an unfinished effect/modal resolution is not supported.";
            return false;
        }
        error = null;
        return true;
    }
}
