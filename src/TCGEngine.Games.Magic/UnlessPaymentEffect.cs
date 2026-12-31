// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "draw a card unless that player pays {X}" - a conditional effect, not a conditional card.
/// </summary>
/// <remarks>
/// <para>
/// CR 118.12a, in the form the trigger prints it. The card reads
/// "Whenever an opponent casts their first noncreature spell each turn, draw a card unless that
/// player pays {X}" - so the trigger has already fired and paid for by the time this runs, and what
/// is left is one instruction that happens only if the payment was not made.
/// </para>
/// <para>
/// <b>Why a wrapper and not a field on the effect.</b> "Unless ... pays" appears after every kind of
/// instruction in the catalogue - draw, counter, destroy, exile, search, create tokens - and adding
/// a nullable payment to each of those classes is a field on eight classes that every new effect
/// class has to remember. This wraps any effect once, so a new effect is conditional by being
/// wrapped and unconditional by not being wrapped, which is the default that is right far more
/// often.
/// </para>
/// <para>
/// <b>Why a decision and not a payment.</b> The player either pays or the condition fails. There is
/// no partial payment. The payer can decline or use available mana abilities and then pay.
/// A paid branch, when printed, is distinct from both the unpaid instruction and any unconditional tail.
/// </para>
/// <para>
/// For a targeted counter, the question belongs to the resolving counterspell, not the target spell.
/// </para>
/// </remarks>
public sealed class UnlessPaymentEffect : EffectComponent, IDeclaresCardDependency
{
    public UnlessPaymentEffect(UnlessPaymentCondition condition, EffectComponent inner)
        : this(condition, inner, null)
    {
    }

    internal UnlessPaymentEffect(UnlessPaymentCondition condition, EffectComponent inner, EffectComponent? whenPaid,
        MagicMana.ManaCost? fixedCost = null)
    {
        Condition = condition;
        Inner = inner;
        WhenPaid = whenPaid;
        FixedCost = fixedCost;
    }

    internal MagicMana.ManaCost? FixedCost { get; }

    internal UnlessPaymentEffect FreshCopy() => new(new UnlessPaymentCondition(Condition.Payer, Condition.Amount),
        Inner, WhenPaid, FixedCost);

    /// <summary>The question this effect asks, and the answer once it has been given.</summary>
    public UnlessPaymentCondition Condition { get; }

    /// <summary>
    /// The decision id this effect is waiting on, or null when it is not waiting.
    /// </summary>
    /// <remarks>
    /// Read by the rules module to know that the stack item must not finish resolving yet. A
    /// "counter unless" that finished resolving while the question was open would have removed the
    /// spell before anyone had the chance to pay for it, which is the exact mistake the condition
    /// exists to prevent.
    /// </remarks>
    public DecisionId? Awaiting => Condition.PendingPayment is { } id && !Condition.Decided ? id : null;

    /// <summary>How much is being asked for, with {X} resolved against the live board.</summary>
    public int PendingAmount(EffectContext ctx) => FixedCost?.TotalRequired ?? Condition.AmountFor(ctx.State, ctx.Resolution);

    /// <summary>Who was asked, resolved to a real player.</summary>
    public PlayerId PayerOf(EffectContext ctx) => PayerFor(ctx);

    /// <summary>What happens if the payment is not made.</summary>
    /// <remarks>
    /// An <see cref="EffectComponent"/> and not an <see cref="IEffect"/>, because this has to call
    /// <c>Resolve</c> on it and <see cref="IEffect"/> does not have that method - only the concrete
    /// component base does. A wrapper that cannot call what it wraps is a wrapper around a name.
    /// </remarks>
    public EffectComponent Inner { get; }
    public EffectComponent? WhenPaid { get; }
    public IEnumerable<string> DefinitionIds => new[] { Inner, WhenPaid }
        .OfType<IDeclaresCardDependency>().SelectMany(effect => effect.DefinitionIds);

    private string PaymentDescription => FixedCost is { } cost ? $"you pay {cost.Describe()}" : Condition.Describe();

    public override string Id => $"unless({PaymentDescription})({Inner.Id})"
        + (WhenPaid is null ? string.Empty : $":paid({WhenPaid.Id})");

    public override string Describe() =>
        $"{Inner.Describe()} unless {PaymentDescription}"
        + (WhenPaid is null ? string.Empty : $"; if paid, {WhenPaid.Describe()}");

    internal static string Prompt(int amount, UnlessPaymentCondition condition) =>
        $"Pay {new MagicMana.ManaCost(amount, Array.Empty<MagicColors>()).Describe()}? ({condition.Describe()})";

    internal string PaymentPrompt(int amount) => FixedCost is { } cost
        ? $"Pay {cost.Describe()}? ({PaymentDescription})" : Prompt(amount, Condition);

    /// <summary>
    /// Puts the question, once.
    /// </summary>
    /// <remarks>
    /// Separate from <c>Resolve</c> because the rules module asks the question and then decides to
    /// wait - a resolution that both asked and waited would put the decision on the stack twice, once
    /// per attempt, and a player would be asked to pay for the same card twice.
    /// </remarks>
    public void Ask(EffectContext ctx)
    {
        if (Condition.PendingPayment is not null)
            return;

        var id = ctx.Runtime.NewDecisionId();
        var cost = FixedCost ?? new MagicMana.ManaCost(Math.Max(0, Condition.AmountFor(ctx.State, ctx.Resolution)), []);
        var payer = PayerFor(ctx);
        var prompt = PaymentPrompt(cost.TotalRequired);
        Condition.PendingPayment = id;
        ctx.State.OpenPayment(id, new PendingPayment(payer, cost.TotalRequired, prompt, ctx.Resolution.Id.Value));
        ctx.Runtime.CreateDecision(new DecisionRequest(id, payer, DecisionKind.PayMana,
            prompt,
            MagicPayment.Options(MagicMana.PaymentOptions(ctx.State, payer, cost))));
        ctx.Log($"{PaymentDescription} - asked {payer}; waiting for an answer.");
    }

    public override void Resolve(EffectContext ctx)
    {
        // Drei Faelle, und keiner von ihnen ist "tu es einfach":
        //
        // 1. Die Frage ist offen. Der Stack-Eintrag wartet - CR 117.12 macht daraus eine
        //    Entscheidung, und CR 608.2c laeuft erst, wenn die Karte sich loesen wuerde.
        // 2. Paid: run only an explicitly registered paid branch, if one exists.
        // 3. Geantwortet und nicht bezahlt. Die Bedingung ist nicht erfuellt, also tut die Karte
        //    was sie tut, sofern sie ueberhaupt etwas tut.
        if (Condition.PendingPayment is { } asked)
        {
            if (Condition.Decided)
            {
                (Condition.Paid ? WhenPaid : Inner)?.Resolve(ctx);

                return;
            }

            // Die Frage ist offen. Sie einmal stellen und dann warten, bis die Antwort da ist.
            Ask(ctx);
            return;
        }

        // Keine Bedingung ueberhaupt: der einfache Fall, und der haeufigste.
        Inner.Resolve(ctx);
    }

    /// <summary>
    /// Who the sentence names, resolved to a real player.
    /// </summary>
    /// <remarks>
    /// <c>TargetController</c> is the controller of the spell that caused the trigger, not the
    /// controller of the trigger: those are different players in almost every game, and asking the
    /// wrong one means a player is asked to pay to protect someone else's trigger.
    /// </remarks>
    private PlayerId PayerFor(EffectContext ctx) => Condition.Payer == PaymentPayer.TargetController
        ? CastController(ctx)
        : ctx.Controller;

    /// <summary>
    /// The controller of whatever caused this trigger to fire.
    /// </summary>
    /// <remarks>
    /// On a spell-cast trigger, the caster is the controller of the topmost stack item that is not
    /// this ability's own item. That is not a lookup of the triggering card, because a trigger does
    /// not remember it - the trigger object holds the ability and the permanent, and the ability was
    /// made before anyone cast anything.
    /// </remarks>
    private PlayerId CastController(EffectContext ctx)
    {
        if (ctx.Resolution.StackTargets.Count > 0)
        {
            var target = ctx.State.Stack.FirstOrDefault(entry => entry.Id == ctx.Resolution.StackTargets[0]);
            if (target is not null)
                return target.Controller;
        }
        if (ctx.Targets.Count > 0 && ctx.State.Cards.TryGet(ctx.Targets[0]) is { } card)
            return card.Controller;
        return ctx.Controller;
    }
}
