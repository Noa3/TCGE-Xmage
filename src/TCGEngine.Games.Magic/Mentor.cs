// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Mentor (CR 702.134): "Whenever this creature attacks, put a +1/+1 counter on target attacking creature with lesser power."
/// An own-attack trigger on the generic single-target path; "with lesser power" compares with the mentor itself, so it is
/// checked where the target is chosen (MagicRules.EntryTargetCandidates / PutWaitingTriggerOnStack) and again on resolution.
/// </summary>
internal static partial class Mentor
{
    [GeneratedRegex(@"\AMentor(?:\s*(?:<i>)?\(Whenever this creature attacks, put a \+1/\+1 counter on target attacking creature with lesser power\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        MagicCardTypes.IsPermanent(card.Types) && Line().IsMatch(line.Trim())
            ? new TriggeredAbility($"{card.Id}:event{index}", "Mentor", TriggerType.OnAttacks, [], [new EntryPermanentTargetSpec("attacking creature")],
                [new MentorCounterEffect()], line.Trim(), [new BattleCryRecipe.SelfDeclaredAttackCondition()])
            : null;

    /// <summary>Whether <paramref name="target"/> has less power than the mentor (its source) for this ability.</summary>
    internal static bool AllowsTarget(MatchState state, ICardAbility ability, CardInstanceId source, CardInstanceId target) =>
        ability.Effects is not [MentorCounterEffect]
        || state.Cards.TryGet(target) is { } card && state.Cards.TryGet(source) is { } mentor
            && MagicRules.PowerOf(state, card) < MagicRules.PowerOf(state, mentor);
}

/// <summary>Mentor's instruction: one +1/+1 counter on the target if it is still attacking with less power than the mentor.</summary>
internal sealed class MentorCounterEffect : EffectComponent
{
    public override string Id => "mentor:counter";
    public override string Describe() => "put a +1/+1 counter on target attacking creature with lesser power";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } card) return;
        // CR 608.2b: an illegal target at resolution; the mentor's last known power when it has left (its printed power).
        var mentorPower = context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } mentor
            ? MagicRules.PowerOf(context.State, mentor) : context.State.Cards.GetDefinition(context.Resolution.Source).Stats.Power;
        if (MagicRules.PowerOf(context.State, card) >= mentorPower) return;
        context.Runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, 1);
    }
}
