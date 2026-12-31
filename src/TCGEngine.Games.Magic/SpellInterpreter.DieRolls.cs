// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    /// <summary>
    /// An instant or sorcery whose text ends in a die roll with what its result does (CR 706.3-706.4), for the cards in
    /// <see cref="MagicDieRolls.Cards"/>: the sentences before the roll are read as the spell's program (they may choose its
    /// targets), every row as a spell program, and the roll closes the program. Rows may name a target only when the roll
    /// has no sentence before it and every row names the same one ("Target creature gets +X/+X ..., where X is the
    /// result"): the spell then targets it as it is cast. Null when anything does not read.
    /// </summary>
    internal static ICardAbility? ReadDieRollSpell(CardDefinition definition, MagicMana.ManaCost? cost)
    {
        if (MagicCardTypes.IsPermanent(definition.Types)
            || !(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
            || definition.OracleText.Split('$') is var printed && MagicDieRolls.MergeFields(printed)
                .Select(field => field.Trim()).Where(field => field.Length > 0).ToArray() is not [var field]
            || MagicDieRolls.Read(field) is not { } program
            || program.Lead.Length > 0 && program.Join != ". ")
            return null;

        IReadOnlyList<ICost> costs = [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))];
        IReadOnlyList<ITargetSpec> targets = [];
        IReadOnlyList<IEffect> before = [];
        if (program.Lead.Length > 0)
        {
            // The sentences before the roll are an ordinary program: its targets are chosen as the spell is cast (the roll
            // happens on resolution, CR 706.3b), and nothing in it may wait for an answer.
            if (Composed(Derived(definition, program.Lead + "."), cost) is not ActivatedAbility lead
                || lead.Effects.Count == 0 || lead.Effects.Any(ExactTriggerBody.IsQuestion))
                return null;
            (costs, targets, before) = (lead.Costs, lead.Targets, lead.Effects);
        }

        IReadOnlyList<ITargetSpec>? rowTargets = null;
        var rows = MagicDieRolls.ReadRows(program, row =>
        {
            if (Composed(Derived(definition, row), cost) is not ActivatedAbility read) return null;
            rowTargets ??= read.Targets;
            return read.Targets.Select(target => target.Describe()).SequenceEqual(rowTargets.Select(target => target.Describe()))
                ? read.Effects : null;
        });
        if (rows is null || rowTargets is { Count: > 0 } && (program.Lead.Length > 0 || rowTargets.Count != 1)) return null;
        return new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, costs,
            rowTargets is { Count: > 0 } ? rowTargets : targets, [.. before, new DieRollEffect(program.Sides, rows, definition.Name)], definition.OracleText);
    }
}
