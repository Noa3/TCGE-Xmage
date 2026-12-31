// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\A(?<operation>Destroy|Exile) target (?<role>attacking(?<union> or blocking)?|blocked|blocking) creature\.(?<gain> You gain 3 life\.)?(?<draw>[\s$]+Draw a card\.)?\z", RegexOptions.IgnoreCase)]
    private static partial Regex AttackingCreatureDestructionText();
    [GeneratedRegex(@"\A(?:Destroy|Exile) target (?:attacking|blocked|blocking)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AttackingCreatureDestructionStart();

    private static bool TryReadAttackingCreatureDestruction(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        var text = definition.OracleText.Trim();
        if (!AttackingCreatureDestructionStart().IsMatch(text)) return false;
        // Own unread restrictions/tails too: never silently widen the subject or drop an instruction.
        var match = AttackingCreatureDestructionText().Match(text);
        if (!match.Success || definition.Types.Count != 1) return true;
        var gainsLife = match.Groups["gain"].Success;
        var draws = match.Groups["draw"].Success;
        var exile = match.Groups["operation"].Value.Equals("exile", StringComparison.OrdinalIgnoreCase);
        var combatUnion = match.Groups["union"].Success;
        var role = match.Groups["role"].Value.ToLowerInvariant();
        var blocked = role == "blocked";
        var blocking = role == "blocking";
        if ((blocked || blocking) && (exile || gainsLife || draws || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != (blocked ? "{W}" : "{2}{W}"))) return true;
        if (combatUnion && (exile || gainsLife || draws || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost is not ("{1}{W}" or "{3}{W}"))) return true;
        if (draws && !exile && (gainsLife || !definition.HasType(MagicCardTypes.Instant)
            || !MagicPrintedManaCost.IsSupported(definition) || definition.PrintedManaCost != "{4}{W}")) return true;
        if (exile && (gainsLife || !definition.HasType(MagicCardTypes.Instant) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != (draws ? "{4}{W}" : "{1}{W}"))) return true;
        if (gainsLife && (!definition.HasType(MagicCardTypes.Instant) || !MagicPrintedManaCost.IsSupported(definition)
            || definition.PrintedManaCost != "{3}{W}")) return true;
        // The three conditions this family states, taken from the predicate library instead of being
        // re-derived here. The creature noun matters: a face-down permanent is a creature (CR 708.2a),
        // so it belongs in the target set of "destroy target blocked creature" exactly as it belongs in
        // "destroy target nonblack creature" - and both readings have to say so, which they only can
        // while they ask the same leaf.
        var creature = new KindIsPredicate(MagicFilter.PermanentKind.Creature);
        var blockedLeaf = new IsBlockedPredicate();
        var blockingLeaf = new IsBlockingPredicate();
        var target = new TargetSpec($"target {role} creature", (state, id) =>
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone.Kind != ZoneKind.Battlefield) return false;
            if (!creature.IsMet(state, card, PlayerId.None)) return false;
            if (!combatUnion && !blocked && !blocking) return card.IsAttacking;
            // Use the retained blocking role, not only links to an attacker that may already have left.
            if (state.PhaseContext is not MagicCombatContext combat) return false;
            // CR 509.1h and CR 509.1g are the leaves' answer, and the only answer: this family used to
            // spell the same conjunction out by hand, which is how one rule ends up with two.
            if (blocked) return blockedLeaf.IsMet(state, card, PlayerId.None);
            if (blocking) return blockingLeaf.IsMet(state, card, PlayerId.None);
            var attacking = card.IsAttacking && combat.OnAttackingSide(card.Controller) && combat.Attackers.Contains(id);
            return attacking || blockingLeaf.IsMet(state, card, PlayerId.None);
        });
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new[] { target }, gainsLife ? new IEffect[] { new DestroyEffect(), new ChangeLifeEffect(3) }
                : draws ? new IEffect[] { exile ? new ExileEffect() : new DestroyEffect(), new DrawCardsEffect(1) }
                : new IEffect[] { exile ? new ExileEffect() : new DestroyEffect() }, definition.OracleText);
        return true;
    }
}
