// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever enchanted creature attacks ..." - 13 sentences in the 82 decks, on Shiny Impetus and
/// eleven other auras.
/// </summary>
/// <remarks>
/// <para>
/// <b>A condition, not a new trigger.</b> The event is the same for every aura - a creature is
/// declared as an attacker - and what differs is <i>which</i> creature. The trigger type is the
/// moment; the condition is the subject, and a card that reads "enchanted creature" without saying
/// which creature is not a card that is a little more general, it is a card that waits for the
/// wrong thing.
/// </para>
/// <para>
/// <b>The aura is identified by the trigger's own source, not by a name stored at read time.</b>
/// The reader runs on printed text - the same text in a deck file and on the battlefield - and only
/// one of those has a card instance. Storing the instance would make the condition depend on where
/// in the game the file happened to be opened; storing a name in a static field would make it
/// depend on which match was read last, and two matches running at once is a server, not a test.
/// The trigger already knows which permanent owns it, and that is the only identity that can be
/// trusted.
/// </para>
/// <para>
/// <b>"Enchanted" is checked through the attachment, and only through it.</b> The creature must be
/// a host of <i>this</i> aura. Going by the creature's own remembered target would make an aura
/// whose host has left the battlefield keep waiting for a creature that no longer has it - and
/// CR 704.5f says the whole of the aura is gone in that case, including its triggers.
/// </para>
/// <para>
/// <b>Every aura, not the first one.</b> Three auras on one creature means three triggers, and a
/// reader that returned on the first match would drop two of them. An Aura, an Equipment and a
/// Curse on one creature is a normal board, and each carries its own ability.
/// </para>
/// </remarks>
public sealed class EnchantedAttackerCondition : ICondition
{
    /// <summary>
    /// Whether the creature that fired the trigger is hosted by this aura.
    /// </summary>
    public static bool IsEnchantedBy(MatchState state, CardInstanceId aura, CardInstanceId creature) =>
        AttachedAuraBonus.AttachedTo(state, creature).Any(a => a.Id == aura);

    public bool IsMet(EffectContext ctx) =>
        ctx.Targets.Count > 0 && IsEnchantedBy(ctx.State, ctx.Resolution.Source, ctx.Targets[0]);

    public string Describe() => "the enchanted creature attacks";

    /// <summary>
    /// Whether this printed sentence is this condition, or null when it is a different trigger.
    /// </summary>
    /// <remarks>
    /// The refusals are the point. "Enchanted permanent" can be a land, and a land does not attack -
    /// a condition that never holds is a card that never fires, and that does not look like a card
    /// waiting for something. "Deals combat damage" is a different event at a different moment, and
    /// belongs to <c>OnCombatDamageDealt</c>: hung on the attack trigger, "Curiosity" would fire at
    /// the declaration, before anyone has taken any damage at all.
    /// </remarks>
    public static bool IsThis(string sentence)
    {
        var text = sentence;

        if (!text.Contains("enchanted creature", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!text.Contains("attacks", StringComparison.OrdinalIgnoreCase))
            return false;

        return !(text.Contains("deals combat damage", StringComparison.OrdinalIgnoreCase)
                 || text.Contains("deals damage", StringComparison.OrdinalIgnoreCase));
    }
}
