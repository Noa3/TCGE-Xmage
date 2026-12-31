// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "For each player, you choose from among the permanents that player controls an artifact, a
/// creature, an enchantment, and a planeswalker. Then each player sacrifices all other
/// nonland permanents they control." (Tragic Arrogance): the caster makes one keep-choice
/// per player (the Promise of Loyalty question shape, routed answers); a selection is legal
/// when its permanents can be assigned to distinct categories they satisfy, at most one per
/// category. Lands are never sacrificed this way. Each answer sacrifices that player's other
/// nonland permanents as it is given.
/// </summary>
internal sealed class TragicArroganceEffect : EffectComponent
{
    private const string ChoicePrefix = "magic.tragic-arrogance:";
    private static readonly string[] Categories = ["Artifact", "Creature", "Enchantment", "Planeswalker"];

    public override string Id => "tragic-arrogance";
    public override string Describe() => "choose an artifact, a creature, an enchantment and a planeswalker for each player; each player sacrifices all other nonland permanents they control";

    private static string KeyFor(AbilityInstanceId resolution, PlayerId player) =>
        FormattableString.Invariant($"{ChoicePrefix}{resolution.Value}:{player.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(ChoicePrefix, StringComparison.Ordinal) == true;

    /// <summary>Nonland permanents of this player that could fill a category slot.</summary>
    internal static CardInstance[] Eligible(MatchState state, PlayerId player) =>
        state.Battlefields.Where(card => card.Controller == player
            && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
            && Categories.Any(category => MagicRules.HasCurrentType(state, card.Id, category))).ToArray();

    private static int CategoriesPresent(MatchState state, IReadOnlyList<CardInstance> permanents) =>
        Categories.Count(category => permanents.Any(card => MagicRules.HasCurrentType(state, card.Id, category)));

    /// <summary>Whether these permanents can be assigned to distinct categories they satisfy.</summary>
    internal static bool Assignable(MatchState state, IReadOnlyList<CardInstanceId> selected)
    {
        var options = selected
            .Select(id => Categories.Where(category => MagicRules.HasCurrentType(state, id, category)).ToArray())
            .ToArray();
        return Assign(0, new HashSet<string>());
        bool Assign(int index, HashSet<string> used)
        {
            if (index == options.Length) return true;
            foreach (var category in options[index])
            {
                if (!used.Add(category)) continue;
                if (Assign(index + 1, used)) return true;
                used.Remove(category);
            }
            return false;
        }
    }

    public override void Resolve(EffectContext ctx)
    {
        var state = ctx.State;
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(state.ActivePlayer);
        if (start > 0) order = [.. order.Skip(start), .. order.Take(start)];
        foreach (var player in order)
        {
            if (player == PlayerId.None || state.Player(player).HasLost) continue;
            var eligible = Eligible(state, player);
            if (eligible.Length == 0) continue;
            if (Assignable(state, eligible.Select(card => card.Id).ToArray()))
                continue; // Everything fits a distinct category: nothing is sacrificed.
            var options = eligible
                .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                    card.IsFaceDown ? "Face-down permanent" : state.Cards.GetDefinition(card.Id).Name, card.Id))
                .ToArray();
            ctx.Runtime.CreateDecision(new DecisionRequest(ctx.Runtime.NewDecisionId(), ctx.Controller, DecisionKind.ChooseCard,
                FormattableString.Invariant($"For {player}, choose an artifact, a creature, an enchantment and a planeswalker to keep."),
                options, 0, CategoriesPresent(state, eligible), KeyFor(ctx.Resolution.Id, player)));
        }
        ctx.Log($"{ctx.Controller} chooses what each player keeps.");
    }

    /// <summary>Sacrifices this player's nonland permanents that were not kept.</summary>
    internal static void SacrificeRest(MatchState state, IEffectRuntime runtime, PlayerId player, IReadOnlyList<CardInstanceId> kept)
    {
        var rest = state.Battlefields
            .Where(card => card.Controller == player && !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
                && !kept.Contains(card.Id))
            .Select(card => card.Id).ToArray();
        if (rest.Length == 1) Sacrifices.One(runtime, rest[0]);
        else if (rest.Length > 1) Sacrifices.Together(runtime, rest);
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyTragicArroganceChoice(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var abilityId = request.AbilityId!;
        var playerText = abilityId.Substring(abilityId.LastIndexOf(':') + 1);
        if (!int.TryParse(playerText, NumberStyles.None, CultureInfo.InvariantCulture, out var playerId))
            return DecisionValidation.Fail("That choice is no longer available.");
        var player = new PlayerId(playerId);
        var kept = answer.SelectedOptionIds
            .Select(optionId => request.Options.Single(option => option.Id == optionId).Card!.Value).ToArray();
        var eligible = TragicArroganceEffect.Eligible(state, player).Select(card => card.Id).ToHashSet();
        if (kept.Any(id => !eligible.Contains(id)) || !TragicArroganceEffect.Assignable(state, kept))
            return DecisionValidation.Fail("Choose at most one artifact, one creature, one enchantment and one planeswalker.");
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        TragicArroganceEffect.SacrificeRest(state, runtime, player, kept);
        return DecisionValidation.Ok;
    }
}
