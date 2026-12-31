// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "defending player" (CR 802.2a) where the attack multiple players option leaves more than one: in an activated ability of
/// an attacking creature it is the player that creature attacks (Ancient Hellkite), and in a spell that applies to several
/// attacking creatures it is determined for each of them (Mercadia's Downfall). A combat aimed at one player has one defending
/// player, and none of this changes anything there.
/// </summary>
/// <remarks>
/// <para>
/// <b>Activated abilities of an attacking creature.</b> Their targets are enumerated where the activations are offered and
/// checked where they are validated; both run inside <see cref="DefendingPlayer.For"/>'s scope for the activating permanent,
/// so "target creature defending player controls" holds only the creatures of the player it attacks. The resolution has its
/// scope already (the 608.2b re-check and the effect, <c>MagicRules.ResolveTopOfStack</c> / <see cref="EffectExecutor"/>).
/// </para>
/// <para>
/// <b>A counted pump of each attacking creature.</b> "Each attacking creature gets +1/+0 until end of turn for each nonbasic
/// land defending player controls" counts, for each attacking creature, the lands of the player it attacks (or of the
/// controller of the planeswalker it attacks) - CR 802.2a: "If a spell or ability could apply to multiple attacking creatures,
/// the appropriate defending player is individually determined for each of those attacking creatures." The affected creatures
/// are fixed as the spell resolves (CR 608.2h), each counted in its own scope.
/// </para>
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>The validation of an activation, with "defending player" scoped to the permanent when it is an attacking creature.</summary>
    private ActionResult ValidateActivateOfAttacker(MatchState state, ActivateAbilityAction action)
    {
        using var defending = state.Cards.TryGet(action.Card) is { Zone.Kind: ZoneKind.Battlefield } card
            ? DefendingPlayer.For(state, card.Id, null) : null;
        return ValidateActivate(state, action);
    }

    /// <summary>The target combinations of an activated ability, enumerated with "defending player" scoped to its permanent.</summary>
    private List<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)> TargetCombinationsOfActivation(
        MatchState state, ActivatedAbility ability, CardInstance card)
    {
        using var defending = DefendingPlayer.For(state, card.Id, null);
        return EnumerateTargetCombinations(state, ability.Targets, Teams, card.Id).ToList();
    }
}

/// <summary>
/// CR 802.2a for a counted instruction that pumps each attacking creature by what "defending player" controls
/// (<see cref="CountedProgramEffect"/>'s hook): with the attack aimed at several players, each creature is counted against the
/// player it attacks.
/// </summary>
internal static class PerAttackerCount
{
    /// <summary>
    /// Resolves the counted pump per attacking creature when the attack is split across players; false (nothing done) when it
    /// is not this program or the combat has one defending player, so the ordinary resolution runs.
    /// </summary>
    /// <summary>Whether <paramref name="counted"/> is counted per attacking creature now (an attack split across players).</summary>
    internal static bool Applies(CountedProgramEffect counted, EffectContext context) =>
        counted.Each is { } each && each.EndsWith(" defending player controls", StringComparison.Ordinal)
        && context.State.PhaseContext is MagicCombatContext { IsSplitAttack: true };

    internal static bool TryResolve(CountedProgramEffect counted, EffectContext context, int per, ForEachCount.Count count)
    {
        if (counted.Each is not { } each || !each.EndsWith(" defending player controls", StringComparison.Ordinal)
            || context.State.PhaseContext is not MagicCombatContext { IsSplitAttack: true }
            || counted.Effects() is not [SubjectGroupEffect { Kind: SubjectGroup.Kind.Stats, Subject: "attacking creature", Other: false }]
            || context.State.Cards.TryGet(context.Resolution.Source) is not { } source
            || PermanentSubject.Read("attacking creature") is not { } attacking)
            return false;
        // CR 608.2h: the affected creatures are determined once, as the spell resolves.
        var affected = context.State.Battlefields.Where(card => attacking(context.State, card, context.Controller)).Select(card => card.Id).ToArray();
        foreach (var id in affected)
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } creature) continue;
            int x;
            using (DefendingPlayer.For(context.State, id, null))
                x = per * Math.Max(0, count(context.State, source));
            if (x == 0 || counted.ProgramFor(x) is not [SubjectGroupEffect { Kind: SubjectGroup.Kind.Stats } pump]) continue;
            new ModifyStatsEffect(pump.Power, pump.Toughness, "until end of turn").ApplyTo(context, creature);
        }
        return true;
    }
}
