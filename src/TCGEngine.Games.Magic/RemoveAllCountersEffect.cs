// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Remove all counters from target permanent." (Vampire Hexmage): every counter of
/// every kind leaves the targeted permanent.</summary>
internal sealed class RemoveAllCountersEffect : EffectComponent
{
    public override string Id => "remove-all-counters";

    public override string Describe() => "remove all counters from target permanent";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (target.Counters.Count == 0)
        {
            context.Log($"{MagicCardNames.Name(context, target)} has no counters to remove.");
            return;
        }
        target.Counters.Clear();
        context.Log($"{MagicCardNames.Name(context, target)} loses all counters.");
    }
}
