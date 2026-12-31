// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When this creature dies, create/put N P/T [colour] [type] creature token(s) [with keywords] [onto the battlefield]."
/// The whole sentence has to be that and nothing more: a token that is given its own ability ("It has ...", "They have ...") or a
/// condition ("dies during combat") is text the plain token reader would drop without saying so, so those stay unsupported.
/// </summary>
internal static partial class OwnDeathTokenRecipe
{
    [GeneratedRegex(@"^When (?:this creature|(?<name>.+?)) dies, (?:create|put) (?<count>a|an|one|two|three|four|five|six|seven|\d+) \d+/\d+ (?<kind>[^.""]*?) creature tokens?(?: with [a-z, ]+?)?(?: onto the battlefield)?\.$",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    private static int? CountOf(string word) => word switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7,
        _ => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null,
    };

    internal static bool Matches(string cardName, TriggeredAbility ability)
    {
        if (ability.Effects is not [CreateTokenEffect { Amount: StaticValue { Value: var amount }, Tapped: false, CounterType: null, CounterAmount: null }])
            return false;
        var match = Sentence().Match(ability.Text.Trim());
        if (!match.Success || match.Groups["name"].Success && match.Groups["name"].Value != cardName) return false;
        return CountOf(match.Groups["count"].Value) is { } count && count == amount && count > 0;
    }
}
