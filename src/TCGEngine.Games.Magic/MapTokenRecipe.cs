// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The predefined Map artifact and its sorcery-speed activation (CR 111.10s).</summary>
internal static class MapTokenRecipe
{
    private const string Suffix = ":map-explore";
    internal const string Text = "{1}, {T}, Sacrifice this token: Target creature you control explores. Activate only as a sorcery.";
    internal static readonly TokenDefinitionSpec Token = new(null, null, ["colorless"], [MagicCardTypes.Artifact, "Map"], "Map")
        { IsPredefinedMap = true };
    private static readonly TargetSpec CreatureYouControl = new("target creature you control", (state, player, card) =>
        state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Battlefield } creature && creature.Controller == player
        && MagicRules.HasCurrentType(state, card, MagicCardTypes.Creature));
    private static readonly ExploreTargetEffect Explore = new();

    internal static ActivatedAbility Ability() => new(Token.DefinitionId + Suffix, "Explore with Map",
        [new ResourceCost("mana", 1), new TapCost(), new SacrificeCost(1)], [CreatureYouControl], [Explore], Text);

    internal static bool IsActivation(ICardAbility? ability) => ability is ActivatedAbility
        { IsManaAbility: false, Activation.Count: 0, Targets: [var target], Effects: [var effect],
            Costs: [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost, SacrificeCost { Count: 1 }] }
        && ability.Id == Token.DefinitionId + Suffix && ability.Text == Text
        && ReferenceEquals(target, CreatureYouControl) && ReferenceEquals(effect, Explore);

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => definition.Id == Token.DefinitionId
        && definition.Types is [MagicCardTypes.Artifact, "Map"] && definition.OracleText == Text
        && IsActivation(ability) && definition.Abilities.Any(registered => ReferenceEquals(registered, ability));
}
