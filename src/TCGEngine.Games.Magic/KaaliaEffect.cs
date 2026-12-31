// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may put an Angel, Demon, or Dragon creature card from your hand onto the battlefield tapped and
/// attacking that opponent." (Kaalia of the Vast): the card is chosen on resolution; declining puts nothing.
/// </summary>
internal sealed class PutFromHandAttackingEffect(IReadOnlyList<string> creatureKinds) : ResolutionChoiceEffect
{
    private CardInstanceId? _source;
    internal IReadOnlyList<string> CreatureKinds { get; } = creatureKinds;
    public override string Id => "put-from-hand-attacking:" + string.Join(",", CreatureKinds);
    public override string Describe() => "put a creature card from your hand onto the battlefield tapped and attacking";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put a creature card from your hand onto the battlefield tapped and attacking?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        return
        [
            .. state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order
                .Where(card => state.Cards.GetDefinition(card) is { } def
                    && def.HasType(MagicCardTypes.Creature)
                    && CreatureKinds.Any(kind => def.Types.Contains(kind, StringComparer.Ordinal)))
                .Select(card => new DecisionOption($"card:{card.Value}", state.Cards.GetDefinition(card).Name, card)),
            new DecisionOption(DecisionOptions.Decline, "Do not put a creature"),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || chosen == DecisionOptions.Decline || _source is not { } source) return;
        var cardId = CardOf(chosen);
        if (state.Cards.TryGet(cardId) is not { Zone.Kind: ZoneKind.Hand } card || card.Owner != controller) return;
        runtime.MoveCard(cardId, ZoneId.Battlefield);
        var entered = state.Cards.Get(cardId);
        runtime.Tap(cardId);
        if (state.PhaseContext is MagicCombatContext combat)
            MagicRules.PutOntoBattlefieldAttacking(state, entered, new AttackTarget(combat.DefenderOf(source)), runtime);
        runtime.Log($"{state.Cards.GetDefinition(cardId).Name} enters tapped and attacking.");
    }
}
