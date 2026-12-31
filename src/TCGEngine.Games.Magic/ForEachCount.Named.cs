// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class ForEachCount
{
    /// <summary>
    /// "[other] &lt;permanent description&gt; [on the battlefield] named ~" (Relentless Rats: "other creature on the battlefield
    /// named Relentless Rats"; Seven Dwarves: "other creature you control named Seven Dwarves"): permanents of the description
    /// that bear the source's own name (CR 201.2). Null unless the name is the card's own and the description reads.
    /// </summary>
    private static Count? ReadNamed(string text, string cardName)
    {
        var suffix = " named " + cardName;
        if (cardName.Length == 0 || !text.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var description = text[..^suffix.Length];
        var other = description.StartsWith("other ", StringComparison.Ordinal);
        if (other) description = description["other ".Length..];
        if (description.EndsWith(" on the battlefield", StringComparison.Ordinal)) description = description[..^" on the battlefield".Length];
        if (description.Length == 0 || description.Contains(" named ", StringComparison.Ordinal)
            || PermanentSubject.Read(CapitalizedTypes(description)) is not { } test) return null;
        return (state, source) => state.Battlefields.Count(permanent => (!other || permanent.Id != source.Id) && !permanent.IsFaceDown
            && state.Cards.GetDefinition(permanent.Id).Name == cardName && test(state, permanent, source.Controller));
    }
}
