// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You and target opponent each flip a coin. ~ deals N damage to each player whose coin
/// comes up tails. Repeat this process until both players' coins come up heads on the
/// same flip." (Mana Clash): both players toss together each round; tails take the
/// damage; the process repeats until a round is heads for both (or a player leaves).
/// </summary>
internal sealed class ManaClashEffect(int damage) : EffectComponent
{
    internal int DamageAmount { get; } = damage;

    public override string Id => "mana-clash";
    public override string Describe() =>
        $"you and target opponent each flip a coin; Mana Clash deals {DamageAmount} damage to each player whose coin comes up tails; repeat until both coins come up heads on the same flip";

    public override void Resolve(EffectContext context)
    {
        var opponent = context.PlayerTargetOrNull(0);
        if (opponent is not { } foeState || foeState.HasLost) return;
        var foe = foeState.Id;
        var you = context.Controller;
        if (context.State.Player(you).HasLost) return;
        var caption = context.State.Cards.TryGet(context.Resolution.Source) is { IsFaceDown: false } source
            ? context.State.Cards.GetDefinition(source.Id).Name
            : Describe();
        var tosser = new CoinTosser(context.Runtime) { Caption = caption };
        for (var round = 0; round < 10000; round++)
        {
            var youHeads = tosser.Toss(you, Describe()).Face == CoinFace.Heads;
            var foeHeads = tosser.Toss(foe, Describe()).Face == CoinFace.Heads;
            if (!youHeads)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, you, you, DamageAmount));
            if (!foeHeads)
                context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, you, foe, DamageAmount));
            if (youHeads && foeHeads) break;
            if (context.State.Player(you).HasLost || context.State.Player(foe).HasLost) break;
        }
    }
}
