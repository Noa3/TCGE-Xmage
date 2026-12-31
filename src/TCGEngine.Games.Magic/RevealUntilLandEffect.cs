// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent reveals cards from the top of their library until they reveal a land
/// card, then puts those cards into their graveyard." (Consuming Aberration): each
/// opponent in turn order reveals from the top until (including) the first land card,
/// and those cards go to their graveyard.
/// </summary>
internal sealed class RevealUntilLandMillEffect : EffectComponent
{
    public override string Id => "reveal-until-land-mill";
    public override string Describe() => "each opponent reveals cards from the top of their library until they reveal a land card, then puts those cards into their graveyard";

    public override void Resolve(EffectContext ctx)
    {
        foreach (var opponent in ctx.State.OpponentsOf(ctx.Controller)
                     .Where(player => !player.HasLost).Select(player => player.Id).ToArray())
        {
            var revealed = new List<CardInstanceId>();
            foreach (var id in ctx.State.Zone(ZoneId.Of(ZoneKind.Library, opponent)).Order.ToArray())
            {
                revealed.Add(id);
                if (ctx.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)) break;
            }
            foreach (var id in revealed)
            {
                ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, opponent));
                ctx.Log($"{ctx.State.Cards.GetDefinition(id).Name} is put into {opponent}'s graveyard.");
            }
            if (revealed.Count > 0)
                ctx.Log($"{opponent} reveals {revealed.Count} card(s) until a land card.");
        }
    }
}
