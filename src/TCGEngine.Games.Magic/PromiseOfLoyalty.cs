// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each player puts a vow counter on a creature they control and sacrifices the rest. Each of
/// those creatures can't attack you or planeswalkers you control for as long as it has a vow
/// counter on it." (Promise of Loyalty): every player chooses one of their creatures to keep
/// (a standard ChooseCard question per player, in turn order, answers independent like the
/// sacrifice edicts); the kept creature gains a vow counter and the caster stamp, the rest
/// are sacrificed. The stamp is permanent; the attack restriction itself is gated on the vow
/// counter still being there, as printed.
/// </summary>
internal sealed class PromiseOfLoyaltyEffect : EffectComponent
{
    internal const string VowKind = "magic.vow-no-attack";
    private const string ChoicePrefix = "magic.promise-of-loyalty:";

    public override string Id => "promise-of-loyalty";
    public override string Describe() => "each player puts a vow counter on a creature they control and sacrifices the rest; those creatures can't attack you or planeswalkers you control while they have a vow counter";

    private static string KeyFor(AbilityInstanceId resolution, PlayerId caster) =>
        FormattableString.Invariant($"{ChoicePrefix}{resolution.Value}:{caster.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ChoicePrefix, StringComparison.Ordinal) == true;

    internal static PlayerId? CasterOf(DecisionRequest request) =>
        request.AbilityId is { } key && int.TryParse(key.AsSpan(key.LastIndexOf(':') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var caster)
            ? new PlayerId(caster) : null;

    /// <summary>Creatures the deciding player may keep, in battlefield order.</summary>
    internal static CardInstance[] CreaturesOf(MatchState state, PlayerId player) =>
        state.Battlefields.Where(card => card.Controller == player
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)).ToArray();

    private static DecisionOption[] OptionsFor(MatchState state, PlayerId player) =>
        CreaturesOf(state, player)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                card.IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(card.Id).Name, card.Id))
            .ToArray();

    public override void Resolve(EffectContext ctx)
    {
        var state = ctx.State;
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        foreach (var player in order)
        {
            if (player == PlayerId.None || state.Player(player).HasLost) continue;
            var creatures = CreaturesOf(state, player);
            if (creatures.Length == 0) continue;
            if (creatures.Length == 1)
            {
                Keep(state, ctx.Runtime, ctx.Controller, player, creatures[0].Id, creatures.Select(card => card.Id).ToArray());
                continue;
            }
            ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), player, DecisionKind.ChooseCard,
                "Choose a creature to keep.", OptionsFor(state, player), 1, 1, KeyFor(ctx.Resolution.Id, ctx.Controller)));
        }
        ctx.Log($"{ctx.Controller} asks each player to keep one creature under a vow.");
    }

    /// <summary>Stamps the kept creature, puts its vow counter on it and sacrifices the rest.</summary>
    internal static void Keep(MatchState state, IEffectRuntime runtime, PlayerId caster, PlayerId player,
        CardInstanceId chosen, IReadOnlyList<CardInstanceId> creatures)
    {
        if (state.Cards.TryGet(chosen) is { Zone.Kind: ZoneKind.Battlefield } kept)
        {
            var stamp = new TurnBoundEffect(VowKind, caster.Value.ToString(CultureInfo.InvariantCulture), int.MaxValue);
            if (!kept.TurnBound.Contains(stamp)) kept.TurnBound.Add(stamp);
            runtime.AddCounter(chosen, "vow", 1);
            runtime.Log($"{state.Cards.GetDefinition(chosen).Name} gains a vow counter.");
        }
        var rest = creatures.Where(id => id != chosen).ToArray();
        if (rest.Length == 1) Sacrifices.One(runtime, rest[0]);
        else if (rest.Length > 1) Sacrifices.Together(runtime, rest);
    }

    /// <summary>Whether the vow on this attacker forbids attacking this defender (player or planeswalker controller).</summary>
    internal static bool VowForbidsAttack(CardInstance attacker, PlayerId defender) =>
        attacker.CounterTotal("vow") > 0
        && attacker.TurnBound.Any(effect => effect.Kind == VowKind
            && effect.Keyword == defender.Value.ToString(CultureInfo.InvariantCulture));
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyPromiseOfLoyaltyChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (PromiseOfLoyaltyEffect.CasterOf(request) is not { } caster)
            return DecisionValidation.Fail("That vow choice is no longer available.");
        var chosen = request.Options.Single(option => option.Id == answer.SelectedOptionIds[0]).Card!.Value;
        var creatures = PromiseOfLoyaltyEffect.CreaturesOf(state, request.Player);
        if (!creatures.Any(card => card.Id == chosen))
            return DecisionValidation.Fail("That creature is no longer available to keep.");
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        PromiseOfLoyaltyEffect.Keep(state, runtime, caster, request.Player, chosen,
            creatures.Select(card => card.Id).ToArray());
        return DecisionValidation.Ok;
    }
}
