// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The whole Terrain Generator program, not a colorless-mana fallback.</summary>
internal static class TerrainGeneratorRecipe
{
    internal const string Name = "Terrain Generator";
    internal const string PlacementSuffix = ":tap_put_basic_land";
    private const string ManaSuffix = ":tap_mana";
    private const string Mana = ": Add {C}.";
    private const string Placement = ": " + OptionalLandFromHandEffect.BasicTappedPrompt;
    private static readonly MagicMana.ManaCost Cost = new(2, []);

    private static bool Matches(IReadOnlyList<string> types, string text) => types is [MagicCardTypes.Land]
        && (text == "{T}" + Mana + "${2}, {T}" + Placement || text == "{tap}" + Mana + "${2}, {tap}" + Placement);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0
            || card.Loyalty is not null || !Matches(card.Types, card.OracleText)) return new([], [card.OracleText], []);
        // Keep the existing imported mana ID, name and per-printing ability text.
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], ManaText(card.OracleText), isManaAbility: true),
            new ActivatedAbility(card.Id + PlacementSuffix, "{2}, {T}: Put a basic land from hand tapped",
                [new MagicManaCost(Cost), new TapCost()], [], [new OptionalLandFromHandEffect(basicTapped: true)], "{2}, {T}" + Placement)
        ], [], []);
    }

    internal static bool IsPlacement(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, TapCost],
          Effects: [OptionalLandFromHandEffect { BasicTapped: true }] }
        && ability.Id.EndsWith(PlacementSuffix, StringComparison.Ordinal) && ability.Text == "{2}, {T}" + Placement;

    internal static bool MatchesSource(CardDefinition card, ICardAbility ability) => card.Name == Name
        && Matches(card.Types, card.OracleText) && ability.Id == card.Id + PlacementSuffix && IsPlacement(ability);

    private static string ManaText(string oracleText) => oracleText[..oracleText.IndexOf('$')];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Name == Name
        && Matches(card.Types, card.OracleText) && card.RulesText == card.OracleText
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Costs.Count == 0 && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility
            { IsManaAbility: true, CanActivateOnSelf: true, Costs: [TapCost], Targets.Count: 0, Activation.Count: 0,
              Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] } mana, ActivatedAbility placement]
        && mana.Id == card.Id + ManaSuffix && mana.Text == ManaText(card.OracleText) && MatchesSource(card, placement);
}
