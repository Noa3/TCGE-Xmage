// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose one —" : the card asks its controller which of several modes it takes, and only that one
/// happens.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why this is a building block and not a property of one card.</b> 859 rows in the xmage
/// catalogue print "Choose one", and until this existed every one of them could only do the first
/// thing it printed. Healing Salve is the one in the starter decks: its text says "You gain 3 life"
/// <i>or</i> "Prevent the next 3 damage", and the engine could only do the first. A player holding a
/// Salve at 18 life had no way to use the half that mattered, and no way to find out it existed.
/// </para>
/// <para>
/// <b>How it waits, and why that shape is not an invention.</b> A modal spell does not resolve until
/// the mode is known (CR 608.2c), and the engine already has that machinery for a card that must
/// not resolve before it is answered: the stack entry goes back on the stack, stays visible to
/// every player, and the next priority pass resolves it. The payment condition is the model, and
/// this follows it rather than building a second mechanism — including the part that is easy to
/// miss: the waiting entry is taken off the stack <i>before</i> the answer is applied, or the card
/// resolves a second time on the next priority pass and its effect happens twice.
/// </para>
/// <para>
/// <b>Where the choice lives.</b> In the rules module's own table, keyed by decision id, beside the
/// open payments. Not on the effect object, which is shared by all 859 cards, and not on the card,
/// which would make a countered and recast spell keep the answer it was given the first time.
/// </para>
/// </remarks>
public sealed class ChooseOneEffect : EffectComponent
{
    /// <summary>One printed mode, in the order the card prints it.</summary>
    /// <param name="Id">A stable key: what the answer names and what a replay log records.</param>
    /// <param name="Label">What the player sees — the printed sentence.</param>
    /// <param name="Effects">What happens when this mode is chosen.</param>
    /// <remarks>
    /// <b>An <see cref="EffectComponent"/> and not an <see cref="IEffect"/>.</b> This class has to
    /// call <c>Resolve</c> on what it wraps, and only the component base has that method. A wrapper
    /// that cannot call what it wraps is a wrapper around a name — the same reason
    /// <c>UnlessPaymentEffect.Inner</c> is typed the way it is.
    /// </remarks>
    public sealed record Mode(string Id, string Label, IReadOnlyList<EffectComponent> Effects);

    public ChooseOneEffect(string prompt, IReadOnlyList<Mode> modes)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        ArgumentNullException.ThrowIfNull(modes);

        if (modes.Count == 0)
            throw new ArgumentException("A modal effect needs at least one mode.", nameof(modes));

        Prompt = prompt;
        Modes = modes;
    }

    /// <summary>What the question says.</summary>
    public string Prompt { get; }

    /// <summary>The printed modes, in printed order.</summary>
    public IReadOnlyList<Mode> Modes { get; }

    public override string Id => "choose-one";

    public override string Describe() =>
        Modes.Count == 1
            ? Modes[0].Label
            : $"choose one of {Modes.Count} ({string.Join(", ", Modes.Select(m => m.Id))})";

    /// <summary>
    /// Whether this card needs a question at all.
    /// </summary>
    /// <remarks>
    /// A card with exactly one mode is not a choice, it is a card. Without this the engine would ask
    /// a question nobody has to answer and the match would wait for it — the same shape as a card
    /// that asks and is then never answered.
    /// </remarks>
    public bool NeedsQuestion => Modes.Count > 1;

    /// <summary>
    /// The decision this card asked, or zero when it has not asked.
    /// </summary>
    /// <remarks>
    /// The caller needs it to key the open question, and <c>CreateDecision</c> returns nothing — it
    /// records a pending question and the answer arrives later through
    /// <c>ApplyDecisionAction</c>. So the effect builds the id itself, hands it to the decision, and
    /// keeps it for the rules module. That is the same division the payment condition uses, and it
    /// is why <c>Ask</c> is separate from <c>Resolve</c>.
    /// </remarks>
    public long OpenQuestion { get; private set; }

    /// <summary>
    /// Puts the question, once. Called by the rules module, not by <see cref="Resolve"/>.
    /// </summary>
    /// <remarks>
    /// Separate for the reason the payment condition gives: a resolution that both asked and waited
    /// would put the same question on the stack twice, and a player would be asked to choose twice
    /// for one card.
    /// </remarks>
    public void Ask(EffectContext ctx)
    {
        if (!NeedsQuestion)
            return;

        OpenQuestion = ctx.Runtime.NewDecisionId().Value;

        ctx.Runtime.CreateDecision(new DecisionRequest(
            new DecisionId(OpenQuestion),
            ctx.Controller,
            DecisionKind.ChooseOne,
            Prompt,
            Modes.Select(m => new DecisionOption(m.Id, m.Label)).ToList(),
            abilityId: ChooseOneEffect.KeyFor(ctx)));
    }

    public override void Resolve(EffectContext ctx)
    {
        // Erreicht nur, wenn niemand gewartet hat. Der Wartfall laeuft ueber die Antwort, genau wie
        // bei der Zahlung: der Regelsatz entscheidet, dass gewartet wird, und die Antwort wendet an.
        ApplyMode(ctx, Modes[0].Id);
    }

    /// <summary>
    /// Checks an answer against this card's own printed modes.
    /// </summary>
    /// <remarks>
    /// <b>Checked here as well as by the shared validator.</b> The validator refuses an id the
    /// question did not offer, so a mode from another card cannot arrive — but this costs one lookup
    /// and turns a routing mistake into a refusal rather than a silent first mode, which is the
    /// failure mode this class exists to end.
    /// </remarks>
    /// <param name="answer">The answer as it arrived.</param>
    /// <param name="mode">The chosen mode, when the answer is a valid one.</param>
    public bool TryMode(DecisionAnswer answer, out string mode)
    {
        mode = string.Empty;

        foreach (var gewaehlt in answer.SelectedOptionIds)
        {
            var modus = Modes.FirstOrDefault(m => string.Equals(m.Id, gewaehlt, StringComparison.Ordinal));

            if (modus is null)
                return false;

            mode = modus.Id;
            return true;
        }

        return false;
    }

    /// <summary>Runs one mode and everything it printed.</summary>
    public void ApplyMode(EffectContext ctx, string mode)
    {
        var modus = Modes.FirstOrDefault(m => string.Equals(m.Id, mode, StringComparison.Ordinal));

        // Ein Modus, den diese Karte nicht druckt, laeuft nicht. Er kann nicht ankommen - die
        // Pruefung in TryMode und der gemeinsame Validator stehen beide davor - und ein stiller
        // "tu nichts" waere hier die schlechtere Antwort als eine Ablehnung, weil der Spieler sonst
        // eine Karte gespielt haette, die nichts getan hat, ohne es zu wissen.
        if (modus is null)
            return;

        foreach (var effekt in modus.Effects)
            effekt.Resolve(ctx);
    }

    /// <summary>
    /// The decision key: which resolution is waiting for a modal answer.
    /// </summary>
    /// <remarks>
    /// Routing by what asked, not by what was chosen — the same reason the creature-type choice and
    /// the library search are routed that way. A new modal card needs no registration anywhere else.
    /// </remarks>
    public static string KeyFor(EffectContext ctx) =>
        "modal:" + ctx.Resolution.Id.Value;
}
