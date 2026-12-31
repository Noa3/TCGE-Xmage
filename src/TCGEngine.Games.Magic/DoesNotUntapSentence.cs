// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ doesn't untap during your untap step." (CR 502.3): a static restriction MagicRules.UntapAll honours for the
/// permanent's controller's untap step. Other untaps (abilities, spells) still work.
/// </summary>
internal static partial class DoesNotUntapSentence
{
    [GeneratedRegex(@"\A(?<who>.+?) (?:enters the battlefield tapped and )?doesn't untap during your untap step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string name, string line) =>
        Line().Match(line.Trim()) is { Success: true } match
        && match.Groups["who"].Value is var who
        && (who == name || who is "This creature" or "This artifact" or "This land" or "This permanent" or "This enchantment"
            || name.Contains(',') && who == name[..name.IndexOf(',')]);

    internal static bool Has(CardDefinition definition) =>
        MagicCardTypes.IsPermanent(definition.Types) && !MonolithArtifactRecipe.Knows(definition.Name)
        && definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));
}
