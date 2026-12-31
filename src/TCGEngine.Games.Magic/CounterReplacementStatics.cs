// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Counter prohibitions and replacement statics read from printed lines (CR 122.1, 614.1):
/// Solemnity ("Counters can't be put on artifacts, creatures, enchantments, or lands." /
/// "Players can't get counters."), Primal Vigor (global doubling of +1/+1 counters and of tokens),
/// Pir, Imaginative Rascal ("a permanent your team controls"), Winding Constrictor ("an artifact or
/// creature you control"). Counter additions are applied before doublings (CR 614.1c: the affected
/// object's controller chooses the order that gives the most counters).
/// </summary>
internal static partial class CounterReplacementStatics
{
    [GeneratedRegex(@"\ACounters can't be put on (?<list>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex CantBePut();

    internal const string PlayersCantGet = "Players can't get counters.";
    internal const string GlobalTwiceCreature = "If one or more +1/+1 counters would be placed on a creature, twice that many +1/+1 counters are placed on that creature instead.";
    private const string PlusOneTeam = "If one or more counters would be put on a permanent your team controls, that many plus one of each of those kinds of counters are put on that permanent instead.";
    private const string PlusOneArtifactOrCreature = "If one or more counters would be put on an artifact or creature you control, that many plus one of each of those kinds of counters are put on that artifact or creature instead.";
    private const string GlobalTokenModern = "If one or more tokens would be created, twice that many of those tokens are created instead.";
    private const string GlobalTokenOld = "If one or more tokens would be put onto the battlefield, twice that many of those tokens are put onto the battlefield instead.";

    // Older printings say "placed" for "put".
    private static string Modern(string line) => line.Trim()
        .Replace(" would be placed on ", " would be put on ", StringComparison.Ordinal)
        .Replace(" are placed on ", " are put on ", StringComparison.Ordinal);

    private static readonly string[] PlusOneTeamLines = [PlusOneTeam];
    private static readonly string[] PlusOneArtifactLines = [PlusOneArtifactOrCreature];

    internal static bool IsLine(string line)
    {
        var text = line.Trim();
        return CantBePut().Match(text) is { Success: true } listed && KnownList(listed.Groups["list"].Value) || text == PlayersCantGet
            || Modern(text) == PlusOneTeam || Modern(text) == PlusOneArtifactOrCreature
            || text is GlobalTokenModern or GlobalTokenOld
            || Modern(text) == "If one or more +1/+1 counters would be put on a creature, twice that many +1/+1 counters are put on that creature instead.";
    }

    // Every word of "Counters can't be put on <list>" must be one the runtime check below understands; an unknown word would be skipped.
    private static bool KnownList(string list) => list
        .Split([", ", ",", " and ", " or "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(raw => raw.TrimEnd('.').Trim())
        .Select(word => word.StartsWith("or ", StringComparison.Ordinal) ? word[3..] : word.StartsWith("and ", StringComparison.Ordinal) ? word[4..] : word)
        .All(word => word is "permanents" or "a permanent" or "artifacts" or "creatures" or "enchantments" or "lands" or "planeswalkers" or "battles");

    internal static bool HasStaticLine(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsLine);

    private static bool Prints(MatchState state, CardInstance card, string line) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => field.Trim() == line);

    private static bool PrintsModern(MatchState state, CardInstance card, string line) =>
        !card.IsFaceDown && state.Cards.GetDefinition(card.Id).OracleText is var text
        && text.Split('$').Any(field => Modern(field) == line);

    /// <summary>Whether a "Counters can't be put on ..." line forbids counters on this permanent now.</summary>
    internal static bool ProhibitsCounters(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } target) return false;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(source.Id).OracleText;
            if (!text.Contains("Counters can't be put on ", StringComparison.Ordinal)) continue;
            foreach (var field in text.Split('$'))
            {
                if (CantBePut().Match(field.Trim()) is not { Success: true } match) continue;
                foreach (var raw in match.Groups["list"].Value
                             .Split([", ", ",", " and ", " or "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var word = raw.TrimEnd('.').Trim();
                    if (word.Equals("permanents", StringComparison.OrdinalIgnoreCase)
                        || word.Equals("a permanent", StringComparison.OrdinalIgnoreCase)) return true;
                    var type = word.EndsWith('s') ? word[..^1] : word;
                    if (MagicRules.HasCurrentType(state, id, type)) return true;
                }
            }
        }
        return false;
    }

    internal static bool PlayersCantGetCounters(MatchState state) =>
        state.Battlefields.Any(card => Prints(state, card, PlayersCantGet));

    /// <summary>Additive and doubling counters replacements from the statics in this file.</summary>
    internal static (int PlusOnes, int Doublings) Extra(MatchState state, CardInstance card, string counterType)
    {
        var plusOnes = 0;
        var doublings = 0;
        var isCreature = state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Creature)
            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature);
        var isArtifactOrCreature = isCreature || state.Cards.GetDefinition(card.Id).HasType(MagicCardTypes.Artifact)
            || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact);
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(source.Id).OracleText;
            if (text.Contains("would be put on ", StringComparison.Ordinal) || text.Contains("would be placed on ", StringComparison.Ordinal))
            {
                foreach (var rawLine in text.Split('$'))
                {
                    var line = Modern(rawLine);
                    if (line == "If one or more +1/+1 counters would be put on a creature, twice that many +1/+1 counters are put on that creature instead."
                        && counterType == MagicCounters.PlusOnePlusOne && isCreature)
                        doublings++;
                    if (line == PlusOneTeam && card.Controller == source.Controller)
                        plusOnes++;
                    if (line == PlusOneArtifactOrCreature && card.Controller == source.Controller && isArtifactOrCreature)
                        plusOnes++;
                }
            }
        }
        return (plusOnes, doublings);
    }

    /// <summary>Global token doubling (Primal Vigor) for any player's token creation.</summary>
    internal static int GlobalTokenMultiplier(MatchState state)
    {
        var doublers = state.Battlefields.Count(card => !card.IsFaceDown
            && MagicRules.HasPrintedAbilities(card) && state.Cards.GetDefinition(card.Id).OracleText.Split('$')
                .Any(field => field.Trim() is GlobalTokenModern or GlobalTokenOld));
        return doublers == 0 ? 1 : 1 << Math.Min(doublers, 10);
    }
}
