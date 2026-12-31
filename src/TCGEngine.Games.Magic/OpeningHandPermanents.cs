// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If ~ is in your opening hand, you may begin the game with it on the battlefield." (CR 103.6, 103.6a): after every
/// player has kept an opening hand and the mulligans are complete, players take these actions in turn order, starting with
/// the starting player. The card is put onto the battlefield, not cast; it is a permanent the moment the game begins.
/// MagicRules.Mulligans asks each player once per such card in hand (OpeningHandPermanents.Cards).
/// </summary>
public static partial class OpeningHandPermanents
{
    [GeneratedRegex(@"\AIf (?<who>this card|.+?) is in your opening hand, you may begin the game with it on the battlefield\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>Whether this printed line is the opening-hand permission of the named card.</summary>
    public static bool IsLine(string line, string name) =>
        Line().Match(line.Trim()) is { Success: true } match && (match.Groups["who"].Value == "this card" || match.Groups["who"].Value == name
            || name.IndexOf(", ", StringComparison.Ordinal) is > 0 and var comma && match.Groups["who"].Value == name[..comma]);

    /// <summary>Whether a permanent card prints the permission.</summary>
    public static bool Has(CardDefinition definition) =>
        MagicCardTypes.IsPermanent(definition.Types) && definition.OracleText.Split('$').Any(line => IsLine(line, definition.Name));

    /// <summary>The cards in this player's hand that may begin the game on the battlefield, in hand order.</summary>
    public static IEnumerable<CardInstanceId> Cards(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Where(id => Has(state.Cards.GetDefinition(id)));
}
