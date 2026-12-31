// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile that card until ~ leaves the battlefield." (Brain Maggot, Kitesail Freebooter): the chosen
/// hand card is exiled and returned to its owner's hand when the source leaves the battlefield.
/// </summary>
internal static class HandExileUntilLeave
{
    internal const string Marker = "magic.exiled-from-hand-until-source-leaves";

    internal static void Record(MatchState state, CardInstanceId sourceId, CardInstance exiled)
    {
        if (state.Cards.TryGet(sourceId) is not { Zone.Kind: ZoneKind.Battlefield } source
            || exiled.Zone.Kind != ZoneKind.Exile) return;
        source.TurnBound.Add(new TurnBoundEffect(Marker,
            exiled.Id.Value.ToString(CultureInfo.InvariantCulture), null));
    }

    internal static void ReturnLinked(MatchState state, CardInstanceId sourceId, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(sourceId) is not { } source || !source.HasTurnBound(Marker)) return;
        var linked = source.TurnBound.Where(effect => effect.Kind == Marker).ToArray();
        source.TurnBound.RemoveAll(effect => effect.Kind == Marker);
        foreach (var link in linked)
        {
            if (!long.TryParse(link.Keyword, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                || state.Cards.TryGet(new CardInstanceId(value)) is not { Zone.Kind: ZoneKind.Exile } exiled) continue;
            runtime.MoveCard(exiled.Id, ZoneId.Of(ZoneKind.Hand, exiled.Owner));
            runtime.Log($"{state.Cards.GetDefinition(exiled.Id).Name} returns to its owner's hand.");
        }
    }
}
