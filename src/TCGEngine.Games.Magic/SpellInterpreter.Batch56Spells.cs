// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private static readonly TargetSpec Batch56DamagedYouCreature = new("target creature that dealt damage to you this turn",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            && DealtDamageToPlayerThisTurn.Has(state, card, chooser));

    private static bool IsBatch56SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch56Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch56SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Exile target creature that dealt damage to you this turn.")
        {
            ability = Program([Batch56DamagedYouCreature], [new ExileEffect()]);
            return true;
        }
        if (text == "Destroy all creatures that dealt damage to you this turn.")
        {
            ability = Program([], [new DestroyAllCreaturesThatDealtDamageToYouThisTurnEffect()]);
            return true;
        }
        if (text == $"{definition.Name} deals 2 damage to each creature dealt damage this turn.")
        {
            ability = Program([], [new DamageEachCreatureDealtDamageThisTurnEffect(2)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Destroy all creatures that dealt damage to you this turn." (Retaliate).</summary>
internal sealed class DestroyAllCreaturesThatDealtDamageToYouThisTurnEffect : EffectComponent
{
    public override string Id => "destroy-all-creatures-that-dealt-damage-to-you-this-turn";
    public override string Describe() => "destroy all creatures that dealt damage to you this turn";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && DealtDamageToPlayerThisTurn.Has(context.State, card, context.Controller))
            .Select(card => card.Id).ToArray();
        foreach (var id in victims) context.Runtime.DestroyPermanent(id, "Retaliate");
        context.Log($"Destroyed {victims.Length} creature(s) that dealt damage this turn.");
    }
}

/// <summary>"~ deals 2 damage to each creature dealt damage this turn." (Inflame).</summary>
internal sealed class DamageEachCreatureDealtDamageThisTurnEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => $"damage-each-creature-dealt-damage-this-turn:{Amount}";
    public override string Describe() => $"deal {Amount} damage to each creature dealt damage this turn";

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature) && card.Damage > 0)
            .Select(card => card.Id).ToArray();
        MagicRules.DealSourceDamageToPermanents(context.State, context.Runtime, context.Resolution.Source, victims, Amount, "Inflame");
        context.Log($"Dealt {Amount} damage to {victims.Length} creature(s) dealt damage this turn.");
    }
}
