// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// How many counters of a kind a permanent carries (CR 110.5).
/// </summary>
/// <remarks>
/// <para>
/// The most common scaling left in the game, and the reason a card like Black Market (14 of the 82
/// decks) is a mana engine rather than a dead enchantment: "add {B} for each charge counter on Black
/// Market" is a mana ability whose amount is the number on the card, and the number changes every
/// time a creature dies.
/// </para>
/// <para>
/// Read off the source's own counters rather than from the state of the game, because that is what
/// the text says and because the two differ in a way a player notices: a Black Market that produces
/// mana for the creatures that have died is an engine, and one that produces mana for the creatures
/// on the board is a different card.
/// </para>
/// </remarks>
public sealed record CountCountersOnSource(string CounterType) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution)
    {
        if (!resolution.Source.IsValid)
            return 0;

        var card = state.Cards.TryGet(resolution.Source);

        // Counted by the card's own tally rather than by filtering its list here: the registry
        // already knows how to ask "how many of this counter", and a second way to count the same
        // counters is a second answer to the same question.
        return card?.CounterTotal(CounterType) ?? 0;
    }

    public string Describe() => $"the number of {CounterType} counters on this";
}

/// <summary>
/// A mana ability whose amount is however many counters the source carries.
/// </summary>
/// <remarks>
/// <para>
/// "Add {B} for each charge counter on Black Market" is not a mana ability with a number in it: the
/// number is the card's own tally, and the tally changes every time a creature dies. Black Market is
/// in 14 of the 82 real decks and is a mana engine because of this sentence.
/// </para>
/// <para>
/// The amount is read when the effect resolves rather than when the text is read. A value fixed at
/// cast time would be a Black Market that produces the mana it could at the moment it was cast - a
/// fixed number of mana, which is a different card and a much smaller one.
/// </para>
/// </remarks>
public sealed class ScaledManaEffect : EffectComponent
{
    public ScaledManaEffect(MagicColors color, IDynamicValue amount)
    {
        Color = color;
        Amount = amount;
    }

    public MagicColors Color { get; }

    public IDynamicValue Amount { get; }

    public override string Id => $"mana_scaled:{Color}:{Amount.Describe()}";

    public override string Describe() => $"add {{{Color.Letter()}}} for each of {Amount.Describe()}";

    public override void Resolve(EffectContext ctx)
    {
        var amount = Amount.Amount(ctx.State, ctx.Resolution);
        var card = ctx.State.Cards.TryGet(ctx.Resolution.Source);
        var name = card is null ? "This card" : MagicCardNames.Name(ctx, card);

        if (amount <= 0)
        {
            // Said out loud, and naming the card, because a mana ability that produces nothing is the
            // failure a player notices last: the card is on the battlefield, it is doing nothing, and
            // nothing in the log says why. With two of the same card out - a market and a copy - the
            // name is the only thing that says which one is doing nothing.
            ctx.Log($"{name} has no counters, so it adds no mana.");
            return;
        }

        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, Color, amount, ctx.Runtime);
        ctx.Log($"{name} adds {amount} {{{Color.Letter()}}} mana.");
    }
}

/// <summary>
/// Puts a counter on the permanent that printed the sentence, with no target to choose.
/// </summary>
/// <remarks>
/// <para>
/// "Whenever a creature dies, put a charge counter on Black Market" names the card in its own text
/// rather than saying "on this enchantment" or "on it". A trigger that names itself is still a
/// trigger with no target, and the existing <see cref="AddCounterEffect"/> needs a target - so this
/// is the same effect with the source supplied instead of chosen.
/// </para>
/// <para>
/// The two must not be confused. A counter effect with a target is a card that can put a counter on
/// anything; one without is a card that puts a counter on itself, and reading the second as the
/// first would ask the player to choose their own enchantment as a target for its own trigger.
/// </para>
/// </remarks>
public sealed class AddCounterToSelfEffect : EffectComponent
{
    public AddCounterToSelfEffect(string counterType, int count = 1)
    {
        CounterType = counterType;
        Count = count;
    }

    public string CounterType { get; }

    public int Count { get; }

    public override string Id => $"counter-self:{CounterType}";

    public override string Describe() => $"put {Count} {CounterType} counter(s) on this";

    public override void Resolve(EffectContext ctx)
    {
        if (!ctx.Resolution.Source.IsValid)
        {
            ctx.Log("A self-countering effect had no source.");
            return;
        }

        if (Count > 0)
            ctx.Runtime.AddCounter(ctx.Resolution.Source, CounterType, Count);

        // The source's own name, read through the registry rather than through a zone check: the
        // permanent may have left between the trigger firing and this resolving, and the log line
        // should say which card the counter went on even then.
        var name = ctx.State.Cards.TryGet(ctx.Resolution.Source) is { } source
            && ctx.State.Cards.TryGetDefinition(source.DefinitionId, out var def)
                ? def.Name
                : "this permanent";

        ctx.Log($"Put {Count} {CounterType} counter(s) on {name}.");
    }
}
