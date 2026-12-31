// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The rules the planes added after the first fifteen need from the variant itself: abilities that trigger when a player
/// planeswalks away (CR 901.11b, 603.10g), and the end of Chaotic Aether's effect.
/// </summary>
public sealed partial class MagicRules
{
    /// <summary>
    /// CR 901.11b: the cards turned face down, or that left the game, are the ones the planar controller planeswalks away
    /// from. Their "When you planeswalk away from ~" abilities trigger, looking back in time, controlled by the planar
    /// controller who planeswalks; and planeswalking away from a plane - not a phenomenon - ends Chaotic Aether's effect.
    /// </summary>
    /// <remarks>
    /// The card is a new object in the planar deck (CR 901.7a), or it has left the game, so the triggered ability has no
    /// source object, as the planeswalking ability has none (<see cref="PlanechaseRules.Planeswalking"/>); its name is the card's.
    /// </remarks>
    private static void PlaneswalkAwayFrom(MatchState state, IEffectRuntime runtime, IReadOnlyList<CardInstance> leaving)
    {
        var controller = PlanechaseRules.PlanarController(state);
        if (controller.IsValid)
            foreach (var card in leaving)
                foreach (var ability in PlanechaseRules.AbilitiesOf(PlanechaseRules.NameOf(card), PlanarTrigger.PlaneswalkAway))
                    QueuePlanarTrigger(state, controller, ability, CardInstanceId.None);
        if (leaving.Any(card => !PlanechaseRules.IsPhenomenon(PlanechaseRules.NameOf(card))) && PlanechaseRules.EndBlankRollsAreChaos(state))
            runtime.Log("Blank rolls of the planar die are no longer chaos rolls.");
    }

    /// <summary>Snapshot shape of the lasting planar effects (<see cref="PlanechaseRules.Lasting"/>): only Chaotic Aether's.</summary>
    private static bool LastingPlanarEffectsAreValid(MatchSnapshot.SnapshotState state, bool on)
    {
        var lasting = state.Players.SelectMany(player => player.Delayed ?? []).Where(effect => effect.Step == PlanechaseRules.Lasting).ToArray();
        return on ? lasting.All(effect => PlanechaseRules.IsBlankRollsAreChaos(effect) && effect.OnTurnNumber is null && effect.Amount == 0
                && effect.Detail.Length == 0)
            : lasting.Length == 0;
    }
}
