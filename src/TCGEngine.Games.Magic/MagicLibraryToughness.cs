// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Library-zone toughness: no counters, battlefield-only modifiers or unknown printed values.</summary>
internal static class MagicLibraryToughness
{
    internal static bool TryReadKnown(CardDefinition definition, LibraryCreatureStatsContext? context, out int toughness)
    {
        toughness = 0;
        // Its conditional effects don't define the star in the library (CR 208.2a).
        if (GaeasLiegeRecipe.Matches(definition)) return true;
        // These exact CDAs take precedence even over a catalogue row that transcribed the star as zero.
        if (SwampCreatureStatsRecipe.DefinesToughness(definition))
        {
            toughness = context?.ControlledSwamps ?? 0;
            return context.HasValue;
        }
        if (PlagueRatsRecipe.Matches(definition))
        {
            toughness = context?.PlagueRats ?? 0;
            return context.HasValue;
        }
        if (KeldonWarlordRecipe.IsCandidate(definition.Name, definition.SetCode))
            return LibraryCreatureStatsContext.TryReadWarlord(definition, context, out toughness);
        if (definition.Extra.TryGetValue("printedToughness", out var printed))
            return printed.ValueKind == JsonValueKind.String
                && int.TryParse(printed.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out toughness);
        // Imported creatures with no printed provenance don't get the parser's fallback zero.
        if (definition.Extra.ContainsKey("setName")) return false;
        toughness = definition.Stats.Toughness;
        return true;
    }
}
