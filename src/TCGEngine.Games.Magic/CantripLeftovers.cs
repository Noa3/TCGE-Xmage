// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Target player can't play lands this turn." (Solfatara): stamped on the player's
/// resources for the current turn and refused by MagicCardPool.LandPlayRestriction.</summary>
internal sealed class CantPlayLandsThisTurnEffect : EffectComponent
{
    internal const string ResourceKey = "magic.cant-play-lands.turn";

    public override string Id => "cant-play-lands-this-turn";
    public override string Describe() => "target player can't play lands this turn";

    public override void Resolve(EffectContext context)
    {
        var player = context.PlayerTargetOrNull(0)?.Id ?? context.Controller;
        context.State.Player(player).Resources.Set(ResourceKey, context.State.TurnNumber);
        context.Log($"{player} can't play lands this turn.");
    }
}

/// <summary>Join the Dead: the target creature gets -5/-5, or -10/-10 instead with descend 4
/// (four or more permanent cards in the controller's graveyard).</summary>
internal sealed class JoinDeadEffect : EffectComponent
{
    public override string Id => "join-the-dead";
    public override string Describe() => "target creature gets -5/-5 until end of turn (-10/-10 with descend 4)";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        var descend = context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, context.Controller)).Order
            .Count(id => MagicCardTypes.IsPermanent(context.State.Cards.GetDefinition(id).Types));
        var amount = descend >= 4 ? -10 : -5;
        new ModifyStatsEffect(amount, amount, "until end of turn").ApplyTo(context, target);
    }
}
