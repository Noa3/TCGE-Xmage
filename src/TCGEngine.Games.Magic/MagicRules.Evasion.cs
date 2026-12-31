// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>"~ can't be blocked except by two or more creatures." (CR 509.1b), read from the attacker's own text.</summary>
    private static bool NeedsTwoBlockers(MatchState state, CardInstance attacker) => MinimumBlockers(state, attacker) >= 2;

    /// <summary>"can't be blocked except by two / three or more creatures" (CR 509.1b); 1 when no such restriction.</summary>
    private static int MinimumBlockers(MatchState state, CardInstance attacker)
    {
        var global = 1;
        foreach (var source in state.Battlefields)
        {
            if (source.Controller != attacker.Controller || source.IsFaceDown) continue;
            foreach (var effect in MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)))
                if (effect is ControlledCreaturesMinBlockersEffect floor)
                    global = Math.Max(global, floor.MinBlockers);
        }

        if (IsFaceDownObject(attacker)) return global;
        var printed = SelfEvasion.Of(state.Cards.GetDefinition(attacker.Id))
                .Concat(EquipmentAttachment.AttachedRules(state, attacker.Id).SelectMany(rules => rules.Evasion))
                .Concat(GenericAura.EvasionOf(state, attacker))
                .Where(restriction => restriction.TwoOrMore)
                .Select(restriction => restriction.MinBlockers).DefaultIfEmpty(1).Max();
        // Gorilla War Cry: every creature present when it resolved needs two or more blockers this turn.
        var stamped = attacker.TurnBound.Any(effect => effect.Kind == BeforeBlockersCast.MinBlockersKind
            && effect.ExpiresOnTurn == state.TurnNumber) ? 2 : 1;
        // "can't be blocked unless all creatures defending player controls block it" (AllCreaturesBlockRule).
        var everyone = AllCreaturesBlockRule.Required(state, attacker) ?? 1;
        return Math.Max(Math.Max(Math.Max(printed, stamped), global), everyone);
    }

    private static string? EvasionBlockRestriction(MatchState state, CardInstance attacker, CardInstance blocker)
    {
        if (AllCreaturesCantBeBlockedThisTurnEffect.Applies(state))
            return "Creatures can't be blocked this turn.";
        if (attacker.TurnBound.Any(effect => effect.Kind == CannotBeBlockedThisTurnEffect.Kind
            && effect.ExpiresOnTurn == state.TurnNumber))
            return "This creature can't be blocked this turn.";
        var definition = state.Cards.GetDefinition(attacker.Id);
        if (!IsFaceDownObject(attacker) && PrintedRestrictions.CannotBeBlocked(definition.OracleText, definition.Name))
            return "This creature can't be blocked.";
        // Tetsuko Umezawa: "Creatures you control with power or toughness 1 or less can't be blocked."
        if (!IsFaceDownObject(attacker) && TetsukoStatics.Unblockable(state, attacker))
            return "This creature can't be blocked.";
        if (!IsFaceDownObject(attacker) && GenericAura.MakesUnblockable(state, attacker))
            return "This creature can't be blocked.";
        // Aura: "Enchanted creature can't be blocked except by ...".
        foreach (var restriction in GenericAura.EvasionOf(state, attacker))
            if (restriction.Allows is { } allows && !allows(state, blocker)
                || restriction.AllowsAgainst is { } against && !against(state, attacker, blocker))
                return restriction.Text.Replace("This creature", "Enchanted creature", StringComparison.Ordinal);
        // Equipment: "Equipped creature can't be blocked by creatures with flying." applies to whatever it is attached to.
        foreach (var restriction in EquipmentAttachment.AttachedRules(state, attacker.Id).SelectMany(rules => rules.Evasion))
            if (restriction.Allows is { } allows && !allows(state, blocker)
                || restriction.AllowsAgainst is { } against && !against(state, attacker, blocker))
                return restriction.Text.Replace("This creature", "Equipped creature", StringComparison.Ordinal);
        if (!IsFaceDownObject(attacker))
            foreach (var restriction in SelfEvasion.Of(definition))
                if (restriction.Allows is { } allows && !allows(state, blocker)
                    || restriction.AllowsAgainst is { } against && !against(state, attacker, blocker))
                    return restriction.Text;
        if (!IsFaceDownObject(attacker) && BattleCryRecipe.RequiresFlyingOrReachBlocker(definition)
            && !HasBlockingKeyword(state, blocker, MagicKeywords.Flying) && !HasBlockingKeyword(state, blocker, MagicKeywords.Reach))
            return "This attacker requires a blocker with flying or reach.";
        // CR 509.1b: check current power only at declaration, not when restoring an existing block.
        if (!IsFaceDownObject(attacker) && LowPowerBlockerCreatureRecipe.VerifiedPrice(definition) is not null
            && PowerOf(state, blocker) <= LowPowerBlockerRestriction.MaximumForbiddenPower)
            return "This attacker can't be blocked by creatures with power 2 or less.";
        // Harvesttide Sentry's coven grant: unblockable by creatures with power 2 or less this turn.
        if (attacker.TurnBound.Any(effect => effect.Kind == CovenTrigger.LowPowerUnblockableKind
                && effect.ExpiresOnTurn == state.TurnNumber)
            && PowerOf(state, blocker) <= 2)
            return "This attacker can't be blocked by creatures with power 2 or less.";
        var blockerDefinition = state.Cards.GetDefinition(blocker.Id);
        if (!IsFaceDownObject(blocker) && (PrintedRestrictions.CanBlockOnlyFlying(blockerDefinition.OracleText, blockerDefinition.Name)
                || GenericAura.BlocksOnlyFlying(state, blocker))
            && !HasBlockingKeyword(state, attacker, MagicKeywords.Flying))
            return "This creature can block only creatures with flying.";
        // CR 702.28b: shadow restricts both the attacker and the prospective blocker.
        if (HasBlockingKeyword(state, attacker, MagicKeywords.Shadow)
            != HasBlockingKeyword(state, blocker, MagicKeywords.Shadow)
            && !BlockPermissionStatics.AllowsShadowBlock(state, blocker, attacker))
            return "Shadow requires both creatures to have shadow or both to lack it.";
        // CR 702.31b: flying and reach do not satisfy horsemanship.
        if (HasBlockingKeyword(state, attacker, MagicKeywords.Horsemanship)
            && !HasBlockingKeyword(state, blocker, MagicKeywords.Horsemanship))
            return "Horsemanship requires a blocker with horsemanship.";
        // CR 702.118b: compare current power, including negative values, when blockers are declared.
        if (HasBlockingKeyword(state, attacker, MagicKeywords.Skulk)
            && PowerOf(state, blocker) > PowerOf(state, attacker))
            return "Skulk prevents blocking with a creature of greater power.";
        if (HasLandwalkAgainst(state, attacker, LandwalkDefender(state, attacker, blocker))
            && !BlockPermissionStatics.NegatesLandwalk(state, attacker))
            return "Landwalk prevents blocking while the defending player controls a matching land.";
        return null;
    }
}
