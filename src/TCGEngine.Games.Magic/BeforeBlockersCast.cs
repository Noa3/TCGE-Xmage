// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Cast ~ only during combat before blockers are declared." (Panic, Gorilla War Cry, Disharmony):
/// a casting restriction, not a spell instruction. The line drops out of the spell's program text
/// (Flashback.SpellText) and the window is enforced in ValidatePlayCard; the combat steps before
/// declare-blockers are the beginning-of-combat priority window and the post-declaration window.
/// </summary>
internal static partial class BeforeBlockersCast
{
    [GeneratedRegex(@"\ACast (?<who>.+?) (?:only during your turn and )?only during combat before blockers are declared\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line, string name) =>
        // Blaze of Glory's Alpha printing is owned by its exact recipe, which matches the full
        // printed text including this line; stripping it here would break that match.
        name.Length > 0 && Line().Match(line.Trim()) is { Success: true } match
        && match.Groups["who"].Value == name && match.Groups["who"].Value != BlazeOfGloryRecipe.Name;

    internal static bool HasRestriction(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field, definition.Name));

    internal static bool Holds(MatchState state) =>
        state.Phase == nameof(MagicPhase.Combat)
        && state.PhaseContext is MagicCombatContext { Current: CombatStep.BeginningOfCombatPriority or CombatStep.BeforeBlockersPriority };

    /// <summary>The turn-bound stamp Gorilla War Cry leaves on every creature ("except by two or more creatures").</summary>
    internal const string MinBlockersKind = "magic.min-two-blockers";
}

/// <summary>"Creatures can't be blocked this turn except by two or more creatures." (Gorilla War Cry):
/// stamps every creature on the battlefield; MagicRules.MinimumBlockers reads the stamp.</summary>
internal sealed class MinTwoBlockersThisTurnEffect : EffectComponent
{
    public override string Id => "min-two-blockers-this-turn";
    public override string Describe() => "creatures can't be blocked this turn except by two or more creatures";

    public override void Resolve(EffectContext context)
    {
        foreach (var card in context.State.Battlefields
                     .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).ToArray())
            card.TurnBound.Add(new TurnBoundEffect(BeforeBlockersCast.MinBlockersKind, null, context.State.TurnNumber));
        context.Log("Creatures can't be blocked this turn except by two or more creatures.");
    }
}

/// <summary>"Untap target attacking creature and remove it from combat." (Disharmony).</summary>
internal sealed class UntapAndRemoveTargetFromCombatEffect : EffectComponent
{
    public override string Id => "untap-and-remove-target-from-combat";
    public override string Describe() => "untap target attacking creature and remove it from combat";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.Untap(target.Id);
        MagicRules.RemoveFromCombat(context.State, target);
    }
}
