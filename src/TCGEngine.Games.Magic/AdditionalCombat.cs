// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "After this main phase, there is an additional combat phase followed by an additional main phase." (CR 500.8, 505.1a): the
/// active player's pending extra combats, kept as a player resource (snapshot-safe). MagicRules.AdvancePhase turns the end of the
/// postcombat main phase into another combat phase and main phase while one is pending. A pending extra combat created during the
/// first main phase is taken after the turn's regular combat (the number of combats and main phases is the printed one).
/// </summary>
internal static partial class AdditionalCombat
{
    internal const string Key = "magic.additional-combats";

    [GeneratedRegex(@"\Aafter this (?:(?:main|combat) )?phase, there is an additional combat phase(?: followed by an additional main phase)?\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Clause();

    internal static bool IsClause(string clause) => Clause().IsMatch(clause);

    internal static int Pending(MatchState state) => state.Player(state.ActivePlayer).Resources[Key];
}

internal sealed class AdditionalCombatEffect : EffectComponent
{
    public override string Id => "additional-combat";
    public override string Describe() => "after this phase, there is an additional combat phase followed by an additional main phase";

    public override void Resolve(EffectContext ctx)
    {
        // CR 500.8: only the active player's turn gets the phases (on another player's turn the instruction does nothing).
        // CR 805.8: with shared team turns the player's team takes them; the turn's seat of record holds the count.
        if (!ctx.State.IsActivePlayer(ctx.Controller)) return;
        ctx.State.Player(ctx.State.ActivePlayer).Resources.Add(AdditionalCombat.Key, 1);
        ctx.Log($"{ctx.Controller} gets an additional combat phase this turn.");
    }
}

/// <summary>"Untap all creatures that attacked this turn." (Relentless Assault).</summary>
internal sealed class UntapAttackedCreaturesEffect : EffectComponent
{
    public override string Id => "untap-attacked-this-turn";
    public override string Describe() => "untap all creatures that attacked this turn";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var card in ctx.State.Battlefields.Where(card => card.IsTapped
                     && card.TurnBound.Any(effect => effect.Kind == AttackedThisTurnCondition.Kind && effect.ExpiresOnTurn == ctx.State.TurnNumber)).ToArray())
            ctx.Runtime.Untap(card.Id);
    }
}

/// <summary>"Untap all attacking creatures." (Scourge of the Throne / Hellkite Charger).</summary>
internal sealed class UntapAttackingCreaturesEffect : EffectComponent
{
    public override string Id => "untap-attacking-creatures";
    public override string Describe() => "untap all attacking creatures";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var card in ctx.State.Battlefields.Where(card => card.IsTapped && card.IsAttacking).ToArray())
            ctx.Runtime.Untap(card.Id);
    }
}
