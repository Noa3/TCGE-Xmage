// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Server;

/// <summary>The Limited event messages of the WebSocket endpoint (see <c>Protocol.Limited.cs</c>).</summary>
public sealed partial class WebSocketSession
{
    /// <summary>Handles a Limited event message; false when the message is not one.</summary>
    /// <remarks>
    /// Every command answers its sender with the event as the sender sees it (the request id echoed) or with an
    /// <see cref="ErrorMessage"/> carrying the refusal sentence; the registry also pushes the new state to every other
    /// member of the event.
    /// </remarks>
    private async Task<bool> TryDispatchLimitedAsync(ClientMessage message)
    {
        var session = _session!;
        LimitedEventStateMessage? state;
        string? error;
        bool ok;

        switch (message)
        {
            case RequestLimitedCatalogMessage catalog:
                await SendAsync(_registry.LimitedCatalog() with { RequestId = catalog.RequestId }).ConfigureAwait(false);
                return true;

            case ListLimitedEventsMessage list:
                await SendAsync(new LimitedEventListMessage
                {
                    RequestId = list.RequestId,
                    Events = _registry.ListLimitedEvents(session),
                }).ConfigureAwait(false);
                return true;

            case RequestLimitedStateMessage request:
                if (_registry.LimitedStateFor(session, request.EventId) is { } current)
                    await SendAsync(current with { RequestId = request.RequestId }).ConfigureAwait(false);
                else
                    await Reject(request.RequestId, $"There is no Limited event '{request.EventId}'.").ConfigureAwait(false);
                return true;

            case CreateLimitedEventMessage create:
                ok = _registry.TryCreateLimitedEvent(session, create, out state, out error);
                break;

            case JoinLimitedEventMessage join:
                ok = _registry.TryJoinLimitedEvent(session, join.EventId, out state, out error);
                break;

            case LeaveLimitedEventMessage leave:
                // A player who left has no seat to be shown; the answer is the list of events to pick the next one from.
                if (!_registry.TryLeaveLimitedEvent(session, leave.EventId, out error))
                    await Reject(leave.RequestId, error ?? "The Limited event refused the request.").ConfigureAwait(false);
                else
                    await SendAsync(new LimitedEventListMessage
                    {
                        RequestId = leave.RequestId,
                        Events = _registry.ListLimitedEvents(session),
                    }).ConfigureAwait(false);
                return true;

            case SetLimitedSeatBotMessage bot:
                ok = _registry.TrySetLimitedSeatBot(session, bot.EventId, bot.Seat, bot.IsBot, out state, out error);
                break;

            case StartLimitedEventMessage start:
                ok = _registry.TryStartLimitedEvent(session, start.EventId, out state, out error);
                break;

            case MakeDraftPickMessage pick:
                ok = _registry.TryDraftPick(session, pick.EventId, pick.CardIds, out state, out error);
                break;

            case SubmitLimitedDeckMessage deck:
                ok = _registry.TrySubmitLimitedDeck(session, deck.EventId, deck.MainDeck, deck.BasicLands, deck.Commanders, out state, out error);
                break;

            default:
                return false;
        }

        if (!ok)
            await Reject(message.RequestId, error ?? "The Limited event refused the request.").ConfigureAwait(false);
        else if (state is not null)
            await SendAsync(state with { RequestId = message.RequestId }).ConfigureAwait(false);
        return true;
    }
}
