// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\AReturn all nonland permanents target player controls to their owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44RiversRebuke();

    [GeneratedRegex(@"\AReturn all artifacts and enchantments to their owners' hands\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44ReduceToDreams();

    [GeneratedRegex(@"\AReturn all artifacts you control to their owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44Retract();

    [GeneratedRegex(@"\AReturn each creature without a \+1/\+1 counter on it to its owner's hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44WaveGoodbye();

    [GeneratedRegex(@"\APut target artifact, creature, or enchantment on top of its owner's library\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44BanishmentDecree();

    [GeneratedRegex(@"\APut target artifact or creature on top of it's owner's library\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44RunAground();

    [GeneratedRegex(@"\APut a \+1/\+1 counter on target creature and untap it\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44BurstOfStrength();

    [GeneratedRegex(@"\APut a \+1/\+1 counter and a lifelink counter on target creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44UnexpectedFangs();

    [GeneratedRegex(@"\A(?<who>.+?) deals damage to target attacking or blocking creature equal to the number of creatures you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44Outflank();

    [GeneratedRegex(@"\ATarget creature fights another target creature\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44BloodFeud();

    [GeneratedRegex(@"\ATarget opponent discards two cards and you gain 2 life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch44PurgeTheProfane();

    private static readonly TargetSpec Batch44ArtifactCreatureEnchantment = new("target artifact, creature, or enchantment", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && (card.IsFaceDown || MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)));

    private static readonly TargetSpec Batch44ArtifactOrCreature = new("target artifact or creature", (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && (card.IsFaceDown || MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)));

    private static readonly TargetSpec Batch44FightTarget = MultiTargetGroup.Group(
        new TargetSpec("target creature", (state, chooser, id) => MagicTargets.Creature.IsLegalTarget(state, id, chooser)));

    private static bool IsBatch44SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch44Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch44SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch44RiversRebuke().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new ReturnAllToHandEffect(ReturnAllGroup.NonlandPermanentsTargetPlayerControls)]);
            return true;
        }
        if (Batch44ReduceToDreams().IsMatch(text))
        {
            ability = Program([], [new ReturnAllToHandEffect(ReturnAllGroup.ArtifactsAndEnchantments)]);
            return true;
        }
        if (Batch44Retract().IsMatch(text))
        {
            ability = Program([], [new ReturnAllToHandEffect(ReturnAllGroup.ArtifactsYouControl)]);
            return true;
        }
        if (Batch44WaveGoodbye().IsMatch(text))
        {
            ability = Program([], [new ReturnAllToHandEffect(ReturnAllGroup.CreaturesWithoutPlusOnePlusOneCounter)]);
            return true;
        }
        if (Batch44BanishmentDecree().IsMatch(text))
        {
            ability = Program([Batch44ArtifactCreatureEnchantment], [new PutPermanentOnOwnersLibraryEffect()]);
            return true;
        }
        if (Batch44RunAground().IsMatch(text))
        {
            ability = Program([Batch44ArtifactOrCreature], [new PutPermanentOnOwnersLibraryEffect()]);
            return true;
        }
        if (Batch44BurstOfStrength().IsMatch(text))
        {
            ability = Program([MagicTargets.Creature], [new AddCounterEffect(MagicCounters.PlusOnePlusOne), new UntapTargetEffect()]);
            return true;
        }
        if (Batch44UnexpectedFangs().IsMatch(text))
        {
            ability = Program([MagicTargets.Creature],
                [new AddCounterEffect(MagicCounters.PlusOnePlusOne), new AddCounterEffect(MagicKeywords.Lifelink)]);
            return true;
        }
        if (Batch44Outflank().Match(text) is { Success: true } outflank && IsBatch22Source(outflank.Groups["who"].Value, definition.Name))
        {
            ability = Program([ExactActivationBody.AttackingOrBlockingCreature],
                [new DamageTargetEffect(new CountCreaturesYouControl())]);
            return true;
        }
        if (Batch44BloodFeud().IsMatch(text))
        {
            ability = Program([Batch44FightTarget, Batch44FightTarget], [new CreatureFightEffect()]);
            return true;
        }
        if (Batch44PurgeTheProfane().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec(opponentsOnly: true)],
                [new DiscardEffect(2, "target player"), new ChangeLifeEffect(2)]);
            return true;
        }
        return false;
    }
}
