// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal readonly record struct LibraryCreatureStatsContext(int ControlledSwamps, int PlagueRats,
    Lazy<int> ControlledNonWallCreatures)
{
    internal static bool TryReadWarlord(CardDefinition definition, LibraryCreatureStatsContext? context, out int size)
    {
        size = 0;
        if (!context.HasValue || !KeldonWarlordRecipe.Matches(definition)) return false;
        size = context.Value.ControlledNonWallCreatures.Value;
        return true;
    }
}

/// <summary>Known library-zone power from a numeric base or a supported characteristic-defining ability.</summary>
internal static class MagicLibraryPower
{
    internal static bool TryReadKnown(CardDefinition definition, LibraryCreatureStatsContext? context, out int power)
    {
        if (GaeasLiegeRecipe.Matches(definition))
        {
            power = 0; // Its conditional abilities do not define * in the library (CR 208.2a / 604.3a).
            return true;
        }
        if (SwampCreatureStatsRecipe.Knows(definition.Name))
        {
            power = context?.ControlledSwamps ?? 0;
            return context.HasValue && SwampCreatureStatsRecipe.HasCharacteristic(definition);
        }
        if (PlagueRatsRecipe.IsCandidate(definition.Name, definition.SetCode))
        {
            power = context?.PlagueRats ?? 0;
            return context.HasValue && PlagueRatsRecipe.Matches(definition);
        }
        if (KeldonWarlordRecipe.IsCandidate(definition.Name, definition.SetCode))
            return LibraryCreatureStatsContext.TryReadWarlord(definition, context, out power);
        // Hand-written definitions specify their numeric base directly. Imported definitions retain
        // corrected printed provenance; unresolved '*', X or malformed data must NOT become the
        // importer's fallback Stats.Power=0.
        if (!definition.Extra.TryGetValue("printedPower", out var printed))
        {
            power = definition.Stats.Power;
            return true;
        }
        power = 0;
        return printed.ValueKind == JsonValueKind.String
            && int.TryParse(printed.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out power);
    }
}
