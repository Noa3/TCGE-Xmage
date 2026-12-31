// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If a nontoken creature an opponent controls would die, instead exile that card and put a 2/2 black Zombie creature
/// token onto the battlefield." (Kalitas, Traitor of Ghet; newer wording "... and create a 2/2 black Zombie creature
/// token."). A replacement of the death (CR 614.1a, 700.4): the card goes to its owner's exile instead of the graveyard,
/// so no dies trigger sees it, and the permanent's controller creates the token as part of the same event. The token
/// owed is recorded on the moved card (a tag read and removed as it arrives in exile), because the destination hook only
/// chooses the zone. Only one replacement applies to the one event: the first permanent found decides.
/// </summary>
internal static partial class ZoneChangeReplacements
{
    internal const string DeathTokenTagPrefix = "magic.replacement.death-token:";

    [GeneratedRegex(@"\AIf a nontoken creature an opponent controls would die, instead exile that card and (?:put (?<put>an? [^.]+? creature token) onto the battlefield|create (?<create>an? [^.]+? creature token))\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentDeathTokenLine();

    private sealed class TokenHolder { internal TokenDefinitionSpec? Token; }
    private static readonly ConditionalWeakTable<CardDefinition, TokenHolder> DeathTokens = new();

    private static TokenDefinitionSpec? DeathTokenOfLine(string line) =>
        OpponentDeathTokenLine().Match(line.Trim()) is { Success: true } match
            ? TokenDefinitionReader.Read("Create " + (match.Groups["put"].Success ? match.Groups["put"].Value : match.Groups["create"].Value) + ".")
            : null;

    /// <summary>The token the card's opponent-death replacement creates, or null when it prints none.</summary>
    internal static TokenDefinitionSpec? DeathTokenOf(CardDefinition definition) =>
        DeathTokens.GetValue(definition, static d => new TokenHolder
        {
            Token = d.OracleText.Contains("would die, instead exile that card and", StringComparison.Ordinal)
                ? d.OracleText.Split('$').Select(DeathTokenOfLine).FirstOrDefault(token => token is not null) : null,
        }).Token;

    private static bool IsDeathTokenLine(string line) => DeathTokenOfLine(line) is not null;

    /// <summary>Whether <paramref name="permanent"/>'s replacement takes the death of <paramref name="card"/>; it marks the token owed.</summary>
    private static bool ReplacesOpponentDeathWithToken(MatchState state, CardInstance permanent, CardDefinition definition, CardInstance card)
    {
        if (card.IsToken || DeathTokenOf(definition) is not { } token || !IsOpponent(state, permanent.Controller, card.Controller)) return false;
        card.Tags.RemoveWhere(tag => tag.StartsWith(DeathTokenTagPrefix, StringComparison.Ordinal));
        card.Tags.Add(DeathTokenTagPrefix + permanent.Controller.Value.ToString(CultureInfo.InvariantCulture) + "|" + token.DefinitionId);
        return true;
    }

    /// <summary>Arrival hook: the card exiled by the replacement arrives; its token is created for the replacement's controller.</summary>
    internal static void HandleDeathTokenArrival(MatchState state, CardInstanceId card, ZoneId to, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(card) is not { } moved || moved.Tags.Count == 0) return;
        var tag = moved.Tags.FirstOrDefault(t => t.StartsWith(DeathTokenTagPrefix, StringComparison.Ordinal));
        if (tag is null) return;
        moved.Tags.Remove(tag);
        if (to.Kind != ZoneKind.Exile) return;
        var body = tag[DeathTokenTagPrefix.Length..];
        var bar = body.IndexOf('|');
        if (bar <= 0 || !int.TryParse(body[..bar], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var player = state.Players.Select(p => p.Id).FirstOrDefault(id => id.Value == value);
        if (!state.TryGetPlayer(player, out var controller) || controller.HasLost) return;
        var tokenId = TokenReplacement.For(state, body[(bar + 1)..], player);
        runtime.CreateToken(tokenId, player, ZoneId.Battlefield);
        runtime.Log($"{state.Cards.GetDefinition(card).Name} is exiled instead, and a token is created.");
    }
}
