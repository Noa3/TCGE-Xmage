// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;

namespace TCGEngine.Server;

public sealed partial class LobbyRegistry
{
    /// <summary>Refusal: Supervillain Rumble or a scheme selection in a room whose format is not an Archenemy format.</summary>
    public const string SchemesWithoutArchenemyRefusal = "Schemes need the Archenemy or Archenemy Commander format.";

    /// <summary>
    /// Why a lobby's Archenemy choices (CR 904) cannot become a room, or null when they can.
    /// </summary>
    /// <remarks>
    /// The format names the variant; the lobby only adds the setup (CR 904.12 Supervillain Rumble) and the
    /// host's schemes. The setups the engine cannot run and the scheme-deck rules are the rules module's
    /// own answers (<see cref="MagicArchenemy.SetupRefusal"/>, <see cref="MagicArchenemy.ValidateSelection"/>),
    /// so the lobby refuses with exactly the sentence a started match would.
    /// </remarks>
    internal static string? ArchenemyLobbyRefusal(string? gameFormat, int maxPlayers, bool supervillainRumble,
        IReadOnlyList<string> schemes)
    {
        if (!MagicArchenemy.IsArchenemyFormat(gameFormat))
            return supervillainRumble || schemes.Count > 0 ? SchemesWithoutArchenemyRefusal : null;
        var setup = supervillainRumble ? ArchenemySetup.SupervillainRumble : ArchenemySetup.Team;
        if (MagicArchenemy.SetupRefusal(setup, maxPlayers) is { } refusal)
            return refusal;
        var commanderVariant = string.Equals(gameFormat, MagicArchenemy.CommanderFormatName, StringComparison.OrdinalIgnoreCase);
        return MagicArchenemy.ValidateSelection(schemes, commanderVariant);
    }
}
