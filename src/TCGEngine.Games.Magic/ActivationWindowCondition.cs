// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// \"Activate only during your upkeep / during your turn [, before attackers are declared] / during combat / during the end of
/// combat step / during an opponent's turn\" (CR 602.5d): a window the ability may be activated in, checked before costs are
/// paid like <see cref=\"SorceryTimingCondition\"/>.
/// </summary>
internal sealed partial record ActivationWindowCondition(string Window) : ICondition
{
    [GeneratedRegex(@"\s+Activate (?:this ability )?only (?<when>during your upkeep|during your turn, before attackers are declared|during your turn|during combat|during the end of combat step|during an opponent's turn|during any upkeep step)(?<once> and only once each turn)?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Suffix();

    /// <summary>The ability text without its printed window (a following once-each-turn limit kept as its own sentence).</summary>
    internal static (string Body, ActivationWindowCondition Condition)? Split(string text)
    {
        if (Suffix().Match(text) is not { Success: true } match) return null;
        var body = text[..match.Index] + (match.Groups["once"].Success ? " Activate only once each turn." : string.Empty);
        return (body, new ActivationWindowCondition(match.Groups["when"].Value));
    }

    public bool IsMet(EffectContext context)
    {
        var state = context.State;
        var yours = state.IsActivePlayer(context.Controller);
        var step = (state.PhaseContext as MagicCombatContext)?.Current;
        var combat = state.Phase == nameof(MagicPhase.Combat);
        return Window switch
        {
            "during your upkeep" => yours && state.Phase == nameof(MagicPhase.Upkeep),
            "during any upkeep step" => state.Phase == nameof(MagicPhase.Upkeep),
            "during your turn" => yours,
            "during an opponent's turn" => !yours,
            "during your turn, before attackers are declared" => yours
                && (state.Phase is nameof(MagicPhase.Upkeep) or nameof(MagicPhase.Draw) or nameof(MagicPhase.PrecombatMain)
                    || combat && step is CombatStep.BeginningOfCombatPriority or CombatStep.ChooseDefendingPlayer),
            "during combat" => combat,
            "during the end of combat step" => combat && step == CombatStep.EndOfCombatPriority,
            _ => false,
        };
    }

    public string Describe() => "it is " + Window["during ".Length..];
}

/// <summary>
/// "Activate only if seven or more cards are in your graveyard" (CR 602.5b): a condition on activating, read by the static
/// condition reader (StaticCreatureGrants.ReadCondition) and checked on the source as the ability is activated.
/// </summary>
internal sealed partial class ActivateOnlyIfCondition(string condition, Func<MatchState, CardInstance, bool> holds) : ICondition
{
    [GeneratedRegex(@"\s+Activate (?:this ability )?only if (?<cond>[^.]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Suffix();

    internal string Condition { get; } = condition;

    internal static (string Body, ActivateOnlyIfCondition Condition)? Split(string text, string cardName)
    {
        if (Suffix().Match(text) is not { Success: true } match) return null;
        var condition = match.Groups["cond"].Value;
        // "this land entered this turn or if you control a basic land": either part holds.
        var parts = condition.Split(" or if ", StringSplitOptions.TrimEntries).Select(part => Part(part, cardName)).ToArray();
        if (parts.Any(part => part is null)) return null;
        Func<MatchState, CardInstance, bool> holds = parts.Length == 1 ? parts[0]! : (state, source) => parts.Any(part => part!(state, source));
        return (text[..match.Index], new ActivateOnlyIfCondition(condition, holds));
    }

    private static Func<MatchState, CardInstance, bool>? Part(string condition, string cardName)
    {
        // "this land entered this turn": the entry mark (MagicRules marks permanents whose text asks this).
        if (condition is "this land entered this turn" or "this creature entered this turn" or "this permanent entered this turn"
            || condition == cardName + " entered this turn")
            return (state, source) => PowerUpCostReduction.Entered(state, source);
        if (MorbidActivation.Read(condition) is { } morbid) return morbid;
        return InterveningIfGate.ReadStateCondition(condition, cardName);
    }

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && holds(context.State, source);

    public string Describe() => Condition;
}
