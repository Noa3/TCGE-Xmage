// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "This ability triggers only once each turn." (CR 603.2h): the trigger is read without the sentence and its ability id is
/// marked here. TriggerEngine.Collect skips a marked ability whose source already triggered it this turn, and records the
/// trigger as a turn-bound mark on the source when it collects for the game (not for a non-destructive question).
/// </summary>
public static partial class TriggerOncePerTurn
{
    private const string Suffix = " This ability triggers only once each turn.";
    private const string Prefix = "magic.triggered-this-turn:";
    private static readonly ConcurrentDictionary<string, byte> Limited = new(StringComparer.Ordinal);

    internal static string? Split(string line) =>
        line.TrimEnd() is var trimmed && trimmed.EndsWith(Suffix, StringComparison.Ordinal) ? Singular(trimmed[..^Suffix.Length]) : null;

    // Once each turn, "Whenever one or more other creatures die" triggers exactly when "Whenever another creature dies" first
    // does: the first event of the turn is the only one that counts either way. The batch head is read in its singular form.
    private static string Singular(string text)
    {
        var match = BatchHead().Match(text);
        if (!match.Success || Noun(match.Groups["noun"].Value) is not { } noun) return text;
        var article = match.Groups["other"].Success ? "another" : noun[0] is 'a' or 'e' or 'i' or 'o' or 'u' ? "an" : "a";
        var verb = match.Groups["verb"].Value switch { "die" => "dies", "enter" => "enters", var other => other + "s" };
        return $"Whenever {article} {noun}{match.Groups["rest"].Value} {verb}{match.Groups["tail"].Value}, " + text[match.Length..];
    }

    private static string? Noun(string plural) => plural switch
    {
        "creatures" => "creature", "nontoken creatures" => "nontoken creature", "artifact creatures" => "artifact creature",
        "artifacts" => "artifact", "Elves" => "Elf", "Zombies" => "Zombie", "Humans" => "Human", "lands" => "land",
        _ => null,
    };

    [System.Text.RegularExpressions.GeneratedRegex(@"\AWhenever one or more (?<other>other )?(?<noun>nontoken creatures|artifact creatures|creatures|artifacts|Elves|Zombies|Humans|lands)(?<rest> you control| with power \d+ or less| you control with power \d+ or less)? (?<verb>die|enter)(?<tail> the battlefield under your control)?, ", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex BatchHead();

    internal static void Mark(TriggeredAbility ability) => Limited[ability.Id] = 0;

    /// <summary>A printed field is this ability's text, or is it followed by "This ability triggers only once each turn.".</summary>
    internal static bool IsPrinted(string oracleText, string abilityText) =>
        oracleText.Split('$').Any(field => field.Trim() == abilityText || Split(field.Trim()) == abilityText);

    public static bool IsLimited(TriggeredAbility ability) => !Limited.IsEmpty && Limited.ContainsKey(ability.Id);

    internal static bool UsedThisTurn(MatchState state, CardInstance source, TriggeredAbility ability) =>
        source.TurnBound.Any(effect => effect.Kind == Prefix + ability.Id && effect.ExpiresOnTurn == state.TurnNumber);

    internal static void Use(MatchState state, CardInstance source, TriggeredAbility ability) =>
        source.TurnBound.Add(new TurnBoundEffect(Prefix + ability.Id, null, state.TurnNumber));
}
