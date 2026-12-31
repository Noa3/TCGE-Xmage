// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Put X +1/+1 counters on target land you control. That land becomes a 0/0 Elemental creature with haste. It's still a
/// land." (Waker of the Wilds): a sentence after a targeted head that animates the same target. It is read as the target
/// animation of the head's own target phrase, so the animation acts on target 0 like the head (CR 608.2c: "that land" is
/// the object the head chose). "It's still a land." belongs to the animation sentence before it and is joined to it.
/// </summary>
internal static partial class TargetedTriggerBody
{
    [GeneratedRegex(@"\AThat (?<noun>land|creature|artifact|permanent) becomes (?<rest>an? \d{1,2}/\d{1,2} \S.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThatTargetBecomes();

    private const string StillALand = "It's still a land";

    /// <summary>The sentences with "It's still a land" joined to the animation sentence it completes.</summary>
    private static string[] WithStillALandJoined(string[] sentences)
    {
        if (!sentences.Skip(1).Contains(StillALand, StringComparer.Ordinal)) return sentences;
        var joined = new List<string>();
        foreach (var sentence in sentences)
        {
            if (sentence == StillALand && joined.Count > 0 && joined[^1].Contains(" becomes ", StringComparison.Ordinal)
                && !joined[^1].EndsWith(StillALand, StringComparison.Ordinal))
                joined[^1] += ". " + StillALand;
            else joined.Add(sentence);
        }
        return [.. joined];
    }

    /// <summary>"That land becomes a 0/0 Elemental creature with haste[. It's still a land]" on the head's one target.</summary>
    private static IReadOnlyList<IEffect>? AnimatedTargetTail(string sentence, ITargetSpec head, string cardName)
    {
        if (head is not EntryPermanentTargetSpec { UpToOne: false } permanent
            || ThatTargetBecomes().Match(sentence) is not { Success: true } match
            || !(permanent.Subject == match.Groups["noun"].Value || permanent.Subject.StartsWith(match.Groups["noun"].Value + " ", StringComparison.Ordinal)))
            return null;
        return Clause("target " + permanent.Subject + " becomes " + match.Groups["rest"].Value, cardName) is
            { Spec: EntryPermanentTargetSpec again, Effects: [AnimateSelfEffect] effects } && again.Subject == permanent.Subject
            ? effects : null;
    }
}
