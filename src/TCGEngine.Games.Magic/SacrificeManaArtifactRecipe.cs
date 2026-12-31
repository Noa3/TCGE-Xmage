// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete zero-cost artifacts with a single immediate, self-sacrificing mana ability.</summary>
internal static class SacrificeManaArtifactRecipe
{
    private const string Lotus = "Black Lotus", Petal = "Lotus Petal";
    private const string Suffix = ":sacrifice_mana";

    internal static bool Knows(string name) => name is Lotus or Petal;

    private static int ReadAmount(string name, string text)
    {
        var (amount, instruction) = name switch
        {
            Lotus => (3, "Add three mana of any one color."),
            Petal => (1, "Add one mana of any color."),
            _ => (0, string.Empty),
        };
        if (amount == 0) return 0;
        var tail = $": {instruction}";
        return text == $"{{T}}, Sacrifice {name}{tail}" || text == $"{{tap}}, Sacrifice {name}{tail}"
            || text == $"{{T}}, Sacrifice this artifact{tail}" ? amount : 0;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{0}" || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadAmount(card.Name, card.OracleText) is not (> 0 and var amount))
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + Suffix, "Sacrifice for mana", [new TapCost(), new SacrificeCost(1)], [],
                [new AddAnyManaEffect(amount)], card.OracleText, isManaAbility: true),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Types is [MagicCardTypes.Artifact]
        && card.PrintedManaCost == "{0}" && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && ReadAmount(card.Name, card.OracleText) is > 0 and var amount
        && pool.GetManaCost(card).TotalRequired == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana] && mana.Id == card.Id + Suffix && mana.Text == card.OracleText
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }], Effects: [AddAnyManaEffect output] }
        && output.Amount == amount && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
}
