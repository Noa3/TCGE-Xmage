// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "target creature an opponent controls attacks during its controller's next combat phase if able" (Trench Behemoth): an attack
/// requirement (CR 508.1d) for one combat. The creature is marked with the turn of its controller's next combat phase: the turn in
/// progress when its controller is active and combat has not begun yet, otherwise that player's next turn (DelayedTurns). On that
/// turn MagicRules.RequiresAttackDeclaration counts it with the other "attacks each combat if able" requirements; a requirement
/// whose turn has passed does nothing and is pruned when the creature is marked again.
/// </summary>
internal static partial class NextCombatAttack
{
    internal const string Kind = "magic.attacks-next-combat";

    [GeneratedRegex(@"\Atarget (?<subject>[a-z ]+?) attacks during its controller's next combat phase if able\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Sentence();

    /// <summary>The target phrase of the clause (lower case, no period), or null.</summary>
    internal static string? ReadSubject(string clause) =>
        Sentence().Match(clause.Trim().TrimEnd('.')) is { Success: true } match ? match.Groups["subject"].Value : null;

    internal static int DueTurn(MatchState state, PlayerId controller) =>
        state.ActivePlayer == controller && state.Phase is nameof(MagicPhase.Untap) or nameof(MagicPhase.Upkeep) or nameof(MagicPhase.Draw) or nameof(MagicPhase.PrecombatMain)
            ? state.TurnNumber
            : DelayedTurns.NextTurnNumberOf(state, controller);

    internal static void Mark(MatchState state, CardInstance creature)
    {
        creature.TurnBound.RemoveAll(entry => entry.Kind == Kind && entry.ExpiresOnTurn < state.TurnNumber);
        var mark = new TurnBoundEffect(Kind, null, DueTurn(state, creature.Controller));
        if (!creature.TurnBound.Contains(mark)) creature.TurnBound.Add(mark);
    }

    internal static bool Requires(MatchState state, CardInstance creature) =>
        creature.TurnBound.Count != 0 && state.ActivePlayer == creature.Controller
        && creature.TurnBound.Any(entry => entry.Kind == Kind && entry.ExpiresOnTurn == state.TurnNumber);
}

internal sealed class AttacksNextCombatEffect : EffectComponent
{
    public override string Id => "attacks-next-combat";

    public override string Describe() => "target creature attacks during its controller's next combat phase if able";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } creature)
        {
            NextCombatAttack.Mark(context.State, creature);
            context.Log($"{context.State.Cards.GetDefinition(creature.Id).Name} attacks during its controller's next combat phase if able.");
        }
    }
}
