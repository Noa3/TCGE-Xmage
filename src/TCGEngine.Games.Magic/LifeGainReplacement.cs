// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would gain life, you gain twice that much life instead." / "... you gain that much life plus 1 instead." (CR 616.1):
/// replacements of the controller's life gain by face-up permanents printing them. The affected player orders them; the
/// additions are applied before the doublings, the order that gains the most.
/// </summary>
internal static partial class LifeGainReplacement
{
    private const string Twice = "If you would gain life, you gain twice that much life instead.";

    [GeneratedRegex(@"\AIf you would gain life, you gain that much life plus (?<n>\d+) instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Plus();

    /// <summary>(added, doubled) for one printed line, or null.</summary>
    internal static (int Plus, bool Twice)? Read(string line)
    {
        var text = line.Trim();
        if (text == Twice) return (0, true);
        return Plus().Match(text) is { Success: true } plus
            && int.TryParse(plus.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is > 0 and < 100
            ? (n, false) : null;
    }

    private const string NobodyGains = "Players can't gain life.";
    private const string OpponentsDontGain = "Your opponents can't gain life.";
    private const string GainsNoLife = "If a player would gain life, that player gains no life instead.";

    /// <summary>"Players can't gain life.", "Your opponents can't gain life.", Sulfuric Vortex's replacement (CR 119.7, 614.1).</summary>
    internal static bool IsPreventionLine(string line) => line.Trim() is NobodyGains or OpponentsDontGain or GainsNoLife;

    private static bool CantGain(MatchState state, PlayerId player)
    {
        foreach (var card in state.Battlefields)
        {
            if (card.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(card.Id).OracleText;
            if (!text.Contains("gain", StringComparison.Ordinal) || !text.Contains(" life", StringComparison.Ordinal)) continue;
            foreach (var line in text.Split('$').Select(field => field.Trim()))
                if (line is NobodyGains or GainsNoLife || line == OpponentsDontGain && card.Controller != player
                    // CR 102.3 / 805: a teammate who shares turns is not an opponent.
                    && state.TurnTeamOf(card.Controller)?.Contains(player) != true)
                    return true;
        }
        return false;
    }

    internal static int Apply(MatchState state, PlayerId player, int amount)
    {
        if (CantGainLifeThisTurnEffect.Bars(state, player) || CantGain(state, player)) return 0;
        long plus = 0;
        var doublings = 0;
        foreach (var card in state.Battlefields)
        {
            if (card.Controller != player || card.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(card.Id).OracleText;
            if (!text.Contains("If you would gain life", StringComparison.Ordinal)) continue;
            foreach (var line in text.Split('$'))
                if (Read(line) is { } replacement)
                {
                    plus += replacement.Plus;
                    if (replacement.Twice) doublings++;
                }
        }
        long total = amount + plus;
        for (var i = 0; i < doublings && total < int.MaxValue; i++) total *= 2;
        return (int)Math.Min(int.MaxValue, total);
    }
}

public sealed partial class MagicRules
{
    public int ReplaceLifeGain(MatchState state, PlayerId player, int amount) => LifeGainReplacement.Apply(state, player, amount);
}
