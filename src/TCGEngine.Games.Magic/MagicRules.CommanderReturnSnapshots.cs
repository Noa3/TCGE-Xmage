// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string CommanderReturnSequenceCounter="magic.commander.return-sequence";
    private const string CommanderReturnStatePrefix="magic.commander.return-state:";
    private static string CommanderReturnStateKey(CardInstanceId card,string field) =>
        FormattableString.Invariant($"{CommanderReturnStatePrefix}{card.Value}:{field}");

    private static bool HasSavedCommanderDrawLibraryObject(MatchSnapshot.SnapshotState state,
        PlayerId drawer, CardInstanceId card, long move)
    {
        // Match the library object that live answer validation will find after restoration.
        if (state.ModuleCounters.GetValueOrDefault(CommanderSourceCounterKey(card)) != 1
            || state.ModuleCounters.GetValueOrDefault(CommanderReturnStateKey(card, "move")) != move)
            return false;
        var library = ZoneId.Of(ZoneKind.Library, drawer);
        var zones = state.Zones.Where(zone => new ZoneId(zone.Kind, zone.Owner, zone.Slot) == library).Take(2).ToArray();
        var cards = state.Cards.Where(item => item.Id == card.Value).Take(2).ToArray();
        return zones is [var zone] && zone.Order.FirstOrDefault() == card.Value
            && cards is [var item] && item.Owner == drawer && item.Zone == library;
    }

    private void CaptureCommanderReturnCounters(IDictionary<string,long> counters)
    {
        counters[CommanderReturnSequenceCounter]=_commanderReturnMove;
        foreach(var (card,version) in _commanderReturnMoves.OrderBy(item=>item.Key.Value))
        {
            counters[CommanderReturnStateKey(card,"move")]=version;
            if(_commanderReturnArrivals.TryGetValue(card,out var arrival))
                counters[CommanderReturnStateKey(card,"arrival")]=arrival;
        }
    }

    private bool TryReadCommanderReturnCounters(IReadOnlyDictionary<string,long> counters,out long sequence,
        out Dictionary<CardInstanceId,long> moves,out Dictionary<CardInstanceId,long> arrivals,out string? error)
    {
        sequence=0;moves=new();arrivals=new();error=null;
        if(!counters.TryGetValue(CommanderReturnSequenceCounter,out sequence) || sequence<0)
        { error="The snapshot contains an invalid Commander return sequence.";return false; }
        foreach(var (key,value) in counters.Where(item=>item.Key.StartsWith(CommanderReturnStatePrefix,StringComparison.Ordinal)))
        {
            var parts=key[CommanderReturnStatePrefix.Length..].Split(':');
            if(parts.Length!=2 || !long.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out var id) || id<=0
                || key!=CommanderReturnStateKey(new CardInstanceId(id),parts[1]) || value<=0 || value>sequence
                || Commander is null || !counters.TryGetValue(CommanderSourceCounterKey(new CardInstanceId(id)),out var designated)
                || designated!=1 || parts[1] is not ("move" or "arrival"))
            { error="The snapshot contains an invalid Commander return counter.";return false; }
            (parts[1]=="move" ? moves : arrivals).Add(new CardInstanceId(id),value);
        }
        foreach(var (card,arrival) in arrivals)
            if(!moves.TryGetValue(card,out var move) || move!=arrival)
            { error="The snapshot Commander return arrival does not match its move.";return false; }
        return true;
    }

    private void RestoreCommanderReturnCounters(IReadOnlyDictionary<string,long> counters)
    {
        if(!TryReadCommanderReturnCounters(counters,out var sequence,out var moves,out var arrivals,out var error))
            throw new ArgumentException(error,nameof(counters));
        _commanderReturnMove=sequence;
        _commanderReturnMoves.Clear();_commanderReturnArrivals.Clear();
        foreach(var (card,version) in moves) _commanderReturnMoves.Add(card,version);
        foreach(var (card,version) in arrivals) _commanderReturnArrivals.Add(card,version);
    }
}
