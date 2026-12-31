// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete bounded additional-discard spells with one fixed draw instruction.</summary>
internal static class AdditionalDiscardDrawRecipe
{
    private sealed record Program(string Cost, string Type, int Generic, int Red, bool NamedPrefix, bool SpellPrefix, int Discards = 1, int Draws = 2);
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Tormenting Voice"] = new("{1}{R}", MagicCardTypes.Sorcery, 1, 1, true, true),
        ["Thrill of Possibility"] = new("{1}{R}", MagicCardTypes.Instant, 1, 1, false, true),
        ["Wild Guess"] = new("{R}{R}", MagicCardTypes.Sorcery, 0, 2, true, false),
        ["Cathartic Reunion"] = new("{1}{R}", MagicCardTypes.Sorcery, 1, 1, true, true, 2, 3),
    };
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static MagicMana.ManaCost PriceOf(string name) =>
        new(Programs[name].Generic, Enumerable.Repeat(MagicColors.Red, Programs[name].Red).ToArray());
    private static bool MatchesText(string name, string text, Program program)
    {
        foreach (var prefix in new[] { program.NamedPrefix ? name : null, program.SpellPrefix ? "this spell" : null })
        {
            if (prefix is null) continue;
            var first = "As an additional cost to cast " + prefix + (program.Discards == 2 ? ", discard two cards." : ", discard a card.");
            var draw = program.Draws == 3 ? "Draw three cards." : "Draw two cards.";
            if (text == first + "$" + draw || text == first + " " + draw) return true;
        }
        return false;
    }
    private static bool Matches(CardDefinition definition, out Program program) => Programs.TryGetValue(definition.Name, out program!)
        && definition.PrintedManaCost == program.Cost && definition.Types.SequenceEqual(new[] { program.Type })
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MatchesText(definition.Name, definition.OracleText, program);
    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        var accepted = Programs.TryGetValue(card.Name, out var program) && card.ManaCost == program.Cost
            && card.Types.SequenceEqual(new[] { program.Type }) && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            && MatchesText(card.Name, card.OracleText, program);
        return new OracleInterpreter.Result([], accepted ? [] : [card.OracleText], []);
    }
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition, out var program)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? PriceOf(definition.Name)), new DiscardCost(program.Discards)], [], [new DrawCardsEffect(program.Draws)], definition.OracleText) : null;
    internal static bool Supports(CardDefinition definition, ActivatedAbility spell)
    {
        if (!Matches(definition, out var program) || spell.Id != definition.Id + ":spell" || spell.Text != definition.OracleText
            || spell.IsManaAbility || spell.Activation.Count != 0 || spell.Targets.Count != 0
            || spell.Costs is not [MagicManaCost mana, DiscardCost discard] || discard.Count != program.Discards
            || spell.Effects is not [DrawCardsEffect { Value: StaticValue draw, Who: null }] || draw.Value != program.Draws) return false;
        var price = PriceOf(definition.Name);
        return mana.Cost.Value == price.Value && mana.Cost.Colors.SequenceEqual(price.Colors);
    }
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptAdditionalDiscardDraw(MagicCardPool pool, CardDefinition definition)
    {
        if (pool.GetAbilities(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0
            || pool.GetTargetSpecs(definition).Count != 0 || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell
            || !AdditionalDiscardDrawRecipe.Supports(definition, spell)) return false;
        var expected = AdditionalDiscardDrawRecipe.PriceOf(definition.Name); var live = pool.GetManaCost(definition);
        return live.Value == expected.Value && live.Colors.SequenceEqual(expected.Colors)
            && pool.CostsEntryOf(definition.Id) is [MagicManaCost legacy]
            && legacy.Cost.Value == Math.Max(0, expected.Value - expected.Colors.Count) && legacy.Cost.Colors.SequenceEqual(expected.Colors);
    }
}
