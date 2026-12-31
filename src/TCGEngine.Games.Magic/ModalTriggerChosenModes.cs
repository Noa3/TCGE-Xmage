// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "choose one that hasn't been chosen" (CR 700.2): the modes already chosen for a modal trigger of this object, kept on the
/// source as lasting TurnBound entries (kind <see cref="Kind"/>, keyword "&lt;ability id&gt;#&lt;mode index&gt;"). A permanent that
/// enters the battlefield again is a new object (CR 400.7) and starts with every mode available.
/// </summary>
internal static class ModalTriggerChosenModes
{
    internal const string Kind = "magic.modal-mode-chosen";

    private static string Key(string abilityId, int index) =>
        abilityId + "#" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    internal static bool IsChosen(MatchState state, CardInstanceId source, string abilityId, int index) =>
        state.Cards.TryGet(source) is { } card
        && card.TurnBound.Any(effect => effect.Kind == Kind && effect.Keyword == Key(abilityId, index));

    internal static void Record(MatchState state, CardInstanceId source, string abilityId, int index)
    {
        if (state.Cards.TryGet(source) is not { } card || IsChosen(state, source, abilityId, index)) return;
        card.TurnBound.Add(new TurnBoundEffect(Kind, Key(abilityId, index), null));
    }

    /// <summary>Called for every zone change: an arrival on the battlefield forgets the modes chosen before.</summary>
    internal static void Forget(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (to.Kind != ZoneKind.Battlefield || from.Kind == ZoneKind.Battlefield || state.Cards.TryGet(id) is not { } card) return;
        card.TurnBound.RemoveAll(effect => effect.Kind == Kind);
    }
}
