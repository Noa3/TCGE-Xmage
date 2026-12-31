// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// Puts a planeswalker's printed loyalty on it as it arrives on the battlefield (CR 602.12b).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The counters are the permanent, not decoration.</b> Loyalty is the only characteristic a
    /// card prints as counters rather than as a stat, and two rules read it off the object: damage
    /// removes that many counters (CR 120.3h) and a planeswalker with no loyalty counter is put into
    /// its owner's graveyard (CR 704.5i). Neither can tell the difference between "just destroyed" and
    /// "never had any", so an imported planeswalker that arrived without counters was in its owner's
    /// graveyard at the first state-based-action check - a permanent nobody could play, dying quietly
    /// with a log line that says only that it was put there.
    /// </para>
    /// <para>
    /// <b>Seeded on arrival, after the move.</b> A permanent that changes zones loses its counters
    /// (CR 122.2), which is why this runs when the object arrives rather than when it is created, and
    /// why it runs before the entry triggers are collected: the counters are on the permanent as it
    /// enters, and a trigger that reads them must not see the empty version.
    /// </para>
    /// <para>
    /// <b>Only where the data states a loyalty.</b> A definition the importer gave no number is left
    /// alone. Fixtures place their own counters, and a printing whose row carries no loyalty value
    /// would otherwise be inflated by a guessed default - the same never-guess rule the interpreters
    /// follow for every other printed number.
    /// </para>
    /// </remarks>
    private void SeedPrintedLoyaltyOnArrival(MatchState state, CardInstanceId card, IEffectRuntime runtime)
    {
        var instance = state.Cards.TryGet(card);
        if (instance is null || instance.IsFaceDown)
            return;

        var definition = state.Cards.GetDefinition(card);
        if (!definition.HasType(MagicCardTypes.Planeswalker))
            return;

        if (_pool.PrintedLoyaltyOf(definition.Id) is not { } loyalty || loyalty <= 0)
            return;

        runtime.AddCounter(card, MagicCounters.Loyalty, loyalty);
    }
}
