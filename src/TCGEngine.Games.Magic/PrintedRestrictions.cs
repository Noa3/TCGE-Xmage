// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;

namespace TCGEngine.Games.Magic;

/// <summary>Printed restrictions that the blocking rules must honour for the card itself.</summary>
/// <remarks>
/// <para>
/// <b>One pattern, two callers.</b> The spell reader uses it to admit a card whose whole text is the
/// restriction, and <c>MagicRules.CanBlock</c> uses it to refuse offers and manual declarations for
/// any card that prints the line among other abilities. Keeping the regex here means the two cannot
/// drift into "the card reads but blocks anyway" or the reverse.
/// </para>
/// <para>
/// <b>Unconditional only.</b> "can't block creatures with power 2 or less", "can't block this turn",
/// aura-host forms and unleash's conditional reminder are different sentences; they are not matched
/// and stay unread rather than being widened into a restriction the card does not print.
/// </para>
/// </remarks>
public static partial class PrintedRestrictions
{
    // "This creature" is tried first: as the second alternative it would be captured as a card
    // name and then rejected by the name check, which silently dropped the modern wording.
    [GeneratedRegex(@"^(?:This creature can't block|(?<name>[^$]+?) can't block)\.$", RegexOptions.IgnoreCase)]
    private static partial Regex CannotBlockLine();

    /// <summary>The same whole-line pattern, for the spell reader's sentence chain.</summary>
    public static Regex CannotBlockLinePattern() => CannotBlockLine();

    /// <summary>"Sunweb can't block creatures with power 2 or less." — a power-limited block ban.</summary>
    /// <remarks>
    /// The comparison is against the attacker's current power at the moment blockers are declared.
    /// Only the printed "or less" form is read; "can't block this turn", aura-host restrictions and
    /// unleash's reminder stay unread.
    /// </remarks>
    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block creatures with power (?<power>\d+) or less\.$",
        RegexOptions.IgnoreCase)]
    private static partial Regex CannotBlockPowerLine();

    /// <summary>The same power-limited pattern, for the spell reader's sentence chain.</summary>
    public static Regex CannotBlockPowerLinePattern() => CannotBlockPowerLine();

    /// <summary>The highest attacker power this card still cannot block, or null when it prints none.</summary>
    public static int? CannotBlockCreaturesWithPowerAtMost(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockPowerLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["power"].Value, out var limit) && limit >= 0) return limit;
        }
        return null;
    }

    /// <summary>Whether one printed line of this card restricts its own blocking unconditionally.</summary>
    public static bool IsCannotBlockLine(string line, string cardName)
    {
        if (IsCannotBlockAndCannotBeBlockedLine(line, cardName)) return true;
        var match = CannotBlockLine().Match(line.Trim());
        if (!match.Success) return false;
        // "This creature can't block." carries no name; the named form must be the card's own name.
        return !match.Groups["name"].Success
            || match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether any printed line of the card is that restriction.</summary>
    public static bool CannotBlock(string oracleText, string cardName) =>
        oracleText.Split('$').Any(line => IsCannotBlockLine(line, cardName) || IsCannotAttackOrBlockLine(line, cardName));

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't attack or block\.$", RegexOptions.IgnoreCase)]
    private static partial Regex CannotAttackOrBlockLine();

    public static Regex CannotAttackOrBlockLinePattern() => CannotAttackOrBlockLine();

    /// <summary>Whether one printed line is the unconditional self "can't attack or block".</summary>
    public static bool IsCannotAttackOrBlockLine(string line, string cardName)
    {
        var match = CannotAttackOrBlockLine().Match(line.Trim());
        if (!match.Success) return false;
        return !match.Groups["name"].Success
            || match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase);
    }

    public static bool CannotAttackOrBlock(string oracleText, string cardName) =>
        oracleText.Split('$').Any(line => IsCannotAttackOrBlockLine(line, cardName));

    /// <summary>Self restriction: can't attack or block if an enchantment is on the battlefield.</summary>
    public static bool CannotAttackOrBlockIfEnchantmentOnBattlefield(string oracleText, string cardName)
    {
        var line = $"{cardName} can't attack or block if an enchantment is on the battlefield.";
        var thisLine = "This creature can't attack or block if an enchantment is on the battlefield.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Self restriction: can't attack during extra turns.</summary>
    public static bool CannotAttackDuringExtraTurns(string oracleText, string cardName)
    {
        var line = $"{cardName} can't attack during extra turns.";
        var thisLine = "This creature can't attack during extra turns.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Self restriction: can't attack if it attacked during your last turn.</summary>
    public static bool CannotAttackIfAttackedDuringYourLastTurn(string oracleText, string cardName)
    {
        var line = $"{cardName} can't attack if it attacked during your last turn.";
        var thisLine = "This creature can't attack if it attacked during your last turn.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't attack if defending player controls an untapped creature with power (?<n>\d+) or (?<cmp>less|greater)\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPowerLine();

    /// <summary>Self attack restriction: can't attack if defending player controls an untapped creature with power N or less/greater.</summary>
    public static (int N, bool OrLess)? CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPower(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotAttackIfDefendingPlayerControlsUntappedCreatureWithPowerLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!int.TryParse(match.Groups["n"].Value, out var n) || n < 0) continue;
            return (n, match.Groups["cmp"].Value.Equals("less", StringComparison.OrdinalIgnoreCase));
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block (?<subtype>[A-Z][A-Za-z]+)s\.$", RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockCreatureSubtypeLine();

    /// <summary>Subtype (singular) this creature can't block, e.g. "Human" from "can't block Humans".</summary>
    public static string? CannotBlockCreatureSubtype(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockCreatureSubtypeLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            var plural = match.Groups["subtype"].Value;
            if (plural.Length == 0) continue;
            // The regex captures the singular base ("Human" from "Humans").
            return plural;
        }
        return null;
    }

    /// <summary>Line-level check for self "can't block &lt;Subtype&gt;s" (pure creature subtype).</summary>
    public static bool IsCannotBlockCreatureSubtypeLine(string line, string cardName) =>
        CannotBlockCreatureSubtype(line, cardName) is not null;

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block (?<quality>black|white|blue|red|green|artifact) creatures\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockCreatureQualityLine();

    /// <summary>Quality (color or 'artifact') of creatures this creature can't block, e.g. "black" / "artifact".</summary>
    public static string? CannotBlockCreatureQuality(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockCreatureQualityLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            return match.Groups["quality"].Value.ToLowerInvariant();
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block creatures with power (?<n>\d+) or greater\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockPowerOrGreaterLine();

    /// <summary>Minimum attacker power (inclusive) this creature can't block, e.g. 2 for "power 2 or greater".</summary>
    public static int? CannotBlockCreaturesWithPowerOrGreater(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockPowerOrGreaterLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["n"].Value, out var n)) return n;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block (?<quality>black|white|blue|red|green|artifact) creatures with power (?<n>\d+) or greater\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockQualityPowerOrGreaterLine();

    /// <summary>Quality+power threshold for "can't block &lt;quality&gt; creatures with power N or greater".</summary>
    public static (string Quality, int MinPower)? CannotBlockCreatureQualityWithPowerOrGreater(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockQualityPowerOrGreaterLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["n"].Value, out var n))
                return (match.Groups["quality"].Value.ToLowerInvariant(), n);
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't block or be blocked by creatures with power (?<n>\d+) or greater\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBlockOrBeBlockedByPowerOrGreaterLine();

    /// <summary>Combined self restriction: can't block or be blocked by creatures with power N or greater.</summary>
    public static int? CannotBlockOrBeBlockedByPowerOrGreater(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockOrBeBlockedByPowerOrGreaterLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["n"].Value, out var n)) return n;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't be blocked by creatures with power (?<n>\d+) or greater\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedByPowerOrGreaterLine();

    /// <summary>Attacker restriction: can't be blocked by creatures with power N or greater.</summary>
    public static int? CannotBeBlockedByPowerOrGreater(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBeBlockedByPowerOrGreaterLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["n"].Value, out var n)) return n;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't be blocked by creatures with power (?<n>\d+) or less\.$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedByPowerAtMostLine();

    /// <summary>Attacker restriction: can't be blocked by creatures with power N or less.</summary>
    public static int? CannotBeBlockedByPowerAtMost(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBeBlockedByPowerAtMostLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            if (int.TryParse(match.Groups["n"].Value, out var n)) return n;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't be blocked by non-(?<subtype>[A-Z][A-Za-z]+) creatures\.$", RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedByNonSubtypeLine();

    /// <summary>Attacker restriction: only creatures with this subtype may block it (e.g. "Wall").</summary>
    public static string? CannotBeBlockedByNonSubtype(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBeBlockedByNonSubtypeLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            return match.Groups["subtype"].Value;
        }
        return null;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't be blocked by (?<a>[A-Z][A-Za-z]+)s or (?<b>[A-Z][A-Za-z]+)s\.$", RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedByTwoSubtypesLine();

    /// <summary>Attacker restriction: can't be blocked by either of two creature subtypes.</summary>
    public static (string A, string B)? CannotBeBlockedByTwoSubtypes(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBeBlockedByTwoSubtypesLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            return (match.Groups["a"].Value, match.Groups["b"].Value);
        }
        return null;
    }

    /// <summary>Attacker restriction: can't be blocked by tokens.</summary>
    public static bool CannotBeBlockedByTokens(string oracleText, string cardName)
    {
        var line = $"{cardName} can't be blocked by tokens.";
        var thisLine = "This creature can't be blocked by tokens.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Attacker restriction: can't be blocked by enchanted creatures or enchantment creatures.</summary>
    public static bool CannotBeBlockedByEnchantedOrEnchantmentCreatures(string oracleText, string cardName)
    {
        var line = $"{cardName} can't be blocked by enchanted creatures or enchantment creatures.";
        var thisLine = "This creature can't be blocked by enchanted creatures or enchantment creatures.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>Attacker restriction: can't be blocked by creatures that don't have a name.</summary>
    public static bool CannotBeBlockedByNamelessCreatures(string oracleText, string cardName)
    {
        var line = $"{cardName} can't be blocked by creatures that don't have a name.";
        var thisLine = "This creature can't be blocked by creatures that don't have a name.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    [GeneratedRegex(@"^(?:This creature|(?<name>[^$]+?)) can't be blocked by (?<subtypes>[A-Z][A-Za-z]+(?: [A-Z][A-Za-z]+)*)s\.$", RegexOptions.CultureInvariant)]
    private static partial Regex CannotBeBlockedBySubtypesLine();

    /// <summary>Attacker restriction: can't be blocked by creatures with the named subtype(s) (e.g. "Eldrazi Scion").</summary>
    public static IReadOnlyList<string>? CannotBeBlockedBySubtypes(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBeBlockedBySubtypesLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase))
                continue;
            var raw = match.Groups["subtypes"].Value; // singular base: "Eldrazi Scion" from "Eldrazi Scions"
            // Exclude forms handled by more specific matchers.
            if (raw.Equals("token", StringComparison.OrdinalIgnoreCase)) continue;
            if (line.Contains("non-", StringComparison.OrdinalIgnoreCase)) continue;
            if (raw.EndsWith(" creature", StringComparison.OrdinalIgnoreCase) || raw.Equals("creature", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            return parts;
        }
        return null;
    }

    /// <summary>Self restriction: can't block creatures with power greater than this creature's power.</summary>
    public static bool CannotBlockCreaturesWithPowerGreaterThanOwnPower(string oracleText, string cardName)
    {
        var line = $"{cardName} can't block creatures with power greater than {cardName}'s power.";
        var thisLine = "This creature can't block creatures with power greater than its power.";
        foreach (var field in oracleText.Split('$'))
        {
            var t = field.Trim();
            if (t.Equals(line, StringComparison.OrdinalIgnoreCase) || t.Equals(thisLine, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    internal static bool IsCannotAttackAloneLine(string line, string cardName) =>
        line.Equals("This creature can't attack alone.", StringComparison.OrdinalIgnoreCase)
        || line.Equals(cardName + " can't attack alone.", StringComparison.OrdinalIgnoreCase);

    internal static bool IsCannotAttackAloneWithoutCounterLine(string line, string cardName)
    {
        var shortName = cardName.Split(',', 2)[0];
        return line.Equals("This creature can't attack alone unless it has a +1/+1 counter on it.", StringComparison.OrdinalIgnoreCase)
            || line.Equals(shortName + " can't attack alone unless he has a +1/+1 counter on him.", StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CannotAttackAlone(string oracleText, string cardName, bool hasPlusOneCounter) =>
        oracleText.Split('$', StringSplitOptions.TrimEntries).Any(line => IsCannotAttackAloneLine(line, cardName)
            || (!hasPlusOneCounter && IsCannotAttackAloneWithoutCounterLine(line, cardName)));

    // "Stalking Tiger can't be blocked by more than one creature." - the printed ceiling on how many
    // blockers may answer a single attacker. Same sentence shape as the unconditional marker, with a
    // number in place of the missing one: one blocker is the whole allowance.
    [GeneratedRegex(
        @"^(?:This creature|(?<name>[^$]+?)) can't be blocked by more than one creature\.$",
        RegexOptions.IgnoreCase)]
    private static partial Regex CannotBlockByMoreThanOneLine();

    /// <summary>The same ceiling pattern, for the spell reader's sentence chain.</summary>
    public static Regex CannotBlockByMoreThanOneLinePattern() => CannotBlockByMoreThanOneLine();

    /// <summary>
    /// How many creatures may block the attacker this card belongs to: one when the card prints the
    /// ceiling, null when the defender may answer with any number of blockers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Returns the ceiling, not a boolean.</b> The caller has to reject a two-blocker declaration,
    /// so the number is the currency it needs; a boolean would force a second reader to ask the same
    /// question in a different shape.
    /// </para>
    /// <para>
    /// The subject rules mirror <see cref="IsCannotBlockLine"/>: "This creature" is the card itself,
    /// a captured name must equal the card's own name, and anything else - the "each creature you
    /// control" family - is deliberately not read here.
    /// </para>
    /// </remarks>
    public static int? CannotBlockByMoreThanOne(string oracleText, string cardName)
    {
        foreach (var line in oracleText.Split('$'))
        {
            var match = CannotBlockByMoreThanOneLine().Match(line.Trim());
            if (!match.Success) continue;
            if (match.Groups["name"].Success
                && !match.Groups["name"].Value.Equals(cardName, StringComparison.OrdinalIgnoreCase)) continue;
            // "can't be blocked by more than one" caps the answer at a single blocker.
            return 1;
        }
        return null;
    }
}
