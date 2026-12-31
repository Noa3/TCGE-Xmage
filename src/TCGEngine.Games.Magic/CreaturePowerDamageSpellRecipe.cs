// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CreaturePowerDamageSpellRecipe
{
    private const string CreatureOrWalkerText = "Target creature you control deals damage equal to its power to target creature or planeswalker you don't control.";
    private static readonly TargetSpec ControlledCreature = new("target creature you control", (state, chooser, id) =>
        MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).Controller == chooser);
    private static readonly TargetSpec OtherCreature = new("target creature you don't control", (state, chooser, id) =>
        MagicTargets.Creature.IsLegalTarget(state, id, chooser) && state.Cards.Get(id).Controller != chooser);
    private static readonly TargetSpec OtherCreatureOrWalker = new("target creature or planeswalker you don't control", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller != chooser
        && CreaturePowerDamageEffect.IsRecipientType(state, id, allowsPlaneswalker: true));

    private sealed record Program(string Type, string Cost, string Text, TargetSpec Recipient,
        params (string Set, string Number)[] Printings)
    {
        internal bool AllowsPlaneswalker => ReferenceEquals(Recipient, OtherCreatureOrWalker);
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Rabid Bite"] = new(MagicCardTypes.Sorcery, "{1}{G}", "Target creature you control deals damage equal to its power to target creature you don't control.", OtherCreature),
        ["Fall of the Hammer"] = new(MagicCardTypes.Instant, "{1}{R}", "Target creature you control deals damage equal to its power to another target creature.", MagicTargets.Creature),
        ["Master's Rebuke"] = new(MagicCardTypes.Instant, "{1}{G}", CreatureOrWalkerText, OtherCreatureOrWalker,
            ("Kamigawa: Neon Dynasty", "202"), ("Jumpstart 2022", "689")),
        ["Bite Down"] = new(MagicCardTypes.Instant, "{1}{G}", CreatureOrWalkerText, OtherCreatureOrWalker,
            ("Dominaria United", "155"), ("Foundations", "212"), ("Foundations Jumpstart", "636")),
        ["Hard-Hitting Question"] = new(MagicCardTypes.Sorcery, "{G}", CreatureOrWalkerText, OtherCreatureOrWalker,
            ("Murders at Karlov Manor", "164")),
        ["Thrash"] = new(MagicCardTypes.Instant, "{R/G}{R/G}", CreatureOrWalkerText, OtherCreatureOrWalker,
            ("Ravnica Allegiance", "229")),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition definition) =>
        Programs.TryGetValue(definition.Name, out var program)
        && definition.PrintedManaCost == program.Cost && definition.OracleText == program.Text
        && definition.Types.SequenceEqual(new[] { program.Type }, StringComparer.Ordinal)
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Keywords.Count == 0
        && (program.Printings.Length == 0 || definition.SetCode is { } set && definition.CollectorNumber is { } number
            && program.Printings.Contains((set, number)) && definition.Id == XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(set))
        && MagicPrintedManaCost.IsSupported(definition) ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (Match(definition) is not { } program) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, []))],
            [ControlledCreature, program.Recipient],
            [new CreaturePowerDamageEffect { AllowsPlaneswalker = program.AllowsPlaneswalker }], definition.OracleText);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (Match(definition) is not { } program || MagicCardPool.StaticEffectsOf(definition).Count != 0) return false;
        var ability = pool.AsSpellAbility(definition);
        var mana = pool.GetManaCost(definition);
        return ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 }
            && ability.Text == definition.OracleText
            && ability.Targets is [var first, var second] && ReferenceEquals(first, ControlledCreature) && ReferenceEquals(second, program.Recipient)
            && pool.GetTargetSpecs(definition) is [var registeredFirst, var registeredSecond]
            && ReferenceEquals(registeredFirst, first) && ReferenceEquals(registeredSecond, second)
            && ability.Effects is [CreaturePowerDamageEffect effect] && effect.AllowsPlaneswalker == program.AllowsPlaneswalker
            && ability.Costs is [MagicManaCost printed]
            && printed.Cost.Value == mana.Value && printed.Cost.Colors.SequenceEqual(mana.Colors);
    }
}
