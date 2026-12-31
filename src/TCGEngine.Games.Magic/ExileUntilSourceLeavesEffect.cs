// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile target ... until ~ leaves the battlefield." (CR 610.3): the exiled card is linked to the source by a TurnBound
/// entry on the source and returns to the battlefield under its owner's control as soon as the source leaves. A source that
/// already left when the effect resolves exiles nothing (CR 610.3c).
/// </summary>
internal sealed class ExileUntilSourceLeavesEffect(ExiledCardGrant? grant = null) : EffectComponent
{
    internal const string Marker = "magic.exiled-until-source-leaves";
    /// <summary>"You may cast that card for as long as it remains exiled ..." (Hostage Taker), or null.</summary>
    internal ExiledCardGrant? Grant { get; } = grant;
    public override string Id => Grant is null ? "exile-until-source-leaves" : "exile-until-source-leaves:" + Grant.Key;
    public override string Describe() => "exile the target until this permanent leaves the battlefield" + (Grant is null ? "" : "; " + Grant.Text);

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source
            || ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
        if (ctx.State.Cards.Get(target.Id).Zone.Kind != ZoneKind.Exile) return;
        source.TurnBound.Add(new TurnBoundEffect(Marker, target.Id.Value.ToString(CultureInfo.InvariantCulture), null));
        ctx.Log($"{ctx.State.Cards.GetDefinition(target.Id).Name} is exiled until {ctx.State.Cards.GetDefinition(source.Id).Name} leaves the battlefield.");
        Grant?.Apply(ctx, ctx.State.Cards.Get(target.Id));
    }

    /// <summary>
    /// A card that leaves exile is a new object (CR 400.7): a card cast from exile (Hostage Taker) does not return when the source
    /// leaves, also not after it was exiled again by something else. Drops every link to <paramref name="card"/>.
    /// </summary>
    internal static void Unlink(MatchState state, CardInstanceId card)
    {
        var key = card.Value.ToString(CultureInfo.InvariantCulture);
        foreach (var source in state.Cards.All())
            if (source.TurnBound.Count > 0) source.TurnBound.RemoveAll(effect => effect.Kind == Marker && effect.Keyword == key);
    }

    /// <summary>Returns every card this source exiled, after the source left the battlefield.</summary>
    internal static void ReturnLinked(MatchState state, CardInstanceId sourceId, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(sourceId) is not { } source || !source.HasTurnBound(Marker)) return;
        var linked = source.TurnBound.Where(effect => effect.Kind == Marker).ToArray();
        source.TurnBound.RemoveAll(effect => effect.Kind == Marker);
        foreach (var link in linked)
        {
            if (!long.TryParse(link.Keyword, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || state.Cards.TryGet(new CardInstanceId(value)) is not { Zone.Kind: ZoneKind.Exile } exiled) continue;
            exiled.Controller = exiled.Owner;
            runtime.MoveCard(exiled.Id, ZoneId.Battlefield);
            runtime.Log($"{state.Cards.GetDefinition(exiled.Id).Name} returns to the battlefield.");
        }
    }
}
