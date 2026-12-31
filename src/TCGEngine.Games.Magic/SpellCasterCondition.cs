// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When you cast a spell ..." - the trigger waits for a spell cast by one side of the table.
/// </summary>
/// <remarks>
/// <para>
/// This is deliberately not <see cref="SpellCastCondition"/>. That class carries an ordinal, and
/// <c>OracleInterpreter.SpellCastConditionOf</c> hands out ordinal 0 for every sentence - correct for
/// Esper Sentinel's "their first noncreature spell", wrong for a plain "whenever you cast a spell",
/// which means every spell. Attaching it to Contemplation would have made a card that fires too often
/// into a card that fires once: a different wrong card, not a fix.
/// </para>
/// <para>
/// All this one asks is who cast the spell the event names. It is event-aware, so
/// <c>TriggerEngine.Satisfied</c> hands it the event cards and refuses the trigger when a caller
/// collects the event without naming them - the safe direction, already the rule for every other
/// condition that needs the event.
/// </para>
/// <para>
/// The caster is read from the card the event names, which is the player controlling it: for a spell
/// on the stack that is the caster. A spell cast by somebody else's control effect is the case where
/// "controller" and "caster" come apart, and this does not claim to tell them apart - it is closer to
/// the printed rule than firing for every caster at the table, which is what the engine did without
/// any caster check at all.
/// </para>
/// </remarks>
public sealed class SpellCasterCondition : IEventAwareCondition
{
    public SpellCasterCondition(SpellCastWatcher watcher) => Watcher = watcher;

    /// <summary>Whose spell the trigger waits for.</summary>
    public SpellCastWatcher Watcher { get; }

    /// <summary>
    /// Met when the event names a spell cast by the side the sentence watches.
    /// </summary>
    /// <remarks>
    /// No event cards is not "nothing to check": a trigger that watches a caster and is collected
    /// without being told who cast has to be refused, because firing it would repeat the mistake this
    /// condition exists to close.
    /// </remarks>
    public bool IsMetFor(EffectContext ctx, IReadOnlyList<CardInstanceId> ereignis)
    {
        if (ereignis.Count == 0) return false;

        var caster = ctx.State.Cards.Get(ereignis[0]).Controller;
        return Watcher == SpellCastWatcher.You
            ? caster == ctx.Controller
            : ctx.Runtime.OpponentsOf(ctx.Controller).Contains(caster);
    }

    /// <summary>Never met on its own: this condition is only answerable with its event.</summary>
    public bool IsMet(EffectContext ctx) => false;

    public string Describe() => Watcher == SpellCastWatcher.Opponent
        ? "an opponent casts a spell"
        : "you cast a spell";
}
