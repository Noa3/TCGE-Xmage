// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy each nonland permanent with converted mana cost X whose controller was dealt combat
/// damage by Steel Hellkite this turn." (Steel Hellkite): the damaged controllers are read from this
/// turn's combat player-damage events dealt by this source.
/// </summary>
internal sealed class DestroyEachDamagedBySourceEffect(int manaValue) : EffectComponent
{
    internal int ManaValue { get; } = manaValue;
    public override string Id => $"destroy-each-mv-damaged-by:{ManaValue}";
    public override string Describe() => $"destroy each nonland permanent with mana value {ManaValue} whose controller was dealt combat damage by this source this turn";

    public override void Resolve(EffectContext ctx)
    {
        var damaged = new HashSet<PlayerId>();
        foreach (var dealt in ctx.State.Events.OfType<PlayerDamageDealtEvent>())
            if (dealt.TurnNumber == ctx.State.TurnNumber && dealt.Damage.Source == ctx.Resolution.Source && dealt.Damage.IsCombat)
                damaged.Add(dealt.Damage.Target);
        foreach (var permanent in ctx.State.Battlefields.ToArray())
        {
            if (permanent.IsFaceDown || !damaged.Contains(permanent.Controller)) continue;
            if (MagicRules.HasCurrentType(ctx.State, permanent.Id, MagicCardTypes.Land)) continue;
            if (MagicPermanentManaValue.Of(ctx.State, permanent) != ManaValue) continue;
            ctx.Runtime.DestroyPermanent(permanent.Id, Describe(), allowRegeneration: true);
        }
    }
}
