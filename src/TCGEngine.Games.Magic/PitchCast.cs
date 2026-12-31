// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may pay 1 life and exile a blue card from your hand rather than pay Force of Will's mana cost."
/// (and Pyrokinesis's lifeless twin): an alternative casting cost announced with the pitch choice,
/// paid by exiling the chosen hand card (and the life, in CompleteSpellCast) instead of mana.
/// </summary>
internal static partial class PitchCast
{
    internal const string Choice = "magic.pitch";

    internal sealed record Pitch(int Life, string ColorWord);

    [GeneratedRegex(@"\AYou may (?:pay (?<life>\d+) life and )?exile an? (?<color>white|blue|black|red|green) card (?:with converted mana cost (?:X|\d+) )?from your hand rather than pay .+?'s mana cost\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static Pitch? Of(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (LineRegex().Match(field.Trim()) is { Success: true } match)
                return new Pitch(
                    match.Groups["life"].Success && int.TryParse(match.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life) ? life : 0,
                    match.Groups["color"].Value);
        return null;
    }

    internal static bool IsLine(string line) => LineRegex().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this hand card can be exiled for the pitch cost (a card of the printed color).</summary>
    internal static bool IsEligible(MatchState state, PlayerId player, CardInstanceId id, Pitch pitch) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player
        && state.Cards.GetDefinition(id).ManaColors.Contains(Capitalized(pitch.ColorWord), StringComparer.Ordinal);

    private static string Capitalized(string word) =>
        word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
}

internal static class ShoalCast
{
    /// <summary>The Shoal pitch: "exile a &lt;color&gt; card with converted mana cost X from your hand
    /// rather than pay this spell's mana cost" - X is the exiled card's mana value, announced with
    /// the pitch cast as its chosen X (the AnnouncedXSpell sample programs read the base text).</summary>
    internal static bool IsShoal(CardDefinition definition) =>
        PitchCast.Of(definition) is not null
        && definition.PrintedManaCost is { } printed && printed.Contains("{X}", StringComparison.Ordinal)
        && definition.OracleText.Contains("with converted mana cost X from your hand", StringComparison.Ordinal);
}

/// <summary>
/// "If you control a Forest, rather than pay Invigorate's mana cost, you may have an opponent gain
/// 3 life.": the alternative cost is the chosen opponent's life gain, announced with the alt choice
/// (MagicRules.CompleteSpellCast pays it when the cast completes).
/// </summary>
internal static partial class InvigorateAlt
{
    internal const string Choice = "magic.invigorate-alt";

    [GeneratedRegex(@"\AIf you control a Forest, rather than pay (?<name>.+?)'s mana cost, you may have an opponent gain (?<n>\d+) life\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static bool IsLine(string line) => LineRegex().IsMatch(line.Trim());

    internal static int LifeOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (LineRegex().Match(field.Trim()) is { Success: true } match && match.Groups["name"].Value == definition.Name
                && int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life))
                return life;
        return 0;
    }

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    internal static bool ControlsForest(MatchState state, PlayerId player) =>
        MagicRules.CountCurrentLands(state, player, MagicBasicLands.Forest) > 0;
}
