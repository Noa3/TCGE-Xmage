// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose a creature type. Return all creatures that aren't of the chosen type to their
/// owners' hands." (Raise the Palisade): the controller names a creature type while the
/// spell resolves, then every other creature returns to its owner's hand.
/// </summary>
internal sealed class ChooseTypeBounceEffect : ResolutionChoiceEffect
{
    public override string Id => "choose-type-bounce";
    public override string Describe() => "choose a creature type; return all creatures that aren't of the chosen type to their owners' hands";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a creature type.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        CreatureTypes.All.Select(type => new DecisionOption(type, type)).ToArray();

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var chosen = selected[0];
        var victims = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentSubtype(state, card.Id, chosen))
            .ToArray();
        foreach (var victim in victims)
            runtime.MoveCard(victim.Id, ZoneId.Of(ZoneKind.Hand, victim.Owner));
        runtime.Log($"Return all creatures that aren't {chosen}: {victims.Length} permanent(s) returned.");
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentSubtype(state, card.Id, selected[0]))
            .Select(card => (card.Id, ZoneKind.Hand));
}
