// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Reveal the top card of target opponent's library. If it's a land, you gain 1 life.
/// Then that player shuffles their library." (Prophecy): the revealed card is looked at by all
/// players (logged), the life is gained only for a land, and the shuffle always happens.</summary>
internal sealed class ProphecyRevealEffect : EffectComponent
{
    public override string Id => "prophecy-reveal-top";
    public override string Describe() => "reveal the top card of target opponent's library; if it's a land, you gain 1 life; then that player shuffles their library";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } opponent) return;
        var library = ZoneId.Of(ZoneKind.Library, opponent.Id);
        if (context.State.TryGetZone(library, out var pile) && pile.Order.FirstOrDefault() is { } top && top.IsValid)
        {
            var definition = context.State.Cards.GetDefinition(top);
            context.Log($"{opponent.Id} reveals {definition.Name}.");
            if (definition.HasType(MagicCardTypes.Land))
                context.Runtime.GainLife(context.Controller, 1);
        }
        context.Runtime.ShuffleLibraryExcept(opponent.Id, []);
    }
}
