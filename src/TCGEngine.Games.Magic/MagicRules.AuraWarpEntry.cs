// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AuraWarpEntry
{
    private const string Prefix = "magic.aura.warp-entry:";
    internal static bool Supports(CardDefinition aura) => WardRecipe.ForDefinition(aura) is not null
        || BlessingRecipe.Matches(aura) || BurrowingRecipe.Matches(aura);

    internal static string PromptFor(string name) => $"Choose a creature for the revealed {name} to enchant.";

    internal static string Key(AbilityInstanceId resolution, CardInstanceId entering) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:{entering.Value}");

    internal static bool IsChoice(string? key) => key?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] Options(MatchState state, CardDefinition aura)
    {
        var colors = MagicRules.ProtectionColorsForDefinition(aura);
        // CR 303.4f: choose an attachment, not a target. Shroud, hexproof and ward do not apply.
        return state.Battlefields.Where(host => AuraAttachment.MatchesHost(state, host.Id, aura)
                && !MagicRules.ProtectedFrom(state, host.Id, colors))
            .OrderBy(host => host.Id.Value).Select(host => new DecisionOption(
                FormattableString.Invariant($"host:{host.Id.Value}"),
                host.IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(host.Id).Name, host.Id)).ToArray();
    }

    private static DecisionRequest Request(DecisionId id, PlayerId owner, string key, string prompt, DecisionOption[] options) =>
        new(id, owner, DecisionKind.ChooseOne, prompt, options, abilityId: key);

    // True also when revelation completes without entry: the caller must not fall through to a raw move.
    internal static bool Handle(EffectContext context, CardInstance entering)
    {
        if (context.Resolution.Ability.Effects is not [ChaosWarpEffect { Slot: 0 }]) return false;
        var definition = context.State.Cards.GetDefinition(entering.Id);
        if (!Supports(definition)) return false;
        context.Runtime.Log($"Chaos Warp: {definition.Name} is revealed.");
        var options = Options(context.State, definition);
        if (options.Length != 0)
        {
            var id = context.Runtime.NewDecisionId();
            context.Resolution.SuspendForDecision(id);
            context.Runtime.CreateDecision(Request(id, entering.Owner, Key(context.Resolution.Id, entering.Id), PromptFor(definition.Name), options));
        }
        return true; // CR 303.4g: no legal attachment means it stays in the library.
    }

    internal static bool TryGetPending(MatchState state, StackEntry entry, out DecisionRequest request, out CardInstanceId entering)
    {
        request = null!;
        entering = default;
        var resolution = entry.Resolution;
        if (entry is not { Kind: StackItemKind.Spell, Countered: false }
            || entry.SourceCard != resolution.Source || entry.Controller != resolution.Controller
            || resolution.Ability.Effects is not [ChaosWarpEffect { Slot: 0 }]
            || resolution.SuspendedDecision is not { } id || state.FindPendingDecision(id) is not { AbilityId: { } key } pending
            || !IsChoice(key) || pending.Kind != DecisionKind.ChooseOne
            || pending.MinSelections != 1 || pending.MaxSelections != 1 || pending.RequiresOrdering || pending.MoveToZone is not null || pending.TapOnArrival
            || !long.TryParse(key.AsSpan(key.LastIndexOf(':') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || value <= 0 || key != Key(resolution.Id, new CardInstanceId(value))) return false;
        entering = new CardInstanceId(value);
        // Reconciliation must still find the pending question if its owner and card left the game.
        if (state.Cards.TryGet(entering) is { } card)
        {
            var aura = state.Cards.GetDefinition(card.Id);
            if (!Supports(aura) || pending.Prompt != PromptFor(aura.Name)) return false;
        }
        else if (!WardRecipe.IsHostPrompt(pending.Prompt, PromptFor)
            && pending.Prompt != PromptFor(BlessingRecipe.Name) && pending.Prompt != PromptFor(BurrowingRecipe.Name))
            return false;
        request = pending;
        return true;
    }

    internal static bool IsWaiting(MatchState state, AbilityResolution resolution) =>
        resolution.SuspendedDecision is { } id && IsChoice(state.FindPendingDecision(id)?.AbilityId);

    internal static DecisionRequest Refresh(DecisionRequest old, DecisionOption[] options) =>
        Request(old.Id, old.Player, old.AbilityId!, old.Prompt, options);
}

public sealed partial class MagicRules
{
    private static DecisionValidation ValidateAuraWarpEntry(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        var library = ZoneId.Of(ZoneKind.Library, request.Player);
        return state.Stack.LastOrDefault() is { } entry && AuraWarpEntry.TryGetPending(state, entry, out var pending, out var entering)
            && pending.Id == request.Id && state.TryGetPlayer(request.Player, out var owner) && !owner.HasLost
            && entry.Resolution.Targets is [var target] && state.Cards.TryGet(target) is { } original && original.Owner == owner.Id
            && original.Zone == library && state.TryGetZone(library, out var pile) && pile.Order.Contains(target) && pile.Order.FirstOrDefault() == entering
            && state.Cards.TryGet(entering) is { IsFaceDown: false, IsToken: false, AttachedTo: null } card && card.Zone == library && card.Owner == owner.Id
            && AuraWarpEntry.Supports(state.Cards.GetDefinition(entering))
            && (state.Cards.TryGet(entry.SourceCard) switch
            {
                null => state.Player(entry.Controller).HasLost,
                { Zone.Kind: ZoneKind.Stack, IsFaceDown: false } spell => spell.Controller == entry.Controller,
                _ => false,
            }) && request.Options.SequenceEqual(AuraWarpEntry.Options(state, state.Cards.GetDefinition(entering)))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That revealed Aura attachment choice is no longer available.");
    }

    private DecisionValidation ApplyAuraWarpEntry(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = ValidateAuraWarpEntry(state, request, answer);
        if (!valid.Success) return valid;
        var entry = state.Stack.Last();
        if (!AuraWarpEntry.TryGetPending(state, entry, out _, out var entering)) return DecisionValidation.Fail("The revealed Aura is no longer available.");
        var host = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        state.RemovePendingDecision(request.Id);
        state.PopStack();
        var aura = state.Cards.Get(entering);
        aura.Controller = request.Player;
        aura.AttachedTo = host;
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        runtime.MoveCard(entering, ZoneId.Battlefield);
        runtime.Log($"Chaos Warp: {state.Cards.GetDefinition(entering).Name} is put onto the battlefield.");
        CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void ReconcileAuraWarpEntry(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault() is not { } entry || !AuraWarpEntry.TryGetPending(state, entry, out var request, out var entering)) return;
        var options = !state.Player(request.Player).HasLost && state.Cards.TryGet(entering) is not null
            ? AuraWarpEntry.Options(state, state.Cards.GetDefinition(entering)) : [];
        if (options.Length == 0)
        {
            state.RemovePendingDecision(request.Id);
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
        else if (!request.Options.SequenceEqual(options))
            state.ReplacePendingDecisions(state.PendingDecisions.Select(other => other.Id == request.Id
                ? AuraWarpEntry.Refresh(request, options) : other).ToArray());
    }
}
