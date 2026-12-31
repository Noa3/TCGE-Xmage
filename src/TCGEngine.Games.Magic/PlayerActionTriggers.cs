// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever you scry, <body>", "Whenever you surveil, <body>" and "Whenever you scry or surveil, <body>": battlefield triggers on
/// a keyword action the controller performed (CR 701.22, 701.25), reported by the effect that performed it
/// (IEffectRuntime.ReportPlayerAction) and collected by MagicRules.OnPlayerAction.
/// </summary>
internal static partial class PlayerActionTriggers
{
    [GeneratedRegex(@"\A(?<head>Whenever you (?<acts>scry or surveil|surveil or scry|scry|surveil|commit a crime|exert a creature|proliferate|expend [1-9]\d?)), (?<body>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (Line().Match(line.Trim()) is not { Success: true } match) return null;
        ICondition[] conditions = [new PlayerActionCondition(ActionsOf(match.Groups["acts"].Value))];
        if (ExactTriggerBody.Read(match.Groups["body"].Value, card.Name) is { Count: > 0 } effects)
            return new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnPlayerAction, [], [], effects,
                line.Trim(), conditions, needsOnBattlefield: true, step: "");
        return TargetedTriggerBody.Read(match.Groups["body"].Value, card.Name) is { } targeted
            ? TargetedTriggerBody.Expand(new TriggeredAbility($"{card.Id}:event{index}", match.Groups["head"].Value, TriggerType.OnPlayerAction,
                [], [], [targeted], line.Trim(), conditions, needsOnBattlefield: true, step: ""))
            : null;
    }

    private static string[] ActionsOf(string acts) =>
        acts == "commit a crime" ? [Crime] : acts == "exert a creature" ? [Exert.Action] : acts.Split(" or ");

    /// <summary>The keyword action "commit a crime" (CR 700.13), reported by MagicRules.DetectCrimes.</summary>
    internal const string Crime = "crime";

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnPlayerAction, NeedsOnBattlefield: true, Costs.Count: 0, Step.Length: 0, Conditions: [PlayerActionCondition] }
        && (ability.Targets.Count > 0 ? TargetedTriggerBody.Supports(definition, ability)
            : definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text || TriggerOncePerTurn.Split(field.Trim()) == ability.Text)
            && Line().Match(ability.Text) is { Success: true } match
            && ExactTriggerBody.Matches(match.Groups["body"].Value, definition.Name, ability.Effects));
}

/// <summary>The controller performed one of the named keyword actions (the event names it; this is only the filter).</summary>
internal sealed class PlayerActionCondition(IReadOnlyList<string> actions) : ICondition
{
    internal IReadOnlyList<string> Actions { get; } = actions;
    public bool IsMet(EffectContext context) => true;
    public string Describe() => $"you {string.Join(" or ", Actions)}";
}

public sealed partial class MagicRules
{
    private const string CrimeCheckedKey = "magic.crime-checked";

    /// <summary>
    /// CR 700.13: a player commits a crime as they cast a spell, activate an ability or put a triggered ability on the stack
    /// that targets an opponent, anything an opponent controls or a card in an opponent's graveyard. Checked before priority
    /// for stack objects newer than the controller's mark, and only while a permanent watches for crimes; the first check
    /// with a watcher only sets the mark (objects put on the stack before it are not its business).
    /// </summary>
    private void DetectCrimes(MatchState state, IEffectRuntime runtime)
    {
        if (state.Stack.Count == 0 || !state.Battlefields.Any(card => !card.IsFaceDown
                && state.Cards.GetDefinition(card.Id).OracleText.Contains("commit a crime", StringComparison.Ordinal))) return;
        foreach (var entry in state.Stack.ToArray())
        {
            if (!state.TryGetPlayer(entry.Controller, out var player)) continue;
            var known = player.Resources.Amounts.ContainsKey(CrimeCheckedKey);
            if (known && entry.Id.Value <= player.Resources[CrimeCheckedKey]) continue;
            player.Resources.Set(CrimeCheckedKey, (int)Math.Min(int.MaxValue, Math.Max(entry.Id.Value, player.Resources[CrimeCheckedKey])));
            if (known && IsCrime(state, entry)) OnPlayerAction(state, entry.Controller, PlayerActionTriggers.Crime, runtime);
        }
    }

    private static bool IsCrime(MatchState state, StackEntry entry)
    {
        var you = entry.Controller;
        bool Opponent(PlayerId other) => other != you && state.OpponentsOf(you).Any(opponent => opponent.Id == other);
        return entry.Resolution.PlayerTargets.Any(Opponent)
            || entry.Resolution.Targets.Any(id => state.Cards.TryGet(id) is { } card
                && (card.Zone.Kind is ZoneKind.Battlefield or ZoneKind.Stack && Opponent(card.Controller)
                    || card.Zone.Kind == ZoneKind.Graveyard && Opponent(card.Owner)))
            || entry.Resolution.StackTargets.Any(id => state.Stack.FirstOrDefault(item => item.Id == id) is { } target && Opponent(target.Controller));
    }

    public void OnPlayerAction(MatchState state, PlayerId player, string action, IEffectRuntime runtime)
    {
        foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnPlayerAction, $"{player} performed {action}.",
                     controller: player, include: (definition, ability) => PlayerActionTriggers.Supports(definition, ability)
                         && ability.Conditions is [PlayerActionCondition watched] && watched.Actions.Contains(action, StringComparer.Ordinal)))
        {
            _waitingTriggers.Add(pending);
            runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
        }
    }
}
