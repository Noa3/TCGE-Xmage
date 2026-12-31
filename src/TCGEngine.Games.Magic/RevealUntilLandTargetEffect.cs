// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target player reveals cards from the top of their library until they reveal a land card, then puts those cards into
/// their graveyard." (Undercity Informer): the activation body of <see cref="RevealUntilLandMillEffect"/> for one targeted
/// player. The revealed cards up to and including the first land card go to that player's graveyard; a library without a
/// land card is revealed and put there whole (CR 701.20a).
/// </summary>
internal sealed class RevealUntilLandMillTargetEffect : EffectComponent
{
    internal const string Sentence =
        "Target player reveals cards from the top of their library until they reveal a land card, then puts those cards into their graveyard.";

    public override string Id => "reveal-until-land-mill-target";
    public override string Describe() =>
        "target player reveals cards from the top of their library until they reveal a land card, then puts those cards into their graveyard";

    /// <summary>The activation body, read whole: the targeted player and the effect, or null for any other text.</summary>
    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(string body) =>
        body.Trim() == Sentence ? ([new PlayerTargetSpec()], [new RevealUntilLandMillTargetEffect()]) : null;

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { HasLost: false } player) return;
        var revealed = new List<CardInstanceId>();
        foreach (var id in ctx.State.Zone(ZoneId.Of(ZoneKind.Library, player.Id)).Order.ToArray())
        {
            revealed.Add(id);
            if (ctx.State.Cards.GetDefinition(id).HasType(MagicCardTypes.Land)) break;
        }
        foreach (var id in revealed)
        {
            ctx.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, player.Id));
            ctx.Log($"{ctx.State.Cards.GetDefinition(id).Name} is put into {player.Id}'s graveyard.");
        }
        ctx.Log($"{player.Id} reveals {revealed.Count} card(s) until a land card.");
    }
}
