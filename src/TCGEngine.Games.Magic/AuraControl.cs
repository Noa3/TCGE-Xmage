// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You control enchanted creature." (Control Magic, Mind Control): while such an Aura is attached to a legal host, the
/// Aura's controller controls it (CR 613.1b). Applied with state-based actions; the earlier controller is kept on the host so
/// control returns when the Aura no longer enchants it (to the owner if that player has left the game).
/// </summary>
internal static class AuraControl
{
    internal const string Kind = "magic.control-by-aura";

    private static string Encode(CardInstanceId aura, PlayerId previous) =>
        string.Create(CultureInfo.InvariantCulture, $"{aura.Value}>{previous.Value}");

    private static bool TryDecode(string? text, out long aura, out PlayerId previous)
    {
        aura = 0;
        previous = PlayerId.None;
        var parts = text?.Split('>');
        if (parts is not [var a, var p] || !long.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out aura)
            || !int.TryParse(p, NumberStyles.None, CultureInfo.InvariantCulture, out var player)) return false;
        previous = new PlayerId(player);
        return true;
    }

    internal static void Apply(MatchState state)
    {
        // The newest controlling Aura on each host wins (a later timestamp; CR 613.7).
        var winners = new Dictionary<CardInstanceId, CardInstance>();
        foreach (var aura in state.Battlefields)
        {
            if (aura.IsFaceDown || aura.AttachedTo is not { } host || !AuraAttachment.HasLegalHost(state, aura)
                || GenericAura.Of(state.Cards.GetDefinition(aura.Id)) is not { TakesControl: true }) continue;
            if (!winners.TryGetValue(host, out var current) || aura.Id.Value > current.Id.Value) winners[host] = aura;
        }

        // Return control the Auras no longer give.
        foreach (var card in state.Battlefields)
        {
            for (var index = card.TurnBound.Count - 1; index >= 0; index--)
            {
                var effect = card.TurnBound[index];
                if (effect.Kind != Kind || !TryDecode(effect.Keyword, out var auraId, out var previous)) continue;
                if (winners.TryGetValue(card.Id, out var winner) && winner.Id.Value == auraId) continue;
                card.TurnBound.RemoveAt(index);
                var heir = state.TryGetPlayer(previous, out var player) && !player.HasLost ? previous : card.Owner;
                if (card.Controller != heir)
                {
                    card.Controller = heir;
                    card.HasSummoningSickness = true;
                }
            }
        }

        foreach (var (hostId, aura) in winners)
        {
            var host = state.Cards.Get(hostId);
            if (!host.TurnBound.Any(effect => effect.Kind == Kind && TryDecode(effect.Keyword, out var id, out _) && id == aura.Id.Value))
                host.TurnBound.Add(new TurnBoundEffect(Kind, Encode(aura.Id, host.Controller), null));
            if (host.Controller == aura.Controller) continue;
            host.Controller = aura.Controller;
            // CR 302.6: the new controller has not controlled it continuously since their most recent turn began.
            host.HasSummoningSickness = true;
        }
    }

    internal static bool Matters(MatchState state) => state.Battlefields.Any(card =>
        card.TurnBound.Any(effect => effect.Kind == Kind)
        || !card.IsFaceDown && card.AttachedTo is not null && GenericAura.Of(state.Cards.GetDefinition(card.Id)) is { TakesControl: true });
}
