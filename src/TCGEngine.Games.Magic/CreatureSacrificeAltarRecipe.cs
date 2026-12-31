// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Three-mana artifacts that convert a chosen creature into mana without tapping.</summary>
internal static class CreatureSacrificeAltarRecipe
{
    private const string Ashnod = "Ashnod's Altar", Phyrexian = "Phyrexian Altar";
    private const string Suffix = ":sacrifice_creature_mana";
    internal static bool Knows(string name) => name is Ashnod or Phyrexian;
    internal static int ModeCount(string name) => name == Phyrexian ? 1 : 0;

    private static bool MatchesText(string name, string text) => name switch
    {
        Ashnod => text == "Sacrifice a creature: Add {C}{C}.",
        Phyrexian => text == "Sacrifice a creature: Add one mana of any color.",
        _ => false,
    };

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{3}" || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || !MatchesText(card.Name, card.OracleText))
            return new([], [card.OracleText], []);
        var colored = card.Name == Phyrexian;
        IEffect effect = colored ? new AddAnyManaEffect() : new AddManaEffect(MagicColors.Colorless, 2);
        return new([
            new ActivatedAbility(card.Id + Suffix, colored ? "Add mana" : "Add {C}{C}",
                [new SacrificeCreatureActivationCost()], [], [effect], card.OracleText, isManaAbility: true),
        ], [], []);
    }

    internal static bool SupportsSelected(CardDefinition card, ActivatedAbility ability) => card.Types is [MagicCardTypes.Artifact]
        && card.PrintedManaCost == "{3}" && MatchesText(card.Name, card.OracleText)
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText
        && ability is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [SacrificeCreatureActivationCost] }
        && (card.Name == Ashnod ? ability.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 2 }]
            : ability.Effects is [AddAnyManaEffect { Amount: 1 } mana] && mana.Choices.SequenceEqual(AddAnyManaEffect.AllColours));

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.ManaValue == 3 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        && card.Costs is [MagicManaCost { Cost: { Value: 3, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 3, Colors.Count: 0 } }]
        && pool.GetManaCost(card) is { Value: 3, Colors.Count: 0 } && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana] && SupportsSelected(card, mana);
}
