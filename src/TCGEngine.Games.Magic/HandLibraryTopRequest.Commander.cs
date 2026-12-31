// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class HandLibraryTopRequest
{
    private const string LibraryPrompt = "Put your commander into the command zone instead of your library? (CR 903.9b)";
    private const string LibraryOption = "magic.commander.replace-library";

    private sealed record Placement(CardInstanceId[] Cards, long[] Versions, int Commanders, int Answered, int Replaced)
    {
        public int Next
        {
            get
            {
                for (var index = 0; index < Cards.Length; index++)
                    if ((Commanders & (1 << index)) != 0 && (Answered & (1 << index)) == 0) return index;
                return -1;
            }
        }
    }

    private static string? BoundKey(StackEntry entry, DecisionRequest request, out PlayerId? owner)
    {
        owner = null;
        if (request.AbilityId is not { } actual) return null;
        var key = KeyFor(entry.Resolution);
        if (!actual.StartsWith(key, StringComparison.Ordinal)) return null;
        var suffix = actual[key.Length..];
        if (!suffix.StartsWith(":owner:", StringComparison.Ordinal)) return key;
        var token = suffix[7..].Split(':')[0];
        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id < 0
            || token != id.ToString(CultureInfo.InvariantCulture)) return null;
        owner = new PlayerId(id);
        var bound = KeyFor(entry.Resolution, owner);
        var tail = actual[bound.Length..];
        if (!tail.StartsWith(":source:", StringComparison.Ordinal)) return bound;
        var sourceToken = tail[8..].Split(':')[0];
        if (!long.TryParse(sourceToken, NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version < 0
            || sourceToken != version.ToString(CultureInfo.InvariantCulture)) return null;
        return KeyFor(entry.Resolution, owner, version);
    }

    private static long? SourceVersion(StackEntry entry, DecisionRequest request)
    {
        var key = BoundKey(entry, request, out _);
        var marker = key?.LastIndexOf(":source:", StringComparison.Ordinal) ?? -1;
        return marker >= 0 && long.TryParse(key![(marker + 8)..], NumberStyles.None,
            CultureInfo.InvariantCulture, out var version) ? version : null;
    }

    private static string PlacementKey(string key, Placement frame) => FormattableString.Invariant(
        $"{key}:put:{string.Join(",", frame.Cards.Select(card => card.Value.ToString(CultureInfo.InvariantCulture)))}:{string.Join(",", frame.Versions.Select(value => value.ToString(CultureInfo.InvariantCulture)))}:{frame.Commanders}:{frame.Answered}:{frame.Replaced}");

    private static bool TryReadPlacement(DecisionRequest request, string key, out Placement? frame)
    {
        frame = null;
        if (request.AbilityId is not { } actual || !actual.StartsWith(key + ":put:", StringComparison.Ordinal)) return false;
        var fields = actual[(key.Length + 5)..].Split(':');
        if (fields.Length != 5) return false;
        var ids = fields[0].Split(','); var moves = fields[1].Split(',');
        if (ids.Length is < 1 or > 2 || moves.Length != ids.Length) return false;
        var cards = new CardInstanceId[ids.Length]; var versions = new long[ids.Length];
        for (var index = 0; index < ids.Length; index++)
        {
            if (!long.TryParse(ids[index], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
                || !long.TryParse(moves[index], NumberStyles.None, CultureInfo.InvariantCulture, out var move) || move < 0) return false;
            cards[index] = new CardInstanceId(id); versions[index] = move;
        }
        if (cards.Distinct().Count() != cards.Length
            || !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out var commanders)
            || !int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out var answered)
            || !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out var replaced)
            || commanders <= 0 || commanders >= (1 << cards.Length) || answered < 0 || replaced < 0
            || (answered & ~commanders) != 0 || (replaced & ~answered) != 0) return false;
        var parsed = new Placement(cards, versions, commanders, answered, replaced);
        var next = parsed.Next;
        // Only an ordered prefix can have real earlier answers; later bits cannot skip a choice.
        if (next < 0 || answered != (commanders & ((1 << next) - 1)) || PlacementKey(key, parsed) != actual) return false;
        frame = parsed; return true;
    }

    private static DecisionValidation ValidatePlacement(MatchState state, DecisionRequest request, Placement frame,
        Func<CardInstanceId, bool>? isCommander, Func<CardInstanceId, long>? moveVersion)
    {
        var hand = CurrentHand(state, request.Player);
        var target = frame.Cards[frame.Next];
        if (isCommander is null || moveVersion is null || request.Kind != DecisionKind.YesNo || request.RequiresOrdering
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.Prompt != LibraryPrompt
            || request.MoveToZone is not null || request.TapOnArrival || request.Options.Count != 2
            || !request.Options.Select(option => option.Id).SequenceEqual(new[] { LibraryOption, DecisionOptions.Decline })
            || request.Options[0].Label != "Put into command zone instead" || request.Options[1].Label != "Put on top of owner's library"
            || request.Options.Any(option => !option.Enabled || option.Card != target || option.Amount != 0 || option.Group is not null))
            return DecisionValidation.Fail("This hand-to-library replacement has an invalid choice signature.");
        for (var index = 0; index < frame.Cards.Length; index++)
            if (!hand.Contains(frame.Cards[index]) || isCommander(frame.Cards[index]) != ((frame.Commanders & (1 << index)) != 0)
                || (frame.Commanders & (1 << index)) != 0 && moveVersion(frame.Cards[index]) != frame.Versions[index])
                return DecisionValidation.Fail("The ordered hand cards or commander incarnation are no longer available.");
        return DecisionValidation.Ok;
    }

    private static void OfferPlacement(MatchState state, PlayerId owner, IEffectRuntime runtime, string key, Placement frame)
    {
        var card = frame.Cards[frame.Next];
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), owner, DecisionKind.YesNo, LibraryPrompt,
            new[] { new DecisionOption(LibraryOption, "Put into command zone instead", card),
                new DecisionOption(DecisionOptions.Decline, "Put on top of owner's library", card) }, abilityId: PlacementKey(key, frame)));
    }

    private static DecisionValidation ApplyPlacement(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, string key, Placement frame)
    {
        var bit = 1 << frame.Next;
        var next = frame with { Answered = frame.Answered | bit,
            Replaced = frame.Replaced | (answer.SelectedOptionIds[0] == LibraryOption ? bit : 0) };
        if (next.Next >= 0)
        {
            state.RemovePendingDecision(request.Id);
            runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
            OfferPlacement(state, request.Player, runtime, key, next);
            return DecisionValidation.Ok;
        }
        // Resolve every replacement before any ordered card moves. Reverse insertion preserves
        // next-draw-first order among only the cards whose original library moves still happen.
        for (var index = next.Cards.Length - 1; index >= 0; index--)
            if ((next.Replaced & (1 << index)) != 0)
                runtime.MoveCard(next.Cards[index], ZoneId.Of(ZoneKind.CommandZone, request.Player));
            else runtime.MoveCardToLibraryTop(next.Cards[index], request.Player);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
