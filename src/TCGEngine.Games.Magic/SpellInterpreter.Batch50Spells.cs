// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AIf target player has exactly 10 life, (?<who>.+) deals 10 damage to that player\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch50Hidetsugu();

    private static bool IsBatch50SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch50Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch50SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var raw = program.Trim();
        var text = raw.StartsWith("Domain -- ", StringComparison.Ordinal) ? raw["Domain -- ".Length..]
            : raw.StartsWith("Domain - ", StringComparison.Ordinal) ? raw["Domain - ".Length..]
            : raw;
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (text == "Each player's life total becomes the number of creatures they control.")
        {
            ability = Program([], [new EachPlayerLifeBecomesCreatureCountEffect()]);
            return true;
        }
        if (text == "Two target creatures each get +2/+2 until end of turn.")
        {
            var slot = MultiTargetGroup.Group(MagicTargets.Creature);
            ability = Program([slot, slot],
                [new EachTargetEffect(2, [new ModifyStatsEffect(2, 2, "until end of turn")])]);
            return true;
        }
        if (text == "Two target creatures you control each get +2/+2 and gain flying until end of turn.")
        {
            var slot = MultiTargetGroup.Group(MagicTargets.CreatureYouControl);
            ability = Program([slot, slot],
                [new EachTargetEffect(2,
                    [new ModifyStatsEffect(2, 2, "until end of turn"),
                     new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, MagicKeywords.Flying)])]);
            return true;
        }
        if (text is "Target creature gets +1/+1 until end of turn for each basic land type among lands you control."
            or "Target creature gets -1/-1 until end of turn for each basic land type among lands you control.")
        {
            if (ForEachCount.Read("basic land type among lands you control", definition.Name) is not { } domain) return false;
            var sign = text.StartsWith("Target creature gets +", StringComparison.Ordinal) ? 1 : -1;
            ability = Program([MagicTargets.Creature], [new CountedTargetPumpEffect(sign, sign, "basic land type among lands you control", domain)]);
            return true;
        }
        if (text == "Target player draws a card for each basic land type among lands they control.")
        {
            ability = Program([new PlayerTargetSpec()], [new DrawTargetPlayerEffect(new CountBasicLandTypesControlledByTargetPlayer(0))]);
            return true;
        }
        if (text == $"{definition.Name} deals 2 damage to each creature with shadow.")
        {
            ability = Program([], [new FixedDamageSweepInstruction(2,
                new VariableDamageSweepInstruction(VariableDamageCreatureFilter.WithShadow, VariableDamageSweepTail.None))]);
            return true;
        }
        if (Batch50Hidetsugu().Match(text) is { Success: true } hidetsugu && hidetsugu.Groups["who"].Value == definition.Name)
        {
            ability = Program([new PlayerTargetSpec()], [new DamageTargetPlayerIfLifeExactlyEffect(10, 10)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Each player's life total becomes the number of creatures they control." (Biorhythm).</summary>
internal sealed class EachPlayerLifeBecomesCreatureCountEffect : EffectComponent
{
    public override string Id => "each-player-life-becomes-creature-count";
    public override string Describe() => "each player's life total becomes the number of creatures they control";

    public override void Resolve(EffectContext context)
    {
        foreach (var player in context.State.Players.Where(player => !player.HasLost).ToArray())
        {
            var creatures = context.State.Battlefields.Count(card => card.Controller == player.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature));
            var difference = creatures - player.Life;
            if (difference > 0) context.Runtime.GainLife(player.Id, difference);
            else if (difference < 0) context.Runtime.LoseLife(player.Id, -difference);
            context.Log($"{player.Id}'s life total becomes {creatures}.");
        }
    }
}

/// <summary>"If target player has exactly 10 life, ~ deals 10 damage to that player." (Hidetsugu's Second Rite).</summary>
internal sealed class DamageTargetPlayerIfLifeExactlyEffect(int exactLife, int damage) : EffectComponent
{
    internal int ExactLife { get; } = exactLife;
    internal int Damage { get; } = damage;
    public override string Id => $"damage-target-player-if-life:{ExactLife}:{Damage}";
    public override string Describe() => $"if target player has exactly {ExactLife} life, deal {Damage} damage to that player";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target || target.Life != ExactLife) return;
        context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, target.Id, Damage));
    }
}
