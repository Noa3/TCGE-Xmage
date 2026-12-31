// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Evoke with a pitch cost (CR 702.74a, 118.9): "Evoke—Exile a white card from your hand." (Solitude and the other
/// Modern Horizons 2 Incarnations). The evoked cast carries both <see cref="Evoke.Choice"/> and <see cref="Choice"/>: the
/// chosen hand card of the printed color (never the spell itself) is exiled instead of paying mana, the cast card is
/// tagged evoked, and the printed Evoke line is the "sacrifice it" entry trigger.
/// </summary>
internal static partial class PitchCast
{
    [GeneratedRegex(@"\AEvoke(?:—|--| - |-)Exile an? (?<color>white|blue|black|red|green) card from your hand\.(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EvokeLineRegex();

    internal static bool IsEvokeLine(string line) => EvokeLineRegex().IsMatch(line.Trim());

    /// <summary>The pitch part of a printed pitch-evoke line, or null.</summary>
    internal static Pitch? EvokeOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Evoke", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (EvokeLineRegex().Match(field.Trim()) is { Success: true } match) return new Pitch(0, match.Groups["color"].Value);
        return null;
    }

    /// <summary>A printed pitch alternative cost: "rather than pay" (Force of Will) or a pitch evoke.</summary>
    internal static Pitch? OfAny(CardDefinition definition) => Of(definition) ?? EvokeOf(definition);
}

public sealed partial class MagicRules
{
    // A pitch-evoked cast from hand: one eligible other hand card per offer, no mana.
    private IEnumerable<LegalAction> GetPitchEvokeActions(MatchState state, PlayerId player, CardInstanceId id, CardDefinition definition,
        PitchCast.Pitch pitch)
    {
        foreach (var pitchCard in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray()
                     .Where(candidate => candidate != id && PitchCast.IsEligible(state, player, candidate, pitch)))
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(definition), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Evoke.Choice, PitchCast.Choice],
                    ChosenCostCards = [pitchCard], Targets = target.Cards, StackTargets = target.Stack, PlayerTargets = target.Players };
                if (Validate(state, cast).Accepted)
                    yield return new LegalAction(cast, $"Play {definition.Name} (evoked, exile {state.Cards.GetDefinition(pitchCard).Name})", definition.Name);
            }
    }
}
