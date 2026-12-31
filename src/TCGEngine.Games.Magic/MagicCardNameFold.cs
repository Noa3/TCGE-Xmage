// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The spelling-tolerant key for a card name in the Scryfall-generated tables (<see cref="MagicFormatLegality"/>,
/// <see cref="MagicColorIdentity"/>): accents removed, the ligatures Æ/Œ written out, case ignored.
/// </summary>
/// <remarks>
/// The engine's catalogue spells some names in plain ASCII where Scryfall keeps the printed letters
/// ("Anduril, Flame of the West" for "Andúril, Flame of the West", "AErathi Berserker" for "Aerathi Berserker").
/// An exact lookup refused those cards in every list format. The fold is only a fallback: a name the table holds
/// exactly is always read as itself, and a folded key that two table names share is not used at all, so the
/// fallback can never pick between two cards.
/// </remarks>
public static class MagicCardNameFold
{
    // Every non-ASCII letter the generated tables print (measured on the 2026-12-07 bulk), written out. A table,
    // not Unicode normalization: the engine runs with invariant globalization, where String.Normalize leaves
    // accented letters as they are.
    private static readonly Dictionary<char, string> Letters = new()
    {
        ['Æ'] = "Ae", ['æ'] = "ae", ['Œ'] = "Oe", ['œ'] = "oe",
        ['À'] = "A", ['Á'] = "A", ['Â'] = "A", ['Ä'] = "A", ['à'] = "a", ['á'] = "a", ['â'] = "a", ['ä'] = "a",
        ['É'] = "E", ['È'] = "E", ['Ê'] = "E", ['é'] = "e", ['è'] = "e", ['ê'] = "e", ['ë'] = "e",
        ['Í'] = "I", ['í'] = "i", ['î'] = "i", ['ï'] = "i",
        ['Ñ'] = "N", ['ñ'] = "n",
        ['Ó'] = "O", ['Ö'] = "O", ['ó'] = "o", ['ô'] = "o", ['õ'] = "o", ['ö'] = "o", ['ō'] = "o",
        ['Ú'] = "U", ['Ü'] = "U", ['ú'] = "u", ['û'] = "u", ['ü'] = "u",
        ['\uA789'] = ":", // MODIFIER LETTER COLON, as in Ratonhnhaké꞉ton
    };

    public static string Fold(string name)
    {
        var builder = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            if (Letters.TryGetValue(character, out var plain))
                builder.Append(plain);
            else
                builder.Append(character);
        }
        return builder.ToString().ToLowerInvariant();
    }

    /// <summary>The folded keys of <paramref name="rows"/> that belong to exactly one name.</summary>
    public static Dictionary<string, T> UniqueFolds<T>(IReadOnlyDictionary<string, T> rows)
    {
        var folds = new Dictionary<string, T>(StringComparer.Ordinal);
        var shared = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, value) in rows)
        {
            var key = Fold(name);
            if (!folds.TryAdd(key, value))
                shared.Add(key);
        }
        foreach (var key in shared)
            folds.Remove(key);
        return folds;
    }
}
