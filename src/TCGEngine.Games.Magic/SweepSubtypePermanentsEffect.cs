// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A bounded non-targeted destruction sweep for one named subtype: "Destroy all Islands." and
/// "Destroy all Goblins."
/// </summary>
/// <remarks>
/// <para>
/// A subtype is not a type. A dual land's type line carries "Forest Island" as one entry, so a
/// whole-string comparison calls every Tropical Island in the game "not an Island" and the sweep
/// quietly destroys half the board. Matching therefore happens on the words of the type line, split
/// the same way <see cref="CreatureTypes"/> reads them, and creature types additionally go through
/// the canonical CR 205.3m spelling so an apostrophe variant cannot miss its own type.
/// </para>
/// <para>
/// A face-down permanent is skipped, and here that is the correct rule rather than a limitation:
/// CR 708.3 makes a face-down permanent a creature with no subtypes at all, so it is not an Island
/// and not a Goblin while it is face down, whatever is printed on it.
/// </para>
/// </remarks>
public sealed class SweepSubtypePermanentsEffect : EffectComponent
{
    /// <param name="subtype">The canonical subtype name, as the type line spells it: "Island".</param>
    /// <param name="printedWord">The word the card prints, lower-case: "islands".</param>
    public SweepSubtypePermanentsEffect(string subtype, string printedWord)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(subtype);
        ArgumentException.ThrowIfNullOrWhiteSpace(printedWord);
        Subtype = subtype;
        PrintedWord = printedWord.Trim().ToLowerInvariant();
    }

    /// <summary>The subtype whose permanents this sweep destroys.</summary>
    public string Subtype { get; }

    /// <summary>The word the card prints for it, which is what the player reads in the log.</summary>
    public string PrintedWord { get; }

    public override string Id => $"destroy_all_{PrintedWord}";

    public override string Describe() => $"destroy all {PrintedWord}";

    /// <summary>Whether a permanent's type line names this subtype.</summary>
    public bool Matches(CardDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        // Canonical creature types first: they carry apostrophes and hyphenated names that a word
        // split cannot decide on its own.
        if (CreatureTypes.Read(definition.Types).Contains(Subtype, StringComparer.OrdinalIgnoreCase))
            return true;

        return definition.Types
            .SelectMany(entry => entry.Split(new[] { '/', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Any(word => string.Equals(word, Subtype, StringComparison.OrdinalIgnoreCase));
    }

    public override void Resolve(EffectContext ctx)
    {
        // Freeze the recipients before moving any of them, as the type sweeps do.
        var recipients = ctx.State.Battlefields
            .Where(card => CountSubtypePermanents.MatchesSubtype(card, ctx.State.Cards.GetDefinition(card.Id), Subtype, ctx.State)
                || (!card.IsFaceDown && Matches(ctx.State.Cards.GetDefinition(card.Id))))
            .ToList();
        var removed = 0;
        foreach (var card in recipients)
        {
            ctx.Runtime.DestroyPermanent(card.Id, "subtype board sweep");
            if (ctx.State.Cards.TryGet(card.Id) is not { Zone.Kind: ZoneKind.Battlefield }) removed++;
        }
        ctx.Log($"{removed} {PrintedWord} destroyed.");
    }
}
