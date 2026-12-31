// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Who a "unless ... pays" sentence names as the payer.
/// </summary>
/// <remarks>
/// <para>
/// "its controller", "their controller" and "that player" are three spellings of the same question
/// and they are not interchangeable. "Counter target spell unless <i>its controller</i> pays {2}"
/// means the caster of the countered spell. "Whenever an opponent casts ... unless <i>that
/// player</i> pays" means the opponent. Getting them apart is the difference between a card that
/// asks the right person for money and a card that asks nobody, because there is nobody to ask.
/// </para>
/// </remarks>
public enum PaymentPayer
{
    /// <summary>"its controller" - the controller of the thing the sentence is about.</summary>
    TargetController = 0,

    /// <summary>"that player" - the player the sentence names, which in a trigger is the caster.</summary>
    ThatPlayer = 1,
}

/// <summary>
/// "Counter target spell unless its controller pays {2}" - CR 117.12.
/// </summary>
/// <remarks>
/// <para>
/// The largest block of printed forms in Magic: 378 cards print "unless ... pays", and the three
/// fixed numbers - {1}, {2}, {3} - are 178 of them. It is a condition rather than a branch in the
/// effect because that is what it is: the effect either happens or does not, depending on a number
/// the defending player chose. A card that did the effect and then asked for money afterwards would
/// be a different card, and one nobody can build a deck around.
/// </para>
/// <para>
/// <b>A decision, not a payment.</b> CR 117.12: the player either pays or the condition fails.
/// There is no partial payment, and a player who cannot afford it is not asked - the game stops at
/// the question. Modelling it as a decision means the engine never holds mana it cannot spend and
/// never asks a question it has no answer to.
/// </para>
/// <para>
/// <b>Why it is false until the question is answered.</b> A condition with a pending decision is
/// false, and the card does nothing until the answer arrives. The alternative - assuming no payment
/// and doing the effect - would let a player keep an Esper Sentinel for free by not answering, and
/// would let them keep it twice by answering twice.
/// </para>
/// </remarks>
public sealed class UnlessPaymentCondition : ICondition
{
    public UnlessPaymentCondition(PaymentPayer payer, IDynamicValue amount)
    {
        Payer = payer;
        Amount = amount;
    }

    /// <summary>Who the sentence names as the payer.</summary>
    public PaymentPayer Payer { get; }

    /// <summary>
    /// What they have to pay, read when the question is asked rather than when the card was read.
    /// </summary>
    /// <remarks>
    /// "{X}" is a variable and its value depends on the board at the moment of the question. Power
    /// Sink asks for the caster's power and Esper Sentinel for its own; a number read at print time
    /// would be a number that was right when the card was imported and wrong in every game.
    /// </remarks>
    public IDynamicValue Amount { get; }

    /// <summary>The decision id of the open payment, or null when none is outstanding.</summary>
    public DecisionId? PendingPayment { get; set; }

    public string Describe()
    {
        var wer = Payer == PaymentPayer.TargetController ? "its controller" : "that player";
        return $"{wer} pays {Amount.Describe()}";
    }

    /// <summary>True when a payment was made, false while the question is open and after a refusal.</summary>
    /// <remarks>
    /// The local copy, read when the effect runs. The match state keeps the answer by question id so
    /// a rollback can put it back; this is the same fact in the place an effect can reach it, and
    /// the two are written together by <see cref="RecordPayment"/> so they cannot drift.
    /// </remarks>
    public bool Paid { get; private set; }

    /// <summary>True once the question has been answered, whatever the answer was.</summary>
    /// <remarks>
    /// Separate from <see cref="Paid"/> because the effect needs to tell "still waiting" from
    /// "answered no", and a boolean that means both at once cannot. A card that asks a question and
    /// then acts as if it had been told no would remove its own effect from a player who never got
    /// the chance to pay.
    /// </remarks>
    public bool Decided { get; private set; }

    public bool IsMet(EffectContext ctx) => Paid;

    /// <summary>Records the answer. Called by the rules module when the decision comes back.</summary>
    /// <remarks>
    /// A method and not a public setter, because the answer is a fact about a game and not a
    /// configuration. Anything that can set it from outside can also clear it, and a condition that
    /// can be cleared after the fact is a condition a player cannot rely on.
    /// </remarks>
    public void RecordPayment(bool paid)
    {
        Paid = paid;
        Decided = true;
    }

    /// <summary>How much this asks for, with the value of <c>{X}</c> resolved for this question.</summary>
    /// <remarks>
    /// Read at the moment of the question and not when the card was read. Power Sink asks for the
    /// caster's power and Esper Sentinel for its own, and a number read at print time would be
    /// right when the card was imported and wrong in every game that followed.
    /// </remarks>
    public int AmountFor(MatchState state, AbilityResolution resolution) =>
        Amount.Amount(state, resolution);
}

/// <summary>
/// A runtime that changes nothing, for asking a value that needs no effects.
/// </summary>
/// <remarks>
/// <para>
/// A dynamic value takes an <see cref="EffectContext"/> because most of them read the board, and
/// almost all of them do it without touching the runtime. Building a context needs one, and there was
/// no way to ask a value without a runtime - which made every "what does this {X} say" question a
/// question about constructing a throwaway engine rather than about the board.
/// </para>
/// <para>
/// Refuses every mutation rather than doing nothing quietly. A value that wanted to change the game
/// while somebody was only reading a number is a bug, and throwing says so at the place it happened
/// instead of producing a number nobody can explain.
/// </para>
/// </remarks>
public sealed class NullRuntime : IEffectRuntime
{
    public static NullRuntime Instance { get; } = new();

    private static InvalidOperationException Refuse(string what) =>
        new($"A value asked for a number was about to {what}. Reading a dynamic value must not change "
            + "the game; if this is thrown from a real card, its value is doing more than computing.");

    public MatchState State => throw Refuse("read the state");
    public IRandomSource Rng => throw Refuse("draw a random number");
    public void MoveCard(CardInstanceId card, ZoneId to) => throw Refuse("move a card");
    public void DrawCard(PlayerId player, int count = 1) => throw Refuse("draw a card");
    public void DealDamage(CardInstanceId card, int amount, string source) => throw Refuse("deal damage");
    public void DestroyPermanent(CardInstanceId card, string source) => throw Refuse("destroy a permanent");
    public void PlayerLost(PlayerId player, string reason) => throw Refuse("end the game");
    public void GainLife(PlayerId player, int amount) => throw Refuse("change life");
    public void LoseLife(PlayerId player, int amount) => throw Refuse("change life");
    public void AddCounter(CardInstanceId card, string counterType, int amount) => throw Refuse("add a counter");

    public void AddCounter(CardInstanceId card, string counterType, int amount, int expiresOnTurn)
        => throw Refuse("add a counter");
    public void Tap(CardInstanceId card) => throw Refuse("tap");
    public void Untap(CardInstanceId card) => throw Refuse("untap");
    public CardInstance CreateToken(string definitionId, PlayerId controller, ZoneId to) => throw Refuse("create a token");
    public void AddCounterModifier(CardInstanceId card, StatModifier modifier) => throw Refuse("change stats");
    public void Shuffle(ZoneId zone) => throw Refuse("shuffle");
    public void ShuffleZoneInto(ZoneId from, PlayerId owner) => throw Refuse("shuffle a zone into a library");
    public void CreateDecision(DecisionRequest request) => throw Refuse("ask a question");
    public DecisionId NewDecisionId() => throw Refuse("make a decision id");
    public void Emit(GameEvent evt) => throw Refuse("emit an event");
    public void Log(string message, PlayerId? audience = null) => throw Refuse("log");
}
