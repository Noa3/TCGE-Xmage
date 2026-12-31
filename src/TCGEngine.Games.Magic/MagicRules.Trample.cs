// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // A menu budget, not a damage/rules limit. Above it, samples retain minimum and maximum excess.
    private const int MaxSingleBlockerTrampleChoices = 128;

    private static IEnumerable<int> SingleBlockerTramplePlayerAmounts(int maximum)
    {
        var choices = Math.Min(maximum, MaxSingleBlockerTrampleChoices);
        if (choices == 1) { yield return maximum; yield break; }
        for (var index = choices - 1; index >= 0; index--)
            yield return 1 + (int)((long)(maximum - 1) * index / (choices - 1));
    }

    // CR 702.19b checks assigned lethal damage, not damage after prevention or Indestructible.
    private static int TrampleLethalDamage(MatchState state, CardInstanceId attacker, CardInstanceId blocker)
    {
        var card = state.Cards.Get(blocker);
        var remaining = (int)Math.Clamp((long)ToughnessOf(state, card) - card.Damage, 0, int.MaxValue);
        // CR 702.2c: nonzero assigned Deathtouch damage is lethal for excess checks.
        return remaining > 0 && SourceHasDamageKeyword(state, attacker, MagicKeywords.Deathtouch) ? 1 : remaining;
    }
}
