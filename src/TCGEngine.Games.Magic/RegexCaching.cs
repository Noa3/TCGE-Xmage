// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Room in .NET's own cache for every pattern this module passes to the static <see cref="Regex"/> methods.
/// </summary>
/// <remarks>
/// <para>
/// <c>Regex.IsMatch(text, pattern)</c> compiles its pattern once and keeps it - as long as it is among the 15 the cache
/// holds by default. The card readers use far more than that on every card, so nearly every call compiled its pattern
/// again: more than a third of the time the catalogue takes to load, and part of every match start.
/// </para>
/// <para>
/// A module initializer, so that it holds for every way into the module - a server, a deck editor, a replay, a test -
/// without each of them having to know. The size is a limit, not an allocation.
/// </para>
/// </remarks>
internal static class RegexCaching
{
    /// <summary>Well above the number of patterns in the module; what a card's name adds to a pattern is evicted again.</summary>
    internal const int Patterns = 1024;

#pragma warning disable CA2255 // a library may use a module initializer when nothing depends on when it runs
    [ModuleInitializer]
    internal static void MakeRoom() => Regex.CacheSize = Math.Max(Regex.CacheSize, Patterns);
#pragma warning restore CA2255
}
