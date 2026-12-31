// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

public static partial class PrintedRestrictions
{
    /// <summary>Only a whole unconditional self-restriction, never an exception or conditional tail.</summary>
    public static bool IsCannotBeBlockedLine(string line, string cardName)
    {
        var text = line.Trim();
        if (IsCannotBlockAndCannotBeBlockedLine(text, cardName)) return true;
        // Ability words may prefix the rule text (e.g. "Fear Gas -- Wraith can't be blocked.").
        var dash = text.IndexOf(" -- ", StringComparison.Ordinal);
        if (dash >= 0)
        {
            var after = text[(dash + 4)..].Trim();
            if (IsCannotBeBlockedLineCore(after, cardName)) return true;
        }
        return IsCannotBeBlockedLineCore(text, cardName);
    }

    private static bool IsCannotBeBlockedLineCore(string text, string cardName)
    {
        var shortName = cardName.Split(',', 2)[0];
        return text.Equals("This creature can't be blocked.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(cardName + " can't be blocked.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(shortName + " can't be blocked.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(cardName + " is unblockable.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(shortName + " is unblockable.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>"~ can't block and can't be blocked.": both unconditional self-restrictions in one line.</summary>
    internal static bool IsCannotBlockAndCannotBeBlockedLine(string line, string cardName)
    {
        var text = line.Trim();
        var shortName = cardName.Split(',', 2)[0];
        return text.Equals("This creature can't block and can't be blocked.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(cardName + " can't block and can't be blocked.", StringComparison.OrdinalIgnoreCase)
            || text.Equals(shortName + " can't block and can't be blocked.", StringComparison.OrdinalIgnoreCase);
    }

    public static bool CannotBeBlocked(string text, string cardName) =>
        text.Split('$').Any(line => IsCannotBeBlockedLine(line, cardName));
}
