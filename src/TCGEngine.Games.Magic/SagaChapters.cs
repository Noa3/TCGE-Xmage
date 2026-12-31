// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A Saga's chapter structure - CR 702.141b.</summary>
/// <remarks>
/// <para>
/// <b>A Saga is not a card with a long text, it is a permanent with a counter and a chapter
/// list.</b> Three rules, and they are all the same rule seen from three sides:
///// </para>
/// <list type="bullet">
/// <item>It gets a lore counter on chapter I, and on every lore counter it gets after that.</item>
/// <item>Each lore counter moves it on one chapter - the lore counters do not go away, they
/// accumulate, and the number of them is the chapter.</item>
/// <item>After the last chapter it is sacrificed as a state-based action, not as an effect.</item>
/// </list>
/// <para>
/// <b>Why this is a model and not a pattern.</b> 307 cards in the printed catalogue are Sagas. A
/// phraser can find the word "Chapter" in 307 cards and still not know that a Saga with five
/// chapters is a permanent whose behaviour is decided by how many lore counters it has - and a
/// saga read as one long sentence produces a trigger that fires once instead of five, which is a
/// card that works and is wrong.
/// </para>
/// <para>
/// <b>Why the chapter list is parsed, not the effect.</b> The chapters are numbered, ordered and
/// self-contained: chapter II is the same whether it is the first or the third trigger. Splitting
/// them apart is a structural fact about the printed card, and it can be checked - the count has
/// to add up, the numbering has to run I, II, III without a gap, and a chapter nobody could read
/// has to stay visible.
/// </para>
/// <para>
/// <b>Two printed forms, one model.</b> xmage writes "I -- Target opponent" and "I — Mill three
/// cards" in the same catalogue, one ASCII and one typographic. Both are the same rule and get the
/// same chapters; a model that only understood one of them would report 231 of 307 cards as having
/// no chapters at all, and would be right about the number and wrong about the cards.
/// </para>
/// </remarks>
/// <param name="Chapters">
/// What each chapter does, in printed order, starting at chapter I. The index is the chapter minus
/// one - chapter I is index 0 - because a list that starts at one is a list where chapter zero
/// silently means something.
/// </param>
/// <param name="RemovesAfterFinalChapter">
/// Whether the card is sacrificed once the last chapter has resolved (CR 702.141b). False for the
/// six Sagas that print no chapter at all, which are not Sagas the rules know how to advance.
/// </param>
public sealed record SagaChapters(
    IReadOnlyList<IEffect> Chapters,
    bool RemovesAfterFinalChapter)
{
    /// <summary>How many chapters the card prints.</summary>
    public int Count => Chapters.Count;

    /// <summary>What happens in the chapter this many lore counters represent.</summary>
    /// <param name="loreCounters">How many lore counters the permanent has.</param>
    /// <remarks>
    /// Null past the last chapter, and null is the whole answer: a Saga that has run out of
    /// chapters has nothing left to do, and the rules ask for the sacrifice separately rather than
    /// running an effect that happens to be empty.
    /// </remarks>
    public IEffect? ChapterFor(int loreCounters) =>
        loreCounters >= 1 && loreCounters <= Chapters.Count
            ? Chapters[loreCounters - 1]
            : null;

    /// <summary>Whether this many lore counters means the Saga is finished (CR 702.141b).</summary>
    public bool IsFinished(int loreCounters) =>
        // Eine Saga ohne Kapitel ist nie fertig. Die Regel lautet "mehr Counter als Kapitel", und
        // woertlich gelesen ist das fuer eine Saga ohne Kapitel beim ersten Lore-Counter wahr - die
        // sechs Sagas im Katalog ohne Kapitelgrenze wuerden also aufgeloest, sobald sie sich gesetzt
        // haben. Eine Karte, die der Engine unbekannt ist und sofort aufgeloest wird, ist der
        // lauteste denkbare Fehler.
        Chapters.Count > 0 && loreCounters > Chapters.Count;

    public string Describe() =>
        Chapters.Count == 0
            ? "a Saga with no chapters"
            : $"{Chapters.Count} chapter(s), removed after the last";
}

/// <summary>The lore counters on one Saga, which is what decides its chapter (CR 702.141b).</summary>
/// <remarks>
/// <para>
/// Held per card rather than derived from the chapter list, because the number of lore counters is
/// a fact about the game and not about the card. A Saga that entered the battlefield, gained a
/// lore counter, lost one and gained one again is at chapter I - and a model that stored "which
/// chapter are you on" would have to be told to move backwards, which is a thing that happens and a
/// thing a chapter number cannot express.
/// </para>
/// <para>
/// A lore counter is a counter like any other (CR 702.141a), so it is read and removed with the
/// same code that moves a +1/+1 counter, and a card that removes lore counters removes the real
/// thing rather than a special case.
/// </para>
/// </remarks>
public static class SagaLore
{
    /// <summary>The counter name a Saga's lore counter carries (CR 702.141a).</summary>
    public const string CounterType = "lore";

    /// <summary>How many lore counters this permanent carries.</summary>
    /// <remarks>
    /// From the card's own counter list and not from the event log. A log of
    /// <see cref="CounterAddedEvent"/> would answer the same question for a card nothing ever removes
    /// a counter from - and answer it wrong the moment one card removes a lore counter, because the
    /// removal is not an "added" event and the log would still report the higher number. The counter
    /// list is the state; the log is a record of how it got there.
    /// </remarks>
    public static int CountOf(MatchState state, CardInstanceId card) =>
        state.Cards.TryGet(card) is { } instance
            ? instance.CounterTotal(CounterType)
            : 0;
}

/// <summary>
/// "If this Saga has lore counters equal to N, its chapter N ability triggers" (CR 702.141b).
/// </summary>
/// <remarks>
/// <para>
/// The chapter as a condition and not as part of the effect, which is the whole reason a Saga is a
/// model and not a long sentence. Five chapters on one card would otherwise be five cards, each
/// with its own hard-wired number, and a permanent that could only ever be at one of them.
/// </para>
/// <para>
/// <b>Exactly equal, not "at least".</b> A Saga that gains two lore counters at once does not
/// trigger two chapters - it advances to the second chapter and that is the end of it (CR 702.141c).
/// A condition that said "at least" would run every chapter it has passed, which for a five-chapter
/// Saga on its last counter is four extra effects nobody printed.
/// </para>
/// </remarks>
/// <param name="Chapter">Which chapter this ability belongs to, one-based as printed.</param>
public sealed record SagaChapterCondition(int Chapter) : ICondition
{
    public bool IsMet(EffectContext ctx)
    {
        var quelle = ctx.Resolution.Source;

        if (!quelle.IsValid)
            return false;

        return SagaLore.CountOf(ctx.State, quelle) == Chapter;
    }

    public string Describe() => $"this Saga is at chapter {Chapter}";
}

/// <summary>
/// "Exile this Saga" - CR 702.141a, and it is a card's own choice.
/// </summary>
/// <remarks>
/// <para>
/// 33 of the chapter instructions in the catalogue say exactly this, which makes it the single
/// commonest thing a Saga does to itself and the reason a chapter like "III -- Exile this Saga" is
/// readable at all.
/// </para>
/// <para>
/// <b>Not a cost and not a sacrifice.</b> The permanent leaves because its own text says so. The
/// distinction is not academic: a cost is paid before the effect and cannot be responded to, an
/// effect happens after, and a state-based action happens to everyone at once. "Exile this Saga" is
/// the middle one - an instruction inside a chapter - and modelling it as any of the other two
/// changes when a player could interrupt it.
/// </para>
/// <para>
/// <b>Exile and not sacrifice.</b> A sacrificed permanent goes to the graveyard and can be cast
/// again; an exiled one does not come back without a card that says so. For a Saga that matters
/// only in that "sacrifice" and "exile" are both printed and this one says exile.
/// </para>
/// <para>
/// The source comes from the resolution, not from a target: the text says "this", and "this" is the
/// permanent the chapter belongs to. A Saga with two copies on the battlefield exiles the one whose
/// chapter resolved - getting that wrong exiles a card that did nothing wrong.
/// </para>
/// </remarks>
public sealed class SagaSelfExileEffect : EffectComponent
{
    public override string Id => "saga_self_exile";

    public override string Describe() => "exile this Saga";

    public override void Resolve(EffectContext ctx)
    {
        var quelle = ctx.Resolution.Source;

        if (!quelle.IsValid)
        {
            ctx.Log("Exile this Saga: the permanent is no longer there.");
            return;
        }

        if (ctx.State.Cards.Get(quelle) is not { } card)
        {
            ctx.Log("Exile this Saga: the permanent is no longer there.");
            return;
        }

        // Die Exil-Zone gehoert einem Spieler, hier dem Controller der Saga - dieselbe Regel wie
        // bei "Exile target card" (CR 702.8a). Eine Zone ohne Besitzer waere eine Karte, die niemand
        // wiederfinden kann.
        ctx.Runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Controller));
        ctx.Log($"'{card.DefinitionId}' exiled itself.");
        ctx.Log($"'{card.DefinitionId}' exiled itself.");
    }
}
