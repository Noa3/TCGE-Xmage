// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The effects one effect carries inside it: a composite's parts, a "you may" / "you may pay ... If you do" / "pay N life"
/// payload, each target's instruction, a reflexive trigger's program, a counted program, the modes of a choice. Used where every
/// effect a program can reach must be seen (token registration, closed-domain admission).
/// </summary>
internal static class NestedEffects
{
    internal static IEnumerable<IEffect> Of(IEffect effect) => effect switch
    {
        CompositeEffect composite => composite.Effects,
        SyphonFleshEffect syphon => [syphon.Token],
        OptionalTriggerEffect optional => optional.Inner,
        OptionalPaymentEffect payment => payment.Inner,
        PayLifeThenEffect life => life.Inner,
        PayEnergyThenEffect energy => energy.Inner,
        EachTargetEffect each => each.Inner,
        ReflexiveTriggerEffect reflexive => reflexive.Effects,
        CountedProgramEffect counted => counted.Effects(),
        AnnouncedXProgramEffect announced => announced.Sample,
        EitherOrEffect either => either.First.Concat(either.Second),
        ChooseOneEffect choice => choice.Modes.SelectMany(mode => mode.Effects),
        DieRollEffect roll => roll.Rows.SelectMany(row => row.Effects),
        ModalTriggerModesEffect modal => modal.Modes.SelectMany(mode => mode.Effects),
        ConditionalClauseEffect clause => clause.Inner,
        ConditionalEffect condition => condition.Otherwise is { } otherwise ? [condition.Then, otherwise] : [condition.Then],
        CoinFlipEffect flip => new[] { flip.Then, flip.Otherwise }.OfType<IEffect>(),
        KickedEffect kicked => kicked.Inner,
        UnkickedEffect unkicked => unkicked.Inner,
        KinshipRevealEffect kinship => kinship.Tail,
        MayDiscardThenEffect discard => discard.Then,
        SacrificeOwnPermanentEffect sacrifice => sacrifice.Then,
        ScryChoiceEffect scry => scry.Then,
        TopCardsPickEffect pick => pick.AfterPick,
        TargetPlayerProxyEffect proxy => proxy.Inner,
        TargetSlotEffect slot => slot.Inner,
        OverloadedEffect overloaded => overloaded.Inner,
        SequentialEffects sequence => sequence.Effects,
        _ => [],
    };

    /// <summary>The effect and everything nested in it, depth-first, to a bounded depth.</summary>
    internal static IEnumerable<IEffect> Deep(IEffect effect, int depth = 0)
    {
        yield return effect;
        if (depth >= 8) yield break;
        foreach (var nested in Of(effect))
            foreach (var inner in Deep(nested, depth + 1))
                yield return inner;
    }
}
