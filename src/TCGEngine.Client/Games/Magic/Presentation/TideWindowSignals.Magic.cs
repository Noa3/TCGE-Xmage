// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// Magic's reading of the tide window: Atlantis's lords call the sunken city, Merfolk creatures the swimmers.
public static partial class TideWindowSignals
{
    static partial void ReadGame(IReadOnlyList<CardView> publicCards, PlayerId id, ref bool city, ref bool swimmers)
    {
        foreach (var card in publicCards)
        {
            if (card.Controller != id) continue;
            // Exact names of permanents in the Magic card list; Atlantis Attacks is a sorcery.
            city |= card.Name is "Lord of Atlantis" or "Atlantean Cavalry" or "Atlantean Skirmisher"
                or "Attuma, Atlantean Warlord" or "Namor, Atlantean King" or "Namor the Sub-Mariner"
                or "Namor, Scourge of the Seas" or "Namora, the Sea Queen";
            if (!swimmers)
            {
                bool creature = false, merfolk = false;
                foreach (var group in card.Types)
                {
                    // The projection may group subtypes, e.g. ["Creature", "Merfolk Wizard"].
                    var rest = group.AsSpan();
                    while (!rest.IsEmpty)
                    {
                        int space = rest.IndexOf(' ');
                        var word = space < 0 ? rest : rest[..space];
                        creature |= word.Equals("Creature", StringComparison.OrdinalIgnoreCase);
                        merfolk |= word.Equals("Merfolk", StringComparison.OrdinalIgnoreCase);
                        if (space < 0) break;
                        rest = rest[(space + 1)..];
                    }
                }
                swimmers = creature && merfolk;
            }
            if (city && swimmers) break;
        }
    }
}
