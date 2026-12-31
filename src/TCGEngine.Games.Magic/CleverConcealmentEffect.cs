// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Any number of target nonland permanents you control phase out." (Clever
/// Concealment): each chosen permanent phases out (attachments with it, CR 702.26g) until
/// its controller's next untap step phases it back in.</summary>
internal sealed class PhaseOutTargetsEffect : EffectComponent
{
    public override string Id => "phase-out-targets";
    public override string Describe() => "any number of target nonland permanents you control phase out";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var phased = new HashSet<CardInstanceId>();
        foreach (var id in context.Resolution.Targets.Distinct())
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card
                || card.Controller != context.Controller || card.PhasedOut
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)) continue;
            card.PhasedOut = true;
            phased.Add(id);
            context.Log($"{state.Cards.GetDefinition(id).Name} phases out.");
        }
        // Attachments phase out with their host (CR 702.26g), transitively.
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var card in state.Battlefields)
            {
                if (card.AttachedTo is { } host && phased.Contains(host) && !phased.Contains(card.Id))
                {
                    card.PhasedOut = true;
                    phased.Add(card.Id);
                    changed = true;
                }
            }
        }
    }
}
