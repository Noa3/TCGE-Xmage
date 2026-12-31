// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class FightSpellRecipe
{
    internal const string Text = "Target creature you control fights target creature you don't control.";
    internal const string Reminder = " (Each deals damage equal to its power to the other.)";
    internal static readonly TargetSpec ControlledCreature = new("target creature you control", (state, chooser, id) =>
        MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).Controller == chooser);
    internal static readonly TargetSpec OtherCreature = new("target creature you don't control", (state, chooser, id) =>
        MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).Controller != chooser);
    private static readonly IReadOnlyDictionary<string, (string Type, string Cost)> Programs =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal) {
            ["Prey Upon"] = (MagicCardTypes.Sorcery, "{G}"),
            ["Pounce"] = (MagicCardTypes.Instant, "{1}{G}") };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static bool Matches(CardDefinition definition) =>
        Programs.TryGetValue(definition.Name, out var program)
        && definition.PrintedManaCost == program.Cost
        && (definition.OracleText == Text || definition.OracleText == Text + Reminder)
        && definition.Types.SequenceEqual(new[] { program.Type }, StringComparer.Ordinal)
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Keywords.Count == 0
        && MagicPrintedManaCost.IsSupported(definition);

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (!Matches(definition)) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [ControlledCreature, OtherCreature], [new CreatureFightEffect()], definition.OracleText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (!Matches(definition) || MagicCardPool.StaticEffectsOf(definition).Count != 0) return false;
        var ability = pool.AsSpellAbility(definition);
        var mana = pool.GetManaCost(definition);
        return ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 }
            && ability.Text == definition.OracleText
            && ability.Targets is [var own, var other] && ReferenceEquals(own, ControlledCreature) && ReferenceEquals(other, OtherCreature)
            && pool.GetTargetSpecs(definition) is [var registeredOwn, var registeredOther]
            && ReferenceEquals(registeredOwn, own) && ReferenceEquals(registeredOther, other)
            && ability.Effects is [CreatureFightEffect] && ability.Costs is [MagicManaCost printed]
            && printed.Cost.Value == mana.Value && printed.Cost.Colors.SequenceEqual(mana.Colors);
    }
}
