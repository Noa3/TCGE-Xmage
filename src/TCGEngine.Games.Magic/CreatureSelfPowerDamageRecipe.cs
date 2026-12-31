// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CreatureSelfPowerDamageRecipe
{
    internal const string Text = "Target creature deals damage to itself equal to its power.";
    private static readonly IReadOnlyDictionary<string, (string Type, string Cost)> Programs =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal) {
            ["Wrack with Madness"] = (MagicCardTypes.Sorcery, "{3}{R}"),
            ["Kiku's Shadow"] = (MagicCardTypes.Sorcery, "{B}{B}"),
            ["Repentance"] = (MagicCardTypes.Sorcery, "{2}{W}"),
            ["Inner Struggle"] = (MagicCardTypes.Instant, "{3}{R}"),
            ["Justice Strike"] = (MagicCardTypes.Instant, "{R}{W}") };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool Matches(CardDefinition definition) =>
        Programs.TryGetValue(definition.Name, out var program)
        && definition.PrintedManaCost == program.Cost && definition.OracleText == Text
        && definition.Types.SequenceEqual(new[] { program.Type }, StringComparer.Ordinal)
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Keywords.Count == 0
        && MagicPrintedManaCost.IsSupported(definition);

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!Matches(definition)) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [MagicTargets.Creature], [new CreatureSelfPowerDamageEffect()], definition.OracleText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition) || MagicCardPool.StaticEffectsOf(definition).Count != 0) return false;
        var ability = pool.AsSpellAbility(definition); var mana = pool.GetManaCost(definition);
        return ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 }
            && ability.Text == Text && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature)
            && pool.GetTargetSpecs(definition) is [var registeredTarget] && ReferenceEquals(registeredTarget, target)
            && ability.Effects is [CreatureSelfPowerDamageEffect] && ability.Costs is [MagicManaCost printed]
            && printed.Cost.Value == mana.Value && printed.Cost.Colors.SequenceEqual(mana.Colors);
    }
}
