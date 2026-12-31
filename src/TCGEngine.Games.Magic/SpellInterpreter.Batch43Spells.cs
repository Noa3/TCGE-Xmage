// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADestroy target artifact or enchantment and up to one other target artifact or enchantment\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch43RelicCrush();

    [GeneratedRegex(@"\ATarget creature gets \+1/\+1 and gains your choice of deathtouch or lifelink until end of turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch43AlchemistsGift();

    [GeneratedRegex(@"\AUntil end of turn, target creature you control gets \+3/\+3 and other creatures you control get \+1/\+1\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch43SigilBlessing();

    [GeneratedRegex(@"\AUntil end of turn, creatures you control get \+1/\+1 and creatures your opponents control get -1/-1\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch43ZealousPersecution();

    [GeneratedRegex(@"\AUntil end of turn, target creature you control gets \+1/\+1 and target creature an opponent controls gets -1/-1\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch43Skulduggery();

    private static bool IsBatch43SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && definition.Types.Count == 1;

    private static bool TryReadBatch43Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch43SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch43RelicCrush().IsMatch(text))
        {
            ability = Program([new UpToTargetsSpec(MagicTargets.ArtifactOrEnchantment, 2, 1)],
                [new EachTargetEffect(2, [new DestroyEffect()])]);
            return true;
        }
        if (Batch43AlchemistsGift().IsMatch(text))
        {
            ability = Program([MagicTargets.Creature],
                [new ModifyStatsEffect(1, 1, "until end of turn"), new ChooseDeathtouchOrLifelinkEffect()]);
            return true;
        }
        if (Batch43SigilBlessing().IsMatch(text))
        {
            ability = Program([MagicTargets.CreatureYouControl], [new SigilBlessingEffect()]);
            return true;
        }
        if (Batch43ZealousPersecution().IsMatch(text))
        {
            ability = Program([], [new ModifyControlledCreatureStatsEffect(1, 1), new ModifyOpponentCreatureStatsEffect(-1, -1)]);
            return true;
        }
        if (Batch43Skulduggery().IsMatch(text))
        {
            ability = Program([MagicTargets.CreatureYouControl, ModalBatch28Targets.OpponentCreature],
                [new PumpTwoTargetsEffect(1, 1, -1, -1)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Target creature gets +1/+1 and gains your choice of deathtouch or lifelink until end of turn." (Alchemist's Gift).</summary>
internal sealed class ChooseDeathtouchOrLifelinkEffect : ResolutionChoiceEffect
{
    public override string Id => "choose-deathtouch-or-lifelink";
    public override string Describe() => "that creature gains deathtouch or lifelink until end of turn";
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose deathtouch or lifelink.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [new DecisionOption("deathtouch", "Deathtouch"), new DecisionOption("lifelink", "Lifelink")];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is ["deathtouch" or "lifelink"]
            ? [new GrantKeywordUntilEndOfTurnEffect(KeywordGrantSubject.Target, 0, selected[0])] : [];
}

/// <summary>"Target creature you control gets +3/+3 and other creatures you control get +1/+1 until end of turn." (Sigil Blessing).</summary>
internal sealed class SigilBlessingEffect : EffectComponent
{
    public override string Id => "sigil-blessing";
    public override string Describe() => "target creature you control gets +3/+3 and other creatures you control get +1/+1 until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { } target) return;
        var others = context.State.Battlefields
            .Where(card => card.Controller == context.Controller && card.Id != target.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        new ModifyStatsEffect(3, 3, "until end of turn").ApplyTo(context, target);
        foreach (var card in others)
            new ModifyStatsEffect(1, 1, "until end of turn").ApplyTo(context, card);
    }
}
