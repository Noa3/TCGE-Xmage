// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Shuffle [this spell] into its owner's library." As the last instruction of a resolving spell, it takes the card off the
/// stack, so the normal "spell goes to the graveyard" step finds nothing left to move. A spell that never resolves
/// (illegal target, countered) does not run its effects and therefore goes to the graveyard as usual.
/// </summary>
internal sealed class ShuffleSelfIntoOwnersLibraryEffect : EffectComponent
{
    public override string Id => "shuffle_self_into_owners_library";
    public override string Describe() => "shuffle this spell into its owner's library";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Stack } spell) return;
        var library = ZoneId.Of(ZoneKind.Library, spell.Owner);
        ctx.Runtime.MoveCard(spell.Id, library);
        ctx.Runtime.Shuffle(library);
    }
}

/// <summary>"shuffle your graveyard into your library" (Feldon's Cane, Elixir of Immortality's half).</summary>
internal sealed class ShuffleGraveyardIntoLibraryEffect : EffectComponent
{
    public override string Id => "shuffle_graveyard_into_library";
    public override string Describe() => "shuffle your graveyard into your library";

    public override void Resolve(EffectContext ctx)
    {
        var library = ZoneId.Of(ZoneKind.Library, ctx.Controller);
        foreach (var card in ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, ctx.Controller)).Order.ToArray())
            ctx.Runtime.MoveCard(card, library);
        ctx.Runtime.Shuffle(library);
    }
}

/// <summary>"put ~ on top of its owner's library" as an instruction of the permanent itself (Wayward Soul).</summary>
internal sealed class SourceToLibraryTopEffect : EffectComponent
{
    public override string Id => "source_to_library_top";
    public override string Describe() => "put this permanent on top of its owner's library";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source
            || source.Zone.Kind is not (ZoneKind.Battlefield or ZoneKind.Graveyard)) return;
        ctx.Runtime.MoveCardToLibraryTop(source.Id, source.Owner);
    }
}

/// <summary>"Double target player's life total": that player gains life equal to their current total (a negative total loses).</summary>
internal sealed class DoubleTargetPlayersLifeEffect : EffectComponent
{
    public override string Id => "double_target_players_life_total";
    public override string Describe() => "double target player's life total";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.PlayerTargetOrNull(0) is not { } target)
        {
            ctx.Log("The target player is gone.");
            return;
        }
        var life = target.Life;
        if (life > 0) ctx.Runtime.GainLife(target.Id, life);
        else if (life < 0) ctx.Runtime.LoseLife(target.Id, -life);
    }
}

/// <summary>
/// "Exile [this spell]." as the last instruction of a resolving instant or sorcery (CR 608.2n): the card goes to exile instead
/// of its owner's graveyard. A copy (the original card still waits on the stack) exiles nothing.
/// </summary>
internal sealed class ExileSelfSpellEffect : EffectComponent
{
    public override string Id => "exile_self_spell";
    public override string Describe() => "exile this spell";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Stack } spell
            || ctx.State.Stack.Any(entry => entry.SourceCard == spell.Id)) return;
        ctx.Runtime.MoveCard(spell.Id, ZoneId.Of(ZoneKind.Exile, spell.Owner));
    }
}
