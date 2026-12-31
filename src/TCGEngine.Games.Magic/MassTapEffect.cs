// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum MassTapGroup
{
    NonwhiteCreatures,
    CreaturesWithoutFlying,
    Artifacts,
    ControlledNonlands,
}

/// <summary>Changes the tapped state of an untargeted group in a single instruction.</summary>
internal sealed class MassTapEffect(MassTapGroup group) : EffectComponent
{
    public override string Id => group switch
    {
        MassTapGroup.NonwhiteCreatures => "tap_all_nonwhite_creatures",
        MassTapGroup.CreaturesWithoutFlying => "tap_all_creatures_without_flying",
        MassTapGroup.Artifacts => "tap_all_artifacts",
        MassTapGroup.ControlledNonlands => "untap_all_controlled_nonlands",
        _ => throw new InvalidOperationException("Unknown tap group."),
    };

    public override string Describe() => group switch
    {
        MassTapGroup.NonwhiteCreatures => "tap all nonwhite creatures",
        MassTapGroup.CreaturesWithoutFlying => "tap all creatures without flying",
        MassTapGroup.Artifacts => "tap all artifacts",
        MassTapGroup.ControlledNonlands => "untap all nonland permanents you control",
        _ => throw new InvalidOperationException("Unknown tap group."),
    };

    private bool Includes(EffectContext context, CardInstance card)
    {
        var state = context.State;
        bool HasType(string type) => MagicRules.HasCurrentType(state, card.Id, type);
        return group switch
        {
            MassTapGroup.NonwhiteCreatures => HasType(MagicCardTypes.Creature)
                && !MagicRules.HasCurrentColor(state, card.Id, "white"),
            MassTapGroup.CreaturesWithoutFlying => HasType(MagicCardTypes.Creature)
                && !MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying),
            MassTapGroup.Artifacts => HasType(MagicCardTypes.Artifact),
            MassTapGroup.ControlledNonlands => card.Controller == context.Controller && !HasType(MagicCardTypes.Land),
            _ => throw new InvalidOperationException("Unknown tap group."),
        };
    }

    public override void Resolve(EffectContext context)
    {
        var recipients = context.State.Battlefields.Where(card => Includes(context, card)).Select(card => card.Id).ToArray();
        if (group == MassTapGroup.ControlledNonlands)
            context.Runtime.UntapTogether(recipients);
        else
            context.Runtime.TapTogether(recipients);
    }
}
