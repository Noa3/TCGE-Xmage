// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderHandReplacementPrefix = "magic.commander.hand-replacement:";
    private const string CommanderSpellbombReplacementPrefix = "magic.commander.spellbomb-hand-replacement:";
    private const string CommanderMapReplacementPrefix = "magic.commander.hand-replacement-with-map:";
    private const string CommanderGraveyardReturnReplacementPrefix = "magic.commander.graveyard-return-hand-replacement:";
    private const string CommanderHandReplacementOption = "magic.commander.replace-hand";
    private const string CommanderHandReplacementPrompt = "Put your commander into the command zone instead of your hand? (CR 903.9b)";
    private const string CommanderLibraryReplacementPrefix = "magic.commander.library-replacement:";
    private const string CommanderOwnGraveyardLibraryReplacementPrefix = "magic.commander.own-graveyard-library-replacement:";
    private const string CommanderLibraryReplacementOption = "magic.commander.replace-library";
    private const string CommanderLibraryReplacementPrompt = "Put your commander into the command zone instead of your library? (CR 903.9b)";
    private const string CommanderLibraryBottomReplacementPrompt = "Put your commander into the command zone instead of the bottom of your library? (CR 903.9b)";

    private static bool IsCommanderBattlefieldReplacement(DecisionRequest request) =>
        request.AbilityId?.StartsWith(CommanderHandReplacementPrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CommanderSpellbombReplacementPrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CommanderMapReplacementPrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CommanderGraveyardReturnReplacementPrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CommanderLibraryReplacementPrefix, StringComparison.Ordinal) == true
        || request.AbilityId?.StartsWith(CommanderOwnGraveyardLibraryReplacementPrefix, StringComparison.Ordinal) == true;

    // Keep the bounce tails explicit, never an arbitrary suffix.
    private static bool IsCommanderHandReplacementProgram(StackEntry entry) =>
        entry is { Kind: StackItemKind.Spell, Countered: false }
        && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.Ability.Targets.Count == 1 && entry.Resolution.Targets.Count == 1
        && (entry.Resolution.Ability.Effects is [ReturnToHandEffect { ToController: false }]
            or [ReturnToHandEffect { ToController: false }, DrawCardsEffect { Count: 1, Who: null }]
            || entry.Resolution.Ability.Effects is [ReturnToHandEffect { ToController: false }, CreateTokenEffect treasure]
                && TreasureSpellRecipe.IsSingleTreasureEffect(treasure)
            || BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability));

    private static bool IsCommanderLibraryEntryProgram(ICardAbility ability) =>
        ability.Targets.Count == 1
        && (ability.Effects is [PutCreatureOnOwnersLibraryEffect] or [PutPermanentOnOwnersLibraryEffect]
            or [PutSecondFromTopOfLibraryEffect] or [PutSecondFromTopWithControllerLifeEffect]
            or [PutAttackerOnLibraryBottomEffect]
            || OwnGraveyardLibraryTopRecipe.IsProgram(ability));

    private static bool IsCommanderBattlefieldReplacementProgram(StackEntry entry) =>
        IsCommanderHandReplacementProgram(entry)
        || IsCommanderSpellbombReplacementProgram(entry)
        || IsCommanderGraveyardActivationReplacementProgram(entry)
        || entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
            && (entry.Resolution.Targets.Count == 1 && IsCommanderLibraryEntryProgram(entry.Resolution.Ability)
                || UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability));

    private static bool IsCommanderSingleCardActivation(StackEntry entry) =>
        entry is { Kind: StackItemKind.ActivatedAbility, Countered: false }
        && entry.Resolution.Source == entry.SourceCard && entry.Resolution.Controller == entry.Controller
        && entry.Resolution.Targets.Count == 1 && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.PlayerTargets.Count == 0 && entry.Resolution.ChosenModes.Count == 0;

    private static bool IsCommanderSpellbombReplacementProgram(StackEntry entry) =>
        IsCommanderSingleCardActivation(entry) && AetherSpellbombRecipe.IsBounce(entry.Resolution.Ability);

    private static bool IsCommanderGraveyardActivationReplacementProgram(StackEntry entry) =>
        IsCommanderSingleCardActivation(entry) && (MemorialDrawAndTokensRecipe.IsFollyActivation(entry.Resolution.Ability)
            || GraveyardSalvageLandRecipe.IsSalvageActivation(entry.Resolution.Ability)
            || PublicLandAndGraveyardActivationRecipe.IsRevel(entry.Resolution.Ability));

    private static bool IsCommanderReplacementZone(StackEntry entry, CardInstance card) =>
        UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability) || OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability)
            ? card.Owner == entry.Controller && card.Zone == ZoneId.Of(ZoneKind.Graveyard, entry.Controller)
            : IsCommanderGraveyardActivationReplacementProgram(entry)
            ? card.Zone == ZoneId.Of(ZoneKind.Graveyard, card.Owner)
                && (card.Owner == entry.Controller || PublicLandAndGraveyardActivationRecipe.IsRevel(entry.Resolution.Ability))
            : card.Zone.Kind == ZoneKind.Battlefield;

    private CardInstance? CommanderReplacementTarget(MatchState state, StackEntry entry) =>
        UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability)
            ? state.Cards.TryGet(GraveyardReturnRecipients(state, entry).FirstOrDefault(id => Commander?.IsDesignatedCommander(id) == true))
            : entry.Resolution.Targets.Count > 0 ? state.Cards.TryGet(entry.Resolution.Targets[0]) : null;

    private static string CommanderBattlefieldPrefix(StackEntry entry) => IsCommanderSpellbombReplacementProgram(entry)
        ? CommanderSpellbombReplacementPrefix : OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability)
        ? CommanderOwnGraveyardLibraryReplacementPrefix : IsCommanderLibraryEntryProgram(entry.Resolution.Ability)
        ? CommanderLibraryReplacementPrefix : BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability)
            ? CommanderMapReplacementPrefix : UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability)
                ? CommanderGraveyardReturnReplacementPrefix : CommanderHandReplacementPrefix;

    private static string CommanderBattlefieldOption(StackEntry entry) => IsCommanderLibraryEntryProgram(entry.Resolution.Ability)
        ? CommanderLibraryReplacementOption : CommanderHandReplacementOption;

    private static string CommanderBattlefieldPrompt(StackEntry entry) => IsCommanderLibraryEntryProgram(entry.Resolution.Ability)
        ? entry.Resolution.Ability.Effects is [PutAttackerOnLibraryBottomEffect]
            ? CommanderLibraryBottomReplacementPrompt : CommanderLibraryReplacementPrompt
        : CommanderHandReplacementPrompt;

    private static DecisionOption[] CommanderBattlefieldOptions(StackEntry entry, CardInstanceId card) =>
        [new(CommanderBattlefieldOption(entry), "Put into command zone instead", card),
            new(DecisionOptions.Decline, entry.Resolution.Ability.Effects is [PutAttackerOnLibraryBottomEffect]
                ? "Put on bottom of owner's library" : IsCommanderLibraryEntryProgram(entry.Resolution.Ability)
                ? "Put on top of owner's library" : "Put into owner's hand", card)];

    private static string CommanderBattlefieldReplacementKey(StackEntry entry, CardInstanceId card, long version, PlayerId sourceOwner,
        bool wasTapped = false) => BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability)
        ? CommanderMapReplacementKey(entry.Resolution.Id, card, version, sourceOwner, wasTapped)
        : FormattableString.Invariant($"{CommanderBattlefieldPrefix(entry)}{entry.Resolution.Id.Value}:{card.Value}:{version}:{sourceOwner.Value}");

    private static string CommanderMapReplacementKey(AbilityInstanceId resolution, CardInstanceId target, long version, PlayerId owner,
        bool wasTapped) => FormattableString.Invariant($"{CommanderMapReplacementPrefix}{resolution.Value}:{target.Value}:{version}:{owner.Value}:{(wasTapped ? 1 : 0)}");

    private bool OfferCommanderBattlefieldReplacement(EffectContext context, StackEntry entry)
    {
        if (Commander is null || !IsCommanderBattlefieldReplacementProgram(entry)
            || CommanderReplacementTarget(context.State, entry) is not { } card
            || !IsCommanderReplacementZone(entry, card)
            || !Commander.IsDesignatedCommander(card.Id) || context.State.Player(card.Owner).HasLost)
            return false;
        // These activations have no tail or live source requirement. Bind the ability controller instead
        // of looking for the sacrificed land on the stack or depending on its physical owner.
        var bindingOwner = IsCommanderGraveyardActivationReplacementProgram(entry) || IsCommanderSpellbombReplacementProgram(entry) ? entry.Controller
            : context.State.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } source ? source.Owner : PlayerId.None;
        if (bindingOwner == PlayerId.None) return false;
        var version = _commanderReturnMoves.GetValueOrDefault(card.Id);
        var id = context.Runtime.NewDecisionId();
        if (BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability) || UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability)
            || OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability) || IsCommanderSpellbombReplacementProgram(entry))
            entry.Resolution.SuspendForDecision(id);
        context.Runtime.CreateDecision(new DecisionRequest(id, card.Owner,
            DecisionKind.YesNo, CommanderBattlefieldPrompt(entry), CommanderBattlefieldOptions(entry, card.Id),
            abilityId: CommanderBattlefieldReplacementKey(entry, card.Id, version, bindingOwner, card.IsTapped)));
        return true;
    }

    private static bool IsCommanderBattlefieldReplacementContinuation(StackEntry entry, DecisionRequest request) =>
        TryReadCommanderBattlefieldReplacementContinuation(entry, request, out _, out _);

    private static bool TryReadCommanderBattlefieldReplacementContinuation(StackEntry entry, DecisionRequest request,
        out PlayerId sourceOwner, out bool wasTapped)
    {
        sourceOwner = PlayerId.None;
        wasTapped = false;
        if (!IsCommanderBattlefieldReplacement(request) || !IsCommanderBattlefieldReplacementProgram(entry)) return false;
        var prefix = CommanderBattlefieldPrefix(entry);
        if (!request.AbilityId!.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = request.AbilityId[prefix.Length..].Split(':');
        var map = prefix == CommanderMapReplacementPrefix;
        var graveyardReturn = prefix == CommanderGraveyardReturnReplacementPrefix;
        var graveyardTop = prefix == CommanderOwnGraveyardLibraryReplacementPrefix;
        var spellbomb = prefix == CommanderSpellbombReplacementPrefix;
        if (!(parts.Length == (map ? 5 : 4)
            && (!map || entry.Resolution.SuspendedDecision == request.Id && (parts[4] is "0" or "1"))
            && (!(graveyardReturn || graveyardTop || spellbomb) || entry.Resolution.SuspendedDecision == request.Id)
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution) && resolution > 0
            && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var card) && card > 0
            && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var version) && version >= 0
            && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out var owner) && owner >= 0
            && resolution == entry.Resolution.Id.Value
            && (graveyardReturn
                // Echoing Return may redirect a matching nontarget. The caller validates
                // the fully reconstructed recipient and its exact continuation key.
                ? UpToTwoGraveyardReturnRecipe.IncludesSameName(entry.Resolution.Ability)
                    || entry.Resolution.Targets.Contains(new CardInstanceId(card))
                : new CardInstanceId(card) == entry.Resolution.Targets[0])
            && request.AbilityId == CommanderBattlefieldReplacementKey(entry, new CardInstanceId(card), version, new PlayerId(owner), map && parts[4] == "1")))
            return false;
        sourceOwner = new PlayerId(owner);
        wasTapped = map && parts[4] == "1";
        return true;
    }

    private StackEntry? CommanderBattlefieldReplacementEntry(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || !TryReadCommanderBattlefieldReplacementContinuation(entry, request, out var sourceOwner, out _)
            || CommanderReplacementTarget(state, entry) is not { } card || !IsCommanderReplacementZone(entry, card)
            || card.Owner != request.Player || state.Player(card.Owner).HasLost
            || Commander?.IsDesignatedCommander(card.Id) != true
            || !state.TryGetPlayer(sourceOwner, out var physicalOwner)
            || request.AbilityId != CommanderBattlefieldReplacementKey(entry, card.Id, _commanderReturnMoves.GetValueOrDefault(card.Id), sourceOwner, card.IsTapped))
            return null;
        if (IsCommanderGraveyardActivationReplacementProgram(entry) || IsCommanderSpellbombReplacementProgram(entry))
            return sourceOwner == entry.Controller && AuraTargetsHoldTheirIncarnation(entry.Resolution) ? entry : null;
        if (OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability) && !AuraTargetsHoldTheirIncarnation(entry.Resolution))
            return null;
        // Physical ownership and spell control are independent. Only the captured owner's
        // departure justifies the source card's removal; a living controller still finishes.
        var source = state.Cards.TryGet(entry.SourceCard);
        return source is { Zone.Kind: ZoneKind.Stack } && source.Owner == sourceOwner
            || source is null && physicalOwner.HasLost ? entry : null;
    }

    private DecisionValidation ValidateCommanderBattlefieldReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var entry = CommanderBattlefieldReplacementEntry(state, request);
        if (entry is null || CommanderReplacementTarget(state, entry) is not { } target
            || request.Kind != DecisionKind.YesNo || request.RequiresOrdering
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.MoveToZone is not null || request.TapOnArrival
            || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { CommanderBattlefieldOption(entry), DecisionOptions.Decline })
            || request.Options.Any(option => !option.Enabled || option.Card != target.Id
                || option.Amount != 0 || option.Group is not null))
            return DecisionValidation.Fail("This Commander destination replacement is no longer bound to its resolving spell and zone object.");
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyCommanderBattlefieldReplacement(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime)
    {
        var validation = ValidateCommanderBattlefieldReplacement(state, request, answer);
        if (!validation.Success) return validation;
        var entry = CommanderBattlefieldReplacementEntry(state, request)!;
        if (!TryReadCommanderBattlefieldReplacementContinuation(entry, request, out var sourceOwner, out var wasTapped))
            return DecisionValidation.Fail("The physical spell owner is no longer bound to this replacement.");
        var target = CommanderReplacementTarget(state, entry)!.Id;
        var context = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        var replace = answer.SelectedOptionIds[0] == CommanderBattlefieldOption(entry);
        if (UpToTwoGraveyardReturnRecipe.IsProgram(entry.Resolution.Ability))
        {
            MoveGraveyardReturnRecipients(context, entry, replace ? target : null);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            CompleteGraveyardHandReturn(context, entry);
            return DecisionValidation.Ok;
        }
        if (replace && entry.Resolution.Ability.Effects is [PutAttackerOnLibraryBottomEffect bottom])
        {
            // Replacement precedes movement; the life instruction still uses battlefield information.
            bottom.Resolve(context, replacedByCommanderZone: true);
            runtime.MoveCard(target, ZoneId.Of(ZoneKind.CommandZone, request.Player));
            context.Log($"{request.Player} puts their commander into the command zone instead of the bottom of their library.");
        }
        else if (replace && entry.Resolution.Ability.Effects is [PutSecondFromTopWithControllerLifeEffect topLife])
        {
            // Oust's controller life gain belongs to the permanent's controller before the replaced move.
            var lastController = state.Cards.TryGet(target) is { } targetCard ? targetCard.Controller : PlayerId.None;
            runtime.MoveCard(target, ZoneId.Of(ZoneKind.CommandZone, request.Player));
            if (topLife.Life > 0 && lastController.IsValid) runtime.GainLife(lastController, topLife.Life);
            context.Log($"{request.Player} puts their commander into the command zone instead of their library.");
        }
        else if (replace)
        {
            // Replacement precedes movement: never visit the original destination or emit a draw.
            runtime.MoveCard(target, ZoneId.Of(ZoneKind.CommandZone, request.Player));
            var destination = IsCommanderLibraryEntryProgram(entry.Resolution.Ability) ? "library" : "hand";
            context.Log($"{request.Player} puts their commander into the command zone instead of their {destination}.");
        }
        else if (BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability))
            BounceWithMapEffect.ReturnToHand(context);
        else
            EffectExecutor.Execute(entry.Resolution.Ability.Effects[0], context);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        FinishCommanderBattlefieldReplacement(state, entry, context, sourceOwner, wasTapped);
        return DecisionValidation.Ok;
    }

    private void FinishCommanderBattlefieldReplacement(MatchState state, StackEntry entry, EffectContext context, PlayerId sourceOwner, bool wasTapped)
    {
        RetireDepartedOwnGraveyardLibraryTopSource(entry);
        // A departed caster cannot execute the bounded draw or token tail.
        if (state.Player(entry.Controller).HasLost)
            CompleteResolution(state, entry, context.Runtime);
        else if (BrackishBlunderRecipe.IsProgram(entry.Resolution.Ability))
            ExecuteResolutionEffects(wasTapped ? [BounceWithMapEffect.CreateMap] : [], context, entry, sourceOwner);
        else
            ExecuteResolutionEffects(entry.Resolution.Ability.Effects.Skip(1), context, entry, sourceOwner);
    }

    private bool CompleteDepartedCommanderBattlefieldReplacements(MatchState state, IEffectRuntime runtime)
    {
        if (!state.Players.Any(player => player.HasLost)) return false;
        var retiredTerminalSpellbomb = false;
        foreach (var request in state.PendingDecisions.Where(IsCommanderBattlefieldReplacement).ToArray())
        {
            var entry = state.Stack.LastOrDefault();
            if (entry is null || !TryReadCommanderBattlefieldReplacementContinuation(entry, request, out var sourceOwner, out var wasTapped))
            {
                state.RemovePendingDecision(request.Id);
                continue;
            }
            var spellbomb = IsCommanderSpellbombReplacementProgram(entry);
            if ((OwnGraveyardLibraryTopRecipe.IsProgram(entry.Resolution.Ability) || spellbomb)
                && ResolveOutcome(state).Concluded)
            {
                // The game ends immediately. Retire the bound spell without applying the choice
                // or resolving it. A departed owner's physical card may already be gone.
                state.RemovePendingDecision(request.Id);
                state.RemoveFromStack(entry.Id);
                retiredTerminalSpellbomb |= spellbomb;
                RetireDepartedOwnGraveyardLibraryTopSource(entry);
                ForgetAuraTargetLock(entry.Resolution.Id);
                if (state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack } spell)
                {
                    state.Zone(spell.Zone).Remove(spell.Id);
                    state.Cards.Remove(spell.Id);
                }
                continue;
            }
            if (!state.Player(request.Player).HasLost) continue;
            // Its owner and physical commander have left; there is no movement left to replace.
            // Resume the surviving caster's tail without manufacturing an accept/decline answer.
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            FinishCommanderBattlefieldReplacement(state, entry,
                new EffectContext(state, entry.Controller, entry.Resolution, runtime), sourceOwner, wasTapped);
        }
        return retiredTerminalSpellbomb;
    }
}
