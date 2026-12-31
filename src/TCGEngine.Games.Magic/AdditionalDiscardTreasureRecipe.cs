// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole targetless spells with a one-card additional discard, two draws and fixed Treasures.</summary>
internal static class AdditionalDiscardTreasureRecipe
{
    private sealed record Program(string Cost, string Type, int Generic, int Red, int Treasures);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Big Score"] = new("{3}{R}", MagicCardTypes.Instant, 3, 1, 2),
        ["Pirate's Pillage"] = new("{3}{R}", MagicCardTypes.Sorcery, 3, 1, 2),
        ["Seize the Spoils"] = new("{2}{R}", MagicCardTypes.Sorcery, 2, 1, 1),
        ["Unexpected Windfall"] = new("{2}{R}{R}", MagicCardTypes.Instant, 2, 2, 2),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static MagicMana.ManaCost PriceOf(string name) =>
        new(Programs[name].Generic, Enumerable.Repeat(MagicColors.Red, Programs[name].Red).ToArray());
    private static bool MatchesText(string name, string text, Program program)
    {
        var prefix = name == "Pirate's Pillage" ? "As an additional cost to cast Pirate's Pillage, discard a card."
            : "As an additional cost to cast this spell, discard a card.";
        var tail = name == "Pirate's Pillage"
            ? "Draw two cards and create two colorless Treasure artifacts with \"{t}, Sacrifice this artifact: Add one mana of any color.\""
            : "Draw two cards and create " + (program.Treasures == 1 ? "a Treasure token." : "two Treasure tokens.");
        return text == prefix + "$" + tail || text == prefix + " " + tail;
    }
    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(new[] { program.Type })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText, program);
    internal static bool CreatesPredefinedTreasure(CardDefinition definition) => Matches(definition, out _);
    internal static bool IsDrawTreasureProgram(ICardAbility ability) =>
        ability is ActivatedAbility { IsManaAbility: false, Targets.Count: 0, Costs: [MagicManaCost, DiscardCost { Count: 1 }] }
        && ability.Effects is [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null },
            CreateTokenEffect { Amount: StaticValue { Value: 1 or 2 }, Tapped: false, CounterType: null, CounterAmount: null } token]
        && token.TokenDefinitionId == TreasureSpellRecipe.Treasure.DefinitionId;
    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Programs.TryGetValue(card.Name, out var program) && card.ManaCost == program.Cost
            && card.Types.SequenceEqual(new[] { program.Type }) && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            && MatchesText(card.Name, card.OracleText, program);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition, out var program)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? PriceOf(definition.Name)), new DiscardCost(1)], [],
            [new DrawCardsEffect(2), new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, program.Treasures)], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ActivatedAbility spell)
    {
        if (!Matches(definition, out var program) || spell.Id != definition.Id + ":spell" || spell.Text != definition.OracleText
            || spell.IsManaAbility || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || spell.Costs is not [MagicManaCost mana, DiscardCost { Count: 1 }]
            || spell.Effects is not [DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }, CreateTokenEffect token]
            || token.Amount is not StaticValue { Value: var count } || count != program.Treasures
            || token.TokenDefinitionId != TreasureSpellRecipe.Treasure.DefinitionId || token.Tapped || token.CounterType is not null || token.CounterAmount is not null) return false;
        var price = PriceOf(definition.Name);
        return mana.Cost.Value == price.Value && mana.Cost.Colors.SequenceEqual(price.Colors);
    }
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptAdditionalDiscardTreasure(MagicCardPool pool, CardDefinition definition)
    {
        if (pool.GetAbilities(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || !AdditionalDiscardTreasureRecipe.Supports(definition, spell)) return false;
        var expected = AdditionalDiscardTreasureRecipe.PriceOf(definition.Name); var live = pool.GetManaCost(definition);
        return live.Value == expected.Value && live.Colors.SequenceEqual(expected.Colors)
            && pool.CostsEntryOf(definition.Id) is [MagicManaCost legacy]
            && legacy.Cost.Value == Math.Max(0, expected.Value - expected.Colors.Count) && legacy.Cost.Colors.SequenceEqual(expected.Colors);
    }
}
