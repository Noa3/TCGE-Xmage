// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete observed tap-only optional land-from-hand activation.</summary>
internal static class OptionalLandAbility
{
    internal const string OracleText = "{T}: You may put a land card from your hand onto the battlefield.";
    internal const string BasicOracleText = "{T}: You may put a basic land card from your hand onto the battlefield.";
    private const string BasicLegacyText = "{tap}: You may put a basic land card from your hand onto the battlefield.";
    internal const string Ranger = "Skyshroud Ranger";
    private const string LegacyPlacement = "{tap}: You may put a land card from your hand onto the battlefield.";
    private const string LegacyRanger = LegacyPlacement + " Activate this ability only any time you could cast a sorcery.";
    private const string CurrentRanger = OracleText + " Activate only as a sorcery.";

    internal static ICardAbility? Read(XmageCard card, string text)
    {
        if (card.Name == Ranger)
            return MatchesRangerRow(card) && text == card.OracleText ? Create(card.Id, text) : null;
        if (text.Equals(BasicOracleText, StringComparison.OrdinalIgnoreCase) || text.Equals(BasicLegacyText, StringComparison.OrdinalIgnoreCase))
            return new ActivatedAbility($"{card.Id}:put_land", "Put a basic land from hand", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new OptionalLandFromHandEffect(basicOnly: true) }, text);
        return text.Equals(OracleText, StringComparison.OrdinalIgnoreCase)
            || text.Equals(LegacyPlacement, StringComparison.OrdinalIgnoreCase) ? Create(card.Id, text) : null;
    }

    private static bool MatchesRangerRow(XmageCard card) => card is
        { Name: Ranger, ManaCost: "{G}", Power: "1", Toughness: "1", OracleText: LegacyRanger or CurrentRanger }
        && (card.Types is [MagicCardTypes.Creature, "Elf Ranger"] || LegacyRangerTypes(card));

    private static bool LegacyRangerTypes(XmageCard card) => card.Types is [MagicCardTypes.Creature, "Elf"]
        && card is { SetName: "Tempest", CollectorNumber: "150" } or { SetName: "Tenth Edition", CollectorNumber: "297" };

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> types) =>
        MatchesRangerRow(card) && LegacyRangerTypes(card) && types is [MagicCardTypes.Creature, "Elf"]
            ? [MagicCardTypes.Creature, "Elf Ranger"] : types;

    internal static bool AcceptRanger(MagicCardPool pool, CardDefinition card) => card.Name == Ranger
        && card.Types is [MagicCardTypes.Creature, "Elf Ranger"] && card.PrintedManaCost == "{G}" && card.ManaValue == 0
        && card.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 } && card.Keywords.Count == 0
        && card.OracleText is LegacyRanger or CurrentRanger && card.RulesText == card.OracleText
        && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.Green] }
        && !pool.HasSpell(card.Id) && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility
            { Costs: [TapCost], Effects: [OptionalLandFromHandEffect { BasicTapped: false }], Targets.Count: 0, Activation.Count: 0,
              IsManaAbility: false, CanActivateOnSelf: true } ability]
        && ability.Id == card.Id + ":put_land" && ability.Text == card.OracleText;

    internal static ActivatedAbility Create(string id, string text) => new(
        $"{id}:put_land", "Put a land from hand", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
        new IEffect[] { new OptionalLandFromHandEffect() }, text);
}
