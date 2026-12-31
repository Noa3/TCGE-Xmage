// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class DeckListLoader
{
    /// <summary>
    /// The two halves of a "A // B" line whose whole name is no card, when each half is a card of its own whose types are only
    /// instant or sorcery (a split card held as two rows), in the printing the line names if it names one. Null otherwise:
    /// a card of two faces ("Delver of Secrets // Insectile Aberration") or an adventure keeps being refused here.
    /// </summary>
    private static IReadOnlyList<string>? SplitHalves(DeckList.Entry entry, bool qualified, IEnumerable<CardDefinition> definitions,
        Dictionary<string, string> index, ref DeckPrintingLookup? printings)
    {
        var names = entry.Name.Split(" // ", StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (names.Length != 2) return null;
        var halves = new List<string>(2);
        for (var at = 0; at < names.Length; at++)
        {
            var name = names[at];
            string? id;
            // Halves printed as a/b rows ("Cut" 223a, "Ribbons" 223b) are asked for by the card's one number ("[AKH:223]").
            if (qualified) id = ((printings ??= new DeckPrintingLookup(definitions, MagicSetCodes.NamesFor)).Find(name, entry.SetCode, entry.CollectorNumber)
                ?? (entry.CollectorNumber is { Length: > 0 } number ? printings.Find(name, entry.SetCode, number + (at == 0 ? "a" : "b")) : null))?.Id;
            else if (!TryResolve(index, name, out id)) id = null;
            if (id is null || definitions.FirstOrDefault(definition => definition.Id == id) is not { } half
                || half.Types.Count != 1 || half.Types[0] is not (MagicCardTypes.Instant or MagicCardTypes.Sorcery)) return null;
            halves.Add(id);
        }
        return halves;
    }
}
