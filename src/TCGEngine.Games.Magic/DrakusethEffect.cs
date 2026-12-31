// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever Drakuseth, Maw of Flames attacks, it deals 4 damage to any target and 3 damage
/// to each of up to two other targets." A sequential dispatcher process (the Telling Time
/// pattern): choose the 4-damage target, then up to two other distinct targets for 3 each,
/// dealing as each answer lands. Progress rides in the question keys.
/// </summary>
internal sealed class DrakusethEffect : EffectComponent
{
    public override string Id => "magic:drakuseth-process";
    public override string Describe() => "deal 4 damage to any target and 3 damage to each of up to two other targets";

    public override void Resolve(EffectContext context)
    {
        Drakuseth.Ask(context.State, context.Runtime, context.Resolution.Id, context.Controller, 0, "0", "0");
    }
}

internal static partial class Drakuseth
{
    internal const string Prefix = "magic.drakuseth:";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static string PromptFor(int stage) => stage switch
    {
        0 => "Choose a target to deal 4 damage to.",
        _ => "Choose another target to deal 3 damage to, or decline.",
    };

    internal static DecisionOption[] TargetOptions(MatchState state, PlayerId controller, IReadOnlyList<string> excluded)
    {
        var spec = new DamageTargetSpec();
        var options = new List<DecisionOption>();
        foreach (var id in spec.GetLegalTargets(state, controller))
        {
            var code = FormattableString.Invariant($"c{id.Value}");
            if (!excluded.Contains(code)) options.Add(new DecisionOption(code, state.Cards.GetDefinition(id).Name, id));
        }
        foreach (var player in spec.GetLegalPlayerTargets(state, controller))
        {
            var code = FormattableString.Invariant($"p{player.Value}");
            if (!excluded.Contains(code)) options.Add(new DecisionOption(code, state.Player(player).DisplayName));
        }
        return options.ToArray();
    }

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution, PlayerId controller,
        int stage, string first, string second)
    {
        var excluded = new[] { first, second }.Where(code => code != "0").ToArray();
        var options = TargetOptions(state, controller, excluded);
        if (stage > 0) options = [.. options, new DecisionOption(DecisionOptions.Decline, "No more targets")];
        if (options.Length == 0 || stage > 0 && options.Length == 1) return;
        var key = FormattableString.Invariant($"{Prefix}{resolution.Value}:{stage}:{first}:{second}");
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), controller, DecisionKind.ChooseOne,
            PromptFor(stage), options, 1, 1, key));
    }
}

internal static partial class DrakusethTriggers
{
    [GeneratedRegex(@"\AWhenever (?<who>.+?) attacks, it deals 4 damage to any target and 3 damage to each of up to two other targets\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (Sentence().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != card.Name && who != "this creature"
            && !(card.Name.Contains(',') && who == card.Name[..card.Name.IndexOf(',')])) return null;
        return new TriggeredAbility(id, $"Whenever {who} attacks", TriggerType.OnAttacks, [], [],
            [new DrakusethEffect()], text, [new BattleCryRecipe.SelfDeclaredAttackCondition()],
            needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition], Effects: [DrakusethEffect] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { } again && again.Text == ability.Text
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDrakuseth(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Drakuseth choice is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(Drakuseth.Prefix.Length).Split(':');
        if (key.Length != 4
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var stage)
            || !(key[2] is "0" || key[2].StartsWith('c') || key[2].StartsWith('p'))
            || !(key[3] is "0" || key[3].StartsWith('c') || key[3].StartsWith('p'))
            || stage is < 0 or > 2
            || entry.Resolution.Id.Value != resolutionId
            || request.Player != entry.Controller)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var excluded = new[] { key[2], key[3] }.Where(code => code != "0").ToArray();
        var expected = Drakuseth.TargetOptions(state, request.Player, excluded);
        if (stage > 0) expected = [.. expected, new DecisionOption(DecisionOptions.Decline, "No more targets")];
        if (request.Kind != DecisionKind.ChooseOne || request.Prompt != Drakuseth.PromptFor(stage)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(expected))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var chosen = answer.SelectedOptionIds[0];

        void Complete()
        {
            state.PopStack();
            var program = entry.Resolution.Ability.Effects;
            var index = -1;
            for (var i = 0; i < program.Count; i++)
                if (program[i] is DrakusethEffect) { index = i; break; }
            var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
            if (remaining.Length > 0)
                ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
            else
                CompleteResolution(state, entry, runtime);
        }

        void Deal(string code, int amount)
        {
            if (code.StartsWith('c') && long.TryParse(code[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var cardId))
            {
                var target = new CardInstanceId(cardId);
                if (state.Cards.TryGet(target) is { } card)
                {
                    var dealt = DealSourceDamageToPermanent(state, runtime, entry.SourceCard, target, amount, "deals damage", preventable: true);
                    if (dealt > 0) runtime.Log($"Deal {dealt} damage to {MagicCardNames.Name(state, card)}.");
                }
            }
            else if (code.StartsWith('p') && int.TryParse(code[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var playerId))
            {
                var player = new PlayerId(playerId);
                if (state.TryGetPlayer(player, out var damaged) && !damaged.HasLost)
                    runtime.DealDamageToPlayer(new PlayerDamage(entry.SourceCard, entry.Controller, player, amount));
            }
        }

        switch (stage)
        {
            case 0:
                Deal(chosen, 4);
                Drakuseth.Ask(state, runtime, entry.Resolution.Id, request.Player, 1, chosen, "0");
                if (state.PendingDecisions.Any(q => q.AbilityId == FormattableString.Invariant($"{Drakuseth.Prefix}{resolutionId}:1:{chosen}:0")))
                    return DecisionValidation.Ok;
                Complete();
                return DecisionValidation.Ok;
            case 1:
                if (chosen == DecisionOptions.Decline) { Complete(); return DecisionValidation.Ok; }
                Deal(chosen, 3);
                Drakuseth.Ask(state, runtime, entry.Resolution.Id, request.Player, 2, key[2], chosen);
                if (state.PendingDecisions.Any(q => q.AbilityId == FormattableString.Invariant($"{Drakuseth.Prefix}{resolutionId}:2:{key[2]}:{chosen}")))
                    return DecisionValidation.Ok;
                Complete();
                return DecisionValidation.Ok;
            default:
                if (chosen != DecisionOptions.Decline) Deal(chosen, 3);
                Complete();
                return DecisionValidation.Ok;
        }
    }
}
