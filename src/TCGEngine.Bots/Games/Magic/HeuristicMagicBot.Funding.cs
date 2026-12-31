// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

public sealed partial class HeuristicMagicBot
{
    private static bool CanCompleteFixedFunding(MatchState state, PlayerId self, MagicMana.ManaCost cost,
        ActivateAbilityAction selected, IReadOnlyList<AddManaEffect> production, IReadOnlyList<LegalAction> offers)
    {
        // Consume this exact source/mode first. A flexible source cannot supply a second color
        // later in the same plan, and another offered mode is not another physical source.
        var groups = new List<List<IReadOnlyList<AddManaEffect>>>();
        foreach (var source in offers.Where(offer => offer.Action is ActivateAbilityAction action
                     && action.Player == self && action.Card != selected.Card)
                 .GroupBy(offer => ((ActivateAbilityAction)offer.Action).Card))
        {
            var choices = new List<IReadOnlyList<AddManaEffect>>();
            foreach (var offer in source)
            {
                var activation = (ActivateAbilityAction)offer.Action;
                var card = state.Cards.TryGet(activation.Card);
                if (card is null || card.Controller != self || card.Zone.Kind != ZoneKind.Battlefield) continue;
                var definition = state.Cards.GetDefinition(activation.Card);
                var ability = definition.Abilities.OfType<ActivatedAbility>()
                    .FirstOrDefault(candidate => candidate.Id == activation.AbilityId);
                if (ability?.IsManaAbility != true && !(ability is null && definition.HasType(MagicCardTypes.Land))) continue;
                var gain = FixedManaProduction(ability, activation.ChosenModes);
                // Additional-cost/dynamic mana retains its existing heuristic. This search only
                // rejects proved shortfalls when every offered mana source is modeled completely.
                if (gain is null) return true;
                choices.Add(gain);
            }
            if (choices.Count > 0) groups.Add(choices);
        }
        if (groups.Count > 64) return false;
        return FixedManaFunding.CanComplete(state.Player(self).Resources.Amounts, cost, production,
            groups.Select(choices => new FixedManaFunding.Source(choices)).ToArray());
    }
}
