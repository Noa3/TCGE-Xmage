// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"... return the chosen cards to the battlefield tapped." (Victimize): each chosen
/// creature card that is still in its controller's graveyard comes back tapped; a card that left
/// (CR 400.7) is a different object and stays where it is (CR 608.2c: do as much as possible).</summary>
internal sealed class ReturnChosenGraveyardCreaturesTappedEffect : EffectComponent
{
    public override string Id => "return-chosen-graveyard-creatures-tapped";
    public override string Describe() => "return the chosen cards to the battlefield tapped";

    public override void Resolve(EffectContext context)
    {
        foreach (var id in context.Targets.Distinct())
        {
            if (context.State.Cards.TryGet(id) is not { } card) continue;
            if (card.Zone != ZoneId.Of(ZoneKind.Graveyard, context.Controller)) continue;
            if (!context.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature)) continue;
            context.Runtime.MoveCardToBattlefieldTapped(id);
            context.Log($"Return {MagicCardNames.Name(context, card)} to the battlefield tapped.");
        }
    }
}
