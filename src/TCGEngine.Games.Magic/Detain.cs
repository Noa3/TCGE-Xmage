// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Detain (CR 701.35a): "Until your next turn, that permanent can't attack or block and its activated abilities can't be
/// activated." The detaining player's next turn is fixed as the instruction resolves (<see cref="DelayedTurns"/>), the mark
/// is turn-stamped on the permanent (so it survives save/restore and replay) and lapses as that turn begins.
/// <list type="bullet">
/// <item>Attack and block declarations refuse a detained creature (MagicRules' attack validation and blocker filter).</item>
/// <item>Its activated abilities, mana abilities included, are not available (MagicRules.GetCurrentActivatedAbilities).</item>
/// <item>A permanent that is detained again keeps one mark with the later expiry (the restrictions do not stack).</item>
/// </list>
/// </summary>
internal static class Detain
{
    internal const string Kind = "magic.detained";

    /// <summary>Whether the permanent is detained now.</summary>
    internal static bool Is(MatchState state, CardInstance card) =>
        card.TurnBound.Count != 0
        && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn is { } last && last >= state.TurnNumber);

    internal static void Apply(MatchState state, IEffectRuntime runtime, PlayerId detainer, CardInstance target)
    {
        var last = DelayedTurns.NextTurnNumberOf(state, detainer) - 1;
        var held = target.TurnBound.Where(effect => effect.Kind == Kind).Select(effect => effect.ExpiresOnTurn ?? 0).DefaultIfEmpty(0).Max();
        target.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, Math.Max(last, held)));
        runtime.Log($"{state.Cards.GetDefinition(target.Id).Name} is detained.");
    }
}

/// <summary>"detain target creature an opponent controls" (CR 701.35a): the target is detained until its detainer's next turn.</summary>
internal sealed class DetainTargetEffect : EffectComponent
{
    public override string Id => "magic.detain-target";
    public override string Describe() => "detain the target (until your next turn it can't attack or block and its activated abilities can't be activated)";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        Detain.Apply(context.State, context.Runtime, context.Controller, target);
    }
}
