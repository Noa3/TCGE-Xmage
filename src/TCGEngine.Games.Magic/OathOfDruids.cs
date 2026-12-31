// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Oath of Druids: "At the beginning of each player's upkeep, that player chooses target player
/// who controls more creatures than they do and is their opponent. The first player may reveal
/// cards from the top of their library until they reveal a creature card. If they do, that
/// player puts that card onto the battlefield and all other cards revealed this way into their
/// graveyard." (The Commander 2016 printing spells it "on to the battlefield".) A sequential
/// dispatcher process: the upkeep player (the event player) chooses the target, then may reveal
/// until a creature card, which enters the battlefield under their control while the other
/// revealed cards go to their graveyard.</summary>
internal static class OathOfDruidsRecipe
{
    internal const string Name = "Oath of Druids";
    private const string TriggerSuffix = ":oath_upkeep";

    private const string Head = "At the beginning of each player's upkeep, that player chooses target player who controls more creatures than they do and is their opponent. The first player may reveal cards from the top of their library until they reveal a creature card. If they do, that player puts that card onto the battlefield and all other cards revealed this way into their graveyard.";
    private const string AltHead = "At the beginning of each player's upkeep, that player chooses target player who controls more creatures than they do and is their opponent. The first player may reveal cards from the top of their library until they reveal a creature card. If they do, that player puts that card on to the battlefield and all other cards revealed this way into their graveyard.";

    private static bool Matches(CardDefinition card) =>
        card.Name == Name && card.Types.Contains(MagicCardTypes.Enchantment)
        && (card.OracleText == Head || card.OracleText == AltHead) && card.OracleText == card.RulesText;

    private static bool Matches(XmageCard card) =>
        card.Name == Name && card.Types.Contains(MagicCardTypes.Enchantment)
        && (card.OracleText == Head || card.OracleText == AltHead);

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card)
            ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnTurnStart, [], [],
                [new OathOfDruidsEffect()], card.OracleText, step: nameof(MagicPhase.Upkeep))], [], [])
            : new([], [card.OracleText], []);

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        Matches(definition)
        && ability is { Id: var id, Trigger: TriggerType.OnTurnStart, Step: nameof(MagicPhase.Upkeep),
            Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true,
            Effects: [OathOfDruidsEffect] }
        && id == definition.Id + TriggerSuffix && ability.Text == definition.OracleText;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        Matches(card) && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility ability] && Supports(card, ability);
}

internal sealed class OathOfDruidsEffect : EffectComponent, IEventPlayerEffect
{
    public override string Id => "magic:oath-of-druids-process";
    public override string Describe() =>
        "the upkeep player chooses an opponent with more creatures; they may reveal until a creature card, which enters the battlefield";

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.EventController is not { Player.IsValid: true } witness
            || !context.State.TryGetPlayer(witness.Player, out var upkeepPlayer) || upkeepPlayer.HasLost)
            return;
        var options = OathProcess.LegalTargets(context.State, witness.Player);
        if (options.Length == 0)
        {
            context.Log("No opponent controls more creatures; nothing happens.");
            return;
        }
        context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), witness.Player,
            DecisionKind.ChooseOne, OathProcess.TargetPrompt, options, 1, 1,
            OathProcess.TargetKey(context.Resolution.Id)));
    }
}

internal static class OathProcess
{
    internal const string Prefix = "magic.oath-of-druids:";
    internal const string TargetPrompt =
        "Choose a target player who controls more creatures than you and is your opponent.";
    internal const string RevealPrompt =
        "Reveal cards from the top of your library until you reveal a creature card?";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string TargetKey(AbilityInstanceId resolution) => KeyPrefix(resolution) + "target";

    internal static string RevealKey(AbilityInstanceId resolution, PlayerId target) =>
        FormattableString.Invariant($"{KeyPrefix(resolution)}reveal:{target.Value}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static int CreatureCount(MatchState state, PlayerId player) =>
        state.Battlefields.Count(card => card.Controller == player
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature));

    internal static DecisionOption[] LegalTargets(MatchState state, PlayerId upkeepPlayer)
    {
        var mine = CreatureCount(state, upkeepPlayer);
        return
        [
            .. state.OpponentsOf(upkeepPlayer)
                .Where(opponent => !opponent.HasLost && CreatureCount(state, opponent.Id) > mine)
                .Select(opponent => new DecisionOption($"player:{opponent.Id.Value}", opponent.Id.ToString())),
        ];
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyOathOfDruids(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Oath of Druids choice is no longer available.";
        var key = request.AbilityId!.Substring(OathProcess.Prefix.Length).Split(':');
        if (key.Length < 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId))
            return DecisionValidation.Fail(unavailable);
        var entry = state.Stack.LastOrDefault(candidate => candidate.Resolution.Id.Value == resolutionId);
        if (entry is null) return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return key[1] switch
        {
            "target" => ApplyOathTarget(state, request, answer, runtime, entry),
            "reveal" => ApplyOathReveal(state, request, answer, runtime, entry, key),
            _ => DecisionValidation.Fail(unavailable),
        };
    }

    private DecisionValidation ApplyOathTarget(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry)
    {
        const string unavailable = "That Oath of Druids choice is no longer available.";
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var expected = OathProcess.LegalTargets(state, request.Player);
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != OathProcess.TargetPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || expected.Length == 0 || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        var target = new PlayerId(int.Parse(answer.SelectedOptionIds[0]["player:".Length..], CultureInfo.InvariantCulture));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), request.Player, DecisionKind.ChooseOne,
            OathProcess.RevealPrompt,
            [new DecisionOption("yes", "Reveal cards"), new DecisionOption("no", "Don't reveal")], 1, 1,
            OathProcess.RevealKey(entry.Resolution.Id, target)));
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyOathReveal(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry, string[] key)
    {
        const string unavailable = "That Oath of Druids choice is no longer available.";
        if (key.Length != 3
            || !long.TryParse(key[2], NumberStyles.None, CultureInfo.InvariantCulture, out _))
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != OathProcess.RevealPrompt
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual([
                new DecisionOption("yes", "Reveal cards"), new DecisionOption("no", "Don't reveal")]))
            return DecisionValidation.Fail(unavailable);

        if (answer.SelectedOptionIds[0] == "yes")
        {
            var revealed = new List<CardInstanceId>();
            CardInstanceId creature = default;
            foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Library, request.Player)).Order.ToArray())
            {
                revealed.Add(id);
                if (state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
                {
                    creature = id;
                    break;
                }
            }
            if (revealed.Count > 0)
                runtime.Log($"{request.Player} reveals: {string.Join(", ", revealed.Select(id => state.Cards.GetDefinition(id).Name))}.");
            foreach (var id in revealed)
            {
                var owner = state.Cards.Get(id).Owner;
                runtime.MoveCard(id, id == creature
                    ? ZoneId.Battlefield
                    : ZoneId.Of(ZoneKind.Graveyard, owner));
            }
            if (creature.IsValid)
                runtime.Log($"{state.Cards.GetDefinition(creature).Name} enters the battlefield.");
        }
        FinishOath(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private void FinishOath(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        state.RemoveFromStack(entry.Id);
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is OathOfDruidsEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
    }
}
