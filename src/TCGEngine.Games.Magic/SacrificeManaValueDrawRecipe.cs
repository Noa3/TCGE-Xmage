// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete registered additional sacrifice, captured mana-value gain and Draw2 program.</summary>
internal static class SacrificeManaValueDrawRecipe
{
    private const string Name = "Reckoner's Bargain";
    private const string Text = "As an additional cost to cast this spell, sacrifice an artifact or creature.$You gain life equal to the sacrificed permanent's mana value. Draw two cards.";
    internal static bool Knows(string name) => name == Name;
    internal static MagicMana.ManaCost Price => new(1, [MagicColors.Black]);
    internal static bool AcceptsSacrificeTypes(string name, IReadOnlyList<string> types) => Knows(name)
        && (types.Contains(MagicCardTypes.Artifact, StringComparer.OrdinalIgnoreCase) || types.Contains(MagicCardTypes.Creature, StringComparer.OrdinalIgnoreCase));
    private static bool MatchesText(string text) => text == Text || text == Text.Replace('$', ' ');
    private static bool Matches(CardDefinition definition) => Knows(definition.Name) && definition.PrintedManaCost == "{1}{B}"
        && definition.Types.SequenceEqual(new[] { MagicCardTypes.Instant }) && definition.Stats.Power == 0 && definition.Stats.Toughness == 0
        && definition.Stats.Extra.Count == 0 && definition.Keywords.Count == 0 && MatchesText(definition.OracleText);
    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => new([], Knows(card.Name) && card.ManaCost == "{1}{B}"
        && card.Types.SequenceEqual(new[] { MagicCardTypes.Instant }) && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
        && MatchesText(card.OracleText) ? [] : [card.OracleText], []);
    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(cost ?? Price), new SacrificeCost(1)],
            [], [new CastingSacrificeManaValueLifeEffect(), new DrawCardsEffect(2)], definition.OracleText) : null;
    internal static bool IsProgram(ICardAbility ability) => ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 }
        && ability.Costs is [MagicManaCost mana, SacrificeCost { Count: 1 }] && mana.Cost.Value == Price.Value && mana.Cost.Colors.SequenceEqual(Price.Colors)
        && ability.Effects is [CastingSacrificeManaValueLifeEffect, DrawCardsEffect { Value: StaticValue { Value: 2 }, Who: null }];
    internal static bool Supports(CardDefinition definition, ActivatedAbility ability) => Matches(definition)
        && ability.Id == definition.Id + ":spell" && ability.Text == definition.OracleText && IsProgram(ability);
}

/// <summary>Module-owned instruction; its immutable program reads a per-resolution paid-cost observation.</summary>
public sealed record CastingSacrificeManaValueLifeEffect : IEffect
{
    public string Id => "life:casting-sacrifice-mana-value";
    public string Describe() => "gain life equal to the sacrificed permanent's mana value";
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptSacrificeManaValueDraw(MagicCardPool pool, CardDefinition definition)
    {
        if (pool.GetAbilities(definition).Count != 0 || MagicCardPool.StaticEffectsOf(definition).Count != 0 || pool.GetTargetSpecs(definition).Count != 0
            || pool.SpellEntryOf(definition.Id) is not ActivatedAbility spell || !SacrificeManaValueDrawRecipe.Supports(definition, spell)) return false;
        var expected = SacrificeManaValueDrawRecipe.Price; var live = pool.GetManaCost(definition);
        return live.Value == expected.Value && live.Colors.SequenceEqual(expected.Colors) && pool.CostsEntryOf(definition.Id) is [MagicManaCost legacy]
            && legacy.Cost.Value == Math.Max(0, expected.Value - expected.Colors.Count) && legacy.Cost.Colors.SequenceEqual(expected.Colors);
    }
}
