// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly TargetSpec Batch55AttackingCreature = new("target attacking creature",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.IsAttacking && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    private static bool IsBatch55SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch55Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch55SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Prevent all combat damage that would be dealt to players this turn.")
        {
            ability = Program([], [new PreventAllCombatDamageToPlayersThisTurnEffect()]);
            return true;
        }
        if (text == "Prevent all combat damage that would be dealt by target attacking creature this turn.")
        {
            ability = Program([Batch55AttackingCreature], [new PreventCombatDamageByTargetEffect()]);
            return true;
        }
        if (text == "Prevent all combat damage that would be dealt this turn by attacking creatures.")
        {
            ability = Program([], [new PreventCombatDamageByGroupThisTurnEffect(PreventCombatDamageByGroupThisTurnEffect.Group.Attacking)]);
            return true;
        }
        if (text == "Prevent all combat damage that would be dealt this turn by creatures without trample.")
        {
            ability = Program([], [new PreventCombatDamageByGroupThisTurnEffect(PreventCombatDamageByGroupThisTurnEffect.Group.WithoutTrample)]);
            return true;
        }
        if (System.Text.RegularExpressions.Regex.Match(text, @"\APrevent all combat damage that would be dealt this turn by creatures with power (?<n>[0-9]|1[0-9]|20) or less\.\z")
            is { Success: true } power)
        {
            ability = Program([], [new PreventCombatDamageByGroupThisTurnEffect(PreventCombatDamageByGroupThisTurnEffect.Group.PowerOrLess,
                int.Parse(power.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture))]);
            return true;
        }
        if (text == "Prevent all combat damage that would be dealt this turn by creatures with no +1/+1 counters on them.")
        {
            ability = Program([], [new PreventCombatDamageByCreaturesWithoutPlusOneCounterThisTurnEffect()]);
            return true;
        }
        if (text == "Prevent all combat damage that would be dealt by creatures other than target creature this turn.")
        {
            ability = Program([MagicTargets.Creature], [new PreventCombatDamageByCreaturesOtherThanTargetThisTurnEffect()]);
            return true;
        }
        return false;
    }
}
