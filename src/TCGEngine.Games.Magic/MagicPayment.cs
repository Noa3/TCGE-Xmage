// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// CR 601.2a and 608: a spell's cost is paid as it goes onto the stack, and the player chooses
/// how.
/// </summary>
/// <remarks>
/// <para>
/// <b>What this is for.</b> The engine used to charge a cost inside the action that casts the
/// spell: submit, the mana leaves the pool, the card goes on the stack. That is a payment the
/// player never made and cannot undo, and it happens while the card is still in their hand, so a
/// card that watches for "a spell on the stack" sees nothing at the moment the cost is paid.
/// </para>
/// <para>
/// <b>The order the rules give, and the only order that works.</b> The cost is paid AS the spell
/// is put onto the stack. So the spell goes on, and while it is going on the player is asked.
/// They name a combination (CR 202.3b) or they refuse, and a refusal puts the card back in the
/// hand with the mana they produced still in their pool (CR 601.2a).
/// </para>
/// <para>
/// <b>Why a question and not a flag.</b> A decision blocks until it is answered, and its answer
/// reaches the replay through the same path as every other question - so a rewind and a replay
/// both carry "what did this player pay with" without either being taught anything new. A flag
/// on the card survives neither.
/// </para>
/// </remarks>
public static class MagicPayment
{
    /// <summary>The option id that means "I am not casting this".</summary>
    /// <remarks>
    /// The core's one, so a policy can recognise a refusal without knowing which game asked. A
    /// constant here rather than a literal at each site: a literal is a literal that eventually
    /// gets typed differently on one of them, and the one it gets typed differently on is the
    /// answer path that decides whether an answer is valid at all.
    /// </remarks>
    public const string DeclineId = DecisionOptions.Decline;

    /// <summary>
    /// Every way this player can pay, plus the refusal.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The refusal is an option, not an absence.</b> A player who taps a land and then decides
    /// against the spell has to be able to say so. Without a refusal in the list there is no way
    /// to express it, and the only thing left to do is pay for a card they no longer want - which
    /// is the behaviour this whole change exists to remove.
    /// </para>
    /// <para>
    /// <b>The label is the payment, written out.</b> "2G und 1U" is a combination only someone who
    /// already knows the notation can read; the player is being asked to spend their mana, and
    /// the point of the question is that they can understand it without knowing the rules of the
    /// notation.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<DecisionOption> Options(IReadOnlyList<ManaPayment> payments)
    {
        var optionen = new List<DecisionOption>();

        foreach (var payment in payments)
        {
            var teile = payment.Mana
                .Where(m => m.Amount > 0)
                .Select(m => $"{m.Amount}{m.Color.Letter()}")
                .ToList();

            optionen.Add(new DecisionOption(
                PaymentId(payment),
                teile.Count == 0
                    ? "Zahlen"
                    : "Zahlen mit " + string.Join(" und ", teile)));
        }

        optionen.Add(new DecisionOption(
            DeclineId,
            "Nicht mehr werfen - die Karte kommt zurueck auf die Hand"));

        return optionen;
    }

    /// <summary>
    /// The option id that names one payment.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Derived from the payment's own contents, not from a counter.</b> Two payments of the
    /// same shape are the same choice, and a counter would make the second one a different id
    /// for no reason - which then has to be stored somewhere to be told apart. The contents are
    /// already in the state, so the id can be read back out of them.
    /// </para>
    /// <para>
    /// <b>Colours in a fixed order inside the id.</b> <c>mana:R=1,mana:G=2</c> and
    /// <c>mana:G=2,mana:R=1</c> are the same payment; sorting the parts is what makes the id the
    /// same, and an id that differed for the same payment would answer nothing.
    /// </para>
    /// </remarks>
    public static string PaymentId(ManaPayment payment)
    {
        var teile = payment.Mana
            .Where(m => m.Amount > 0)
            .OrderBy(m => m.Color)
            .Select(m => $"{m.Color.ResourceKey()}={m.Amount}");

        var id = "pay:" + string.Join(",", teile);
        return id.Length == 0 ? "pay:none" : id;
    }
}
