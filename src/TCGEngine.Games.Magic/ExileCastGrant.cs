// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A targeted exile followed by a cast/play permission for the exiled card (CR 610.3, 609.4b):
/// "exile another target artifact or creature until ~ leaves the battlefield. You may cast that card for as long as it remains
/// exiled, and you may spend mana as though it were mana of any type to cast that spell." (Hostage Taker) and
/// "exile target instant or sorcery card from an opponent's graveyard. You may cast that card this turn, and you may spend mana
/// as though it were mana of any type to cast that spell. If that card would be put into a graveyard this turn, exile it
/// instead." (Dire Fleet Daredevil). The first sentence is read by the ordinary targeted readers; only its plain exile
/// (from the battlefield until the source leaves, or from a graveyard) takes the permission.
/// </summary>
internal static partial class TargetedTriggerBody
{
    [GeneratedRegex(@"\A(?<head>exile (?:another )?target .+?)\. You may (?<verb>cast|play) (?:that card|it) (?<until>this turn|(?:for )?as long as it remains exiled)"
        + @"(?:, and you may spend mana as though it were mana of any (?<spend>type|color) to cast (?:that spell|it))?\."
        + @"(?<instead> If (?:that card|that spell) would be put into a graveyard this turn, exile it instead\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ExileThenGrant();

    private static TargetedBody? ExileGrantBody(string body, string cardName, bool allowSpellBody, bool another)
    {
        if (ExileThenGrant().Match(body.Trim()) is not { Success: true } match) return null;
        var head = match.Groups["head"].Value + ".";
        if (ReadOwn(head, cardName, allowSpellBody, another) is not { Effects: [var exile] } read
            || exile is not (ExileUntilSourceLeavesEffect { Grant: null } or ExileEffect)
            || exile is ExileEffect && !IsAnyGraveyardCardSpec(read.Spec)) return null;
        var lands = match.Groups["verb"].Value == "play";
        var duration = match.Groups["until"].Value == "this turn" ? ImpulseDuration.ThisTurn : ImpulseDuration.WhileExiled;
        var spend = match.Groups["spend"].Value switch { "type" => ImpulseSpend.AnyType, "color" => ImpulseSpend.AnyColor, _ => ImpulseSpend.Printed };
        var grant = new ExiledCardGrant(lands, duration, spend, match.Groups["instead"].Success);
        // "If that card would be put into a graveyard this turn" only reads with the this-turn grant it is printed with.
        if (grant.ExileInstead && duration != ImpulseDuration.ThisTurn) return null;
        return new TargetedBody(read.Spec, [exile is ExileUntilSourceLeavesEffect ? new ExileUntilSourceLeavesEffect(grant) : new ExileGraveyardCardWithGrantEffect(grant)]);
    }
}

/// <summary>The permission an exile gives its controller over the exiled card.</summary>
internal sealed record ExiledCardGrant(bool Lands, ImpulseDuration Duration, ImpulseSpend Spend, bool ExileInstead)
{
    internal const string ExileInsteadKind = "magic.exile-instead-of-graveyard";

    internal string Key => $"{(Lands ? "play" : "cast")}:{Duration}:{Spend}{(ExileInstead ? ":instead" : "")}";

    internal string Text => $"you may {(Lands ? "play" : "cast")} it "
        + (Duration == ImpulseDuration.ThisTurn ? "this turn" : "for as long as it remains exiled")
        + Spend switch { ImpulseSpend.AnyType => ", spending mana as though it were mana of any type", ImpulseSpend.AnyColor => ", spending mana as though it were mana of any color", _ => "" };

    /// <summary>Grants the permission on the exiled card (ImpulsePermission) and, with "exile it instead", marks the card for
    /// this turn: wherever it would be put into a graveyard this turn, it is exiled instead (CR 614.1a, Flashback.ReplaceDestination).</summary>
    internal void Apply(EffectContext ctx, CardInstance exiled)
    {
        ImpulsePermission.Grant(exiled, ctx.Controller, Lands, Duration == ImpulseDuration.ThisTurn ? ctx.State.TurnNumber : int.MaxValue,
            anyColor: Spend == ImpulseSpend.AnyType, anyColorOnly: Spend == ImpulseSpend.AnyColor);
        if (ExileInstead)
        {
            exiled.TurnBound.RemoveAll(effect => effect.Kind == ExileInsteadKind);
            exiled.TurnBound.Add(new TurnBoundEffect(ExileInsteadKind, null, ctx.State.TurnNumber));
        }
        var name = ctx.State.Cards.GetDefinition(exiled.Id).Name;
        var player = ctx.State.Player(ctx.Controller).DisplayName;
        ctx.Log((Lands, Duration == ImpulseDuration.ThisTurn) switch
        {
            (false, true) => $"{player} may cast {name} from exile this turn.",
            (false, false) => $"{player} may cast {name} for as long as it remains exiled.",
            (true, true) => $"{player} may play {name} from exile this turn.",
            (true, false) => $"{player} may play {name} for as long as it remains exiled.",
        });
    }

    internal static bool ExilesInstead(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == ExileInsteadKind && effect.ExpiresOnTurn == state.TurnNumber);
}

/// <summary>"exile target ... card from &lt;a/an opponent's/your&gt; graveyard. You may cast that card this turn ..." (Dire Fleet Daredevil).</summary>
internal sealed class ExileGraveyardCardWithGrantEffect(ExiledCardGrant grant) : EffectComponent
{
    internal ExiledCardGrant Grant { get; } = grant;
    public override string Id => "exile-graveyard-card-grant:" + Grant.Key;
    public override string Describe() => "exile the target card; " + Grant.Text;

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Graveyard } target) return;
        ctx.Runtime.MoveCard(target.Id, ZoneId.Of(ZoneKind.Exile, target.Owner));
        if (ctx.State.Cards.TryGet(target.Id) is not { Zone.Kind: ZoneKind.Exile } exiled) return;
        ctx.Log($"{ctx.State.Cards.GetDefinition(exiled.Id).Name} is exiled from a graveyard.");
        Grant.Apply(ctx, exiled);
    }
}
