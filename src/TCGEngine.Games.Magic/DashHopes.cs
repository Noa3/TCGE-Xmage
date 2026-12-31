// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When you cast Dash Hopes, any player may pay 5 life. If a player does, counter Dash Hopes."
/// (and Temporal Extortion's half-life twin): the cast trigger asks each player in turn order,
/// starting with the active player, whether they pay; the first payment counters the spell.
/// The questions run one at a time on the suspended trigger entry (MagicRules validates and
/// applies them in ApplyAnyPlayerPay).
/// </summary>
internal sealed class AnyPlayerMayPayEffect(int fixedAmount, bool halfLife) : EffectComponent
{
    internal int FixedAmount { get; } = fixedAmount;
    internal bool HalfLife { get; } = halfLife;

    public override string Id => $"any-player-may-pay:{(HalfLife ? "half" : FixedAmount.ToString(CultureInfo.InvariantCulture))}";
    public override string Describe() => HalfLife
        ? "any player may pay half their life, rounded up; if a player does, counter this spell"
        : $"any player may pay {FixedAmount} life; if a player does, counter this spell";

    internal int AmountFor(PlayerState player) => HalfLife ? (player.Life + 1) / 2 : FixedAmount;

    public override void Resolve(EffectContext ctx)
    {
        var order = AnyPlayerMayPay.OrderFromActive(ctx.State);
        if (order.Count == 0) return;
        Ask(ctx, order[0], 0);
    }

    internal void Ask(EffectContext ctx, PlayerId player, int index)
    {
        var id = ctx.Runtime.NewDecisionId();
        ctx.Resolution.SuspendForDecision(id);
        var amount = AmountFor(ctx.State.Player(player));
        var prompt = HalfLife
            ? FormattableString.Invariant($"Pay half your life, rounded up ({amount} life)?")
            : FormattableString.Invariant($"Pay {amount} life?");
        ctx.Runtime.CreateDecision(new DecisionRequest(id, player, DecisionKind.ChooseOne, prompt,
            AnyPlayerMayPay.Options(amount), 1, 1,
            AnyPlayerMayPay.KeyFor(ctx.Resolution.Id.Value, index)));
    }
}

internal static class AnyPlayerMayPay
{
    internal const string Prefix = "magic.any-player-pay:";

    internal static string KeyFor(long resolution, int index) =>
        FormattableString.Invariant($"{Prefix}{resolution}:{index}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static (long Resolution, int Index)? Parse(string? abilityId)
    {
        if (abilityId?.StartsWith(Prefix, StringComparison.Ordinal) != true) return null;
        var parts = abilityId[Prefix.Length..].Split(':');
        return parts.Length == 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolution)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            ? (resolution, index) : null;
    }

    internal static DecisionOption[] Options(int amount) =>
    [
        new("pay", FormattableString.Invariant($"Pay {amount} life")),
        new(DecisionOptions.Decline, "Decline"),
    ];

    /// <summary>The seats asked, in turn order from the active player, skipping players who have lost.</summary>
    internal static List<PlayerId> OrderFromActive(MatchState state)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        return order.Where(player => !state.Player(player).HasLost).ToList();
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ValidateAnyPlayerPay(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var shape = DecisionValidator.Validate(request, answer);
        if (!shape.Success) return shape;
        if (AnyPlayerMayPay.Parse(request.AbilityId) is not { } parsed) return DecisionValidation.Fail("That payment choice is no longer available.");
        var entry = state.Stack.FirstOrDefault(item => item.Resolution.Id.Value == parsed.Resolution);
        if (entry is null || entry.Resolution.Ability.Effects is not [AnyPlayerMayPayEffect effect]) return DecisionValidation.Fail("That payment choice is no longer available.");
        var order = AnyPlayerMayPay.OrderFromActive(state);
        if (parsed.Index < 0 || parsed.Index >= order.Count || order[parsed.Index] != request.Player
            || entry.Resolution.SuspendedDecision != request.Id)
            return DecisionValidation.Fail("That payment choice is no longer available.");
        var amount = effect.AmountFor(state.Player(request.Player));
        var prompt = effect.HalfLife
            ? FormattableString.Invariant($"Pay half your life, rounded up ({amount} life)?")
            : FormattableString.Invariant($"Pay {amount} life?");
        return request.Kind == DecisionKind.ChooseOne && request.Prompt == prompt
            && request.Options.SequenceEqual(AnyPlayerMayPay.Options(amount))
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            ? DecisionValidation.Ok : DecisionValidation.Fail("That payment choice is no longer available.");
    }

    private DecisionValidation ApplyAnyPlayerPay(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = ValidateAnyPlayerPay(state, request, answer);
        if (!validation.Success) return validation;
        var (resolutionId, index) = AnyPlayerMayPay.Parse(request.AbilityId)!.Value;
        var entry = state.Stack.First(item => item.Resolution.Id.Value == resolutionId);
        var effect = (AnyPlayerMayPayEffect)entry.Resolution.Ability.Effects[0];
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        if (answer.SelectedOptionIds is ["pay"])
        {
            var amount = effect.AmountFor(state.Player(request.Player));
            runtime.LoseLife(request.Player, amount);
            runtime.Log(FormattableString.Invariant($"{request.Player} pays {amount} life."));
            if (state.Stack.FirstOrDefault(item => item.Kind == StackItemKind.Spell && item.SourceCard == entry.Resolution.Source) is { } spell
                && !SpellRestrictionRecipe.PreventsCounter(state, spell) && state.Counter(spell.Id))
                runtime.Log($"Countering '{spell.Description}'.");
            state.PopStack();
            CompleteResolution(state, entry, runtime);
            return DecisionValidation.Ok;
        }
        var order = AnyPlayerMayPay.OrderFromActive(state);
        if (index + 1 < order.Count)
        {
            var next = order[index + 1];
            var ctx = new EffectContext(state, entry.Controller, entry.Resolution, runtime);
            effect.Ask(ctx, next, index + 1);
            runtime.Log(FormattableString.Invariant($"{request.Player} declined; asking {next}."));
        }
        else
        {
            state.PopStack();
            CompleteResolution(state, entry, runtime);
        }
        return DecisionValidation.Ok;
    }
}
