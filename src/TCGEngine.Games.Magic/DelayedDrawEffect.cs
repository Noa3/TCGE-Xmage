// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Creates a delayed draw trigger; a later upkeep collects it before priority, not as an immediate draw.
/// </summary>
/// <remarks>
/// <para>
/// CR603.7d: capture the resolving spell's controller and source. "The next turn" means the
/// next global turn, not that controller's next turn. The existing player snapshot list owns
/// the future record; the registered Magic trigger owns execution once the event occurs.
/// This does not implement Arcane Denial's separate optional opponent draw program.
/// </para>
/// </remarks>
public sealed class DelayedDrawEffect : EffectComponent
{
    public DelayedDrawEffect(int amount = 1, bool nextTurn = true, string? detail = null)
    {
        Amount = amount;
        NextTurn = nextTurn;
        Detail = detail ?? "a card drawn at the beginning of a later upkeep";
    }

    /// <summary>How many cards, when it comes.</summary>
    public int Amount { get; }

    /// <summary>True for "the next turn's upkeep", false for "this turn's upkeep".</summary>
    public bool NextTurn { get; }

    /// <summary>What the card said, for the log.</summary>
    public string Detail { get; }

    public override string Id => $"delayed_draw:{Amount}:{NextTurn}";

    public override string Describe() => NextTurn
        ? $"draw {Amount} at the beginning of the next turn's upkeep"
        : $"draw {Amount} at the beginning of this upkeep";

    public override void Resolve(EffectContext ctx)
    {
        if (Amount <= 0)
            return;

        var state = ctx.State;
        var player = state.Player(ctx.Controller);

        if (NextTurn)
        {
            player.Delayed.Add(DelayedUpkeepDraw.Create(state, ctx.Controller, ctx.Resolution.Source, Amount));
            ctx.Log($"{ctx.Controller} will draw {Amount} at the beginning of the next turn's upkeep.");
            return;
        }

        // Preserve the legacy current-turn record path; no new printed producer is certified by it.
        player.Delayed.Add(new DelayedEffect(
            nameof(MagicPhase.Upkeep),
            state.TurnNumber,
            "draw",
            Amount,
            Detail));

        ctx.Log($"{ctx.Controller} will draw {Amount} at the beginning of a later upkeep.");
    }
}
