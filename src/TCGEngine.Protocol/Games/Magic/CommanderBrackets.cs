// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>Public, self-reported Commander deck metadata, never a player rating or deck certificate.</summary>
public static class CommanderBrackets
{
    public const int Minimum = 1;
    public const int Maximum = 5;
    public const string InvalidDeclaration = "commander_bracket.invalid";

    /// <remarks>
    /// The Commander family for brackets is <c>commander</c>, <c>commander-teams</c> and <c>magic-commander-1v1</c>:
    /// the brackets are a Commander system (magic.wizards.com/en/formats/commander), and a team Commander table plays
    /// Commander decks under the same deck rules (<c>MagicFormat.CommanderTeams</c>: 100 cards, one commander,
    /// singleton). Brawl has its own page and no brackets.
    /// </remarks>
    public static bool IsCommander(string? gameId, string? gameFormat) =>
        string.Equals(gameId, "magic", StringComparison.OrdinalIgnoreCase)
        && (string.Equals(gameFormat, "commander", StringComparison.OrdinalIgnoreCase)
            || string.Equals(gameFormat, "commander-teams", StringComparison.OrdinalIgnoreCase)
            || string.Equals(gameFormat, "magic-commander-1v1", StringComparison.OrdinalIgnoreCase));

    public static bool IsValid(int? bracket) => bracket is null || bracket is >= Minimum and <= Maximum;

    public static bool Accepts(string? gameId, string? gameFormat, int? bracket) =>
        IsValid(bracket) && (bracket is null || IsCommander(gameId, gameFormat));
}
