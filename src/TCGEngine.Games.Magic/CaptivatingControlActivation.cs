// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Gain control of target creature. It becomes a Vampire in addition to its other types." (Captivating Vampire's
/// activation body, its cost "Tap five untapped Vampires you control" is the shared tap-untapped cost). The control change
/// has no duration, so it lasts for the rest of the game (CR 611.2a); the Vampire subtype is added for as long as the
/// permanent stays on the battlefield (layer 4, AddedCharacteristics), whoever controls it later.
/// </summary>
internal static class CaptivatingControlActivation
{
    internal const string Sentence = "Gain control of target creature. It becomes a Vampire in addition to its other types.";

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(string body) =>
        body.Trim() == Sentence
            ? ([new EntryPermanentTargetSpec("creature")],
                [new GainControlOfTargetPermanentEffect(), new AddCharacteristicsToTargetEffect([], ["Vampire"])])
            : null;
}
