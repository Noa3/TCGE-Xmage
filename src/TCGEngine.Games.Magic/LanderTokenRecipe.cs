// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The predefined Lander and its independent paid search (CR 111.10u).</summary>
internal static class LanderTokenRecipe
{
    private const string Suffix = ":lander-search";
    internal const string Text = "{2}, {T}, Sacrifice this token: Search your library for a basic land card, put it onto the battlefield tapped, then shuffle.";
    private static readonly EntryLibrarySearchEffect Search = new("basic land", optionalSearch: false,
        toBattlefield: true, tapOnArrival: true, forActivation: true);

    internal static ActivatedAbility Ability(string definitionId) => new(definitionId + Suffix, "Search with Lander",
        [new ResourceCost("mana", 2), new TapCost(), new SacrificeCost(1)], [], [Search], Text);

    internal static string? SourceDefinitionId(ICardAbility? ability) => ability is ActivatedAbility
        { IsManaAbility: false, Targets.Count: 0, Activation.Count: 0,
            Costs: [ResourceCost { ResourceType: "mana", Amount: 2 }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [var effect] }
        && ReferenceEquals(effect, Search) && ability.Text == Text && ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition definition, ICardAbility ability) =>
        definition.Id == SourceDefinitionId(ability) && definition.Types is [MagicCardTypes.Artifact, "Lander"]
        && definition.OracleText == Text && definition.Abilities.Any(registered => ReferenceEquals(registered, ability));
}
