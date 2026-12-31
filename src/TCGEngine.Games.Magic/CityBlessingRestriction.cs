// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ can't attack or block unless you have the city's blessing." (Wayward Swordtooth; CR 702.131 ascend, CR 508.1c, 509.1c): one
/// sentence with two restrictions. <see cref="AttackConditionStatics"/> and <see cref="BlockConditionStatics"/> each read their own
/// half of it, so neither admits the line alone; the condition is <see cref="CityBlessing.Has"/>.
/// </summary>
internal static class CityBlessingRestriction
{
    private const string Tail = " can't attack or block unless you have the city's blessing.";

    // The catalogue row spells the card's own name "Wayward Sawtooth" in this line (its name is Wayward Swordtooth); the line is the
    // card's own sentence, so the one misspelt self reference is read as the card's name.
    private const string Misspelt = "Wayward Sawtooth";
    private const string Name = "Wayward Swordtooth";

    internal static bool Is(string text) => text.EndsWith(Tail, StringComparison.Ordinal);

    /// <summary>The same sentence naming one half ("can't attack unless ..." or "can't block unless ...").</summary>
    internal static string Half(string text, string verb) => (text[..^Tail.Length] == Misspelt ? Name : text[..^Tail.Length]) + $" can't {verb} unless you have the city's blessing.";
}
