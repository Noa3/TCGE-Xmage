// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "The next creature card you play this turn can be played as though it had flash." (Scout's
/// Warning; Quicken for sorceries): a one-shot permission stamped on the player for this turn
/// (their resources under the kind's key), consumed by the next matching cast in
/// MagicRules.CompleteSpellCast and honoured as instant timing in ValidatePlayCard.
/// </summary>
internal static class NextFlashGrant
{
    private static string Key(string kind) => "magic.next-flash:" + kind;

    internal static bool Applies(MatchState state, PlayerId player, CardDefinition definition, string kind) =>
        state.Player(player).Resources[Key(kind)] == state.TurnNumber
        && definition.HasType(kind == "creature" ? MagicCardTypes.Creature : MagicCardTypes.Sorcery);

    internal static void Consume(MatchState state, PlayerId player, CardDefinition definition)
    {
        foreach (var kind in new[] { "creature", "sorcery" })
            if (Applies(state, player, definition, kind))
                state.Player(player).Resources.Set(Key(kind), 0);
    }

    internal static void Grant(PlayerState player, string kind, int turn) =>
        player.Resources.Set(Key(kind), turn);
}

/// <summary>"The next &lt;kind&gt; card you cast this turn can be cast as though it had flash."</summary>
internal sealed class NextFlashEffect(string kind) : EffectComponent
{
    internal string Kind { get; } = kind;
    public override string Id => "next-flash:" + Kind;
    public override string Describe() => $"the next {Kind} card you cast this turn can be cast as though it had flash";

    public override void Resolve(EffectContext ctx)
    {
        NextFlashGrant.Grant(ctx.State.Player(ctx.Controller), Kind, ctx.State.TurnNumber);
        ctx.Log($"{ctx.Controller} may cast the next {Kind} card as though it had flash this turn.");
    }
}
