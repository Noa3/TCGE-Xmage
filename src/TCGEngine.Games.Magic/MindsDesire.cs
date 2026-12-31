// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Shuffle your library." (Mind's Desire): the controller's library shuffles.</summary>
internal sealed class ShuffleLibraryEffect : EffectComponent
{
    public override string Id => "shuffle-library";
    public override string Describe() => "shuffle your library";

    public override void Resolve(EffectContext context)
    {
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
        context.Log($"{context.Controller} shuffles their library.");
    }
}
