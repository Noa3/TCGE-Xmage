// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Search your library for up to four cards with different names and reveal them. Target
/// opponent chooses two of those cards. Put the chosen cards into your graveyard and the rest
/// into your hand. Then shuffle your library." (Gifts Ungiven): a sequential dispatcher
/// process — the controller searches up to four differently-named cards, the targeted opponent
/// puts two into the controller's graveyard, the rest go to the controller's hand, and the
/// library shuffles. The distinct-names rule is revalidated when the pick resolves.
/// </summary>
internal sealed class GiftsUngivenEffect : EffectComponent
{
    public override string Id => "magic:gifts-ungiven-process";
    public override string Describe() =>
        "search for up to four cards with different names; an opponent puts two in your graveyard and the rest in your hand; shuffle";

    public override void Resolve(EffectContext context)
    {
        context.Runtime.CreateDecision(new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller,
            DecisionKind.ChooseCard, GiftsProcess.PickPrompt,
            GiftsProcess.LibraryOptions(context.State, context.Controller), 0, 4,
            GiftsProcess.PickKey(context.Resolution.Id)));
    }
}

internal static class GiftsProcess
{
    internal const string Prefix = "magic.gifts-ungiven:";
    internal const string PickPrompt = "Search your library for up to four cards with different names and reveal them.";
    internal const string ChoosePrompt = "Choose two of the revealed cards to put into their owner's graveyard.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static string PickKey(AbilityInstanceId resolution) => KeyPrefix(resolution) + "pick";

    internal static string ChooseKey(AbilityInstanceId resolution, IReadOnlyList<CardInstanceId> found) =>
        FormattableString.Invariant($"{KeyPrefix(resolution)}choose:{string.Join(",", found.Select(card => card.Value))}");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] LibraryOptions(MatchState state, PlayerId player) =>
    [
        .. state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];

    internal static DecisionOption[] FoundOptions(MatchState state, IReadOnlyList<CardInstanceId> found) =>
    [
        .. found.Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)),
    ];
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyGiftsUngiven(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That Gifts Ungiven choice is no longer available.";
        var key = request.AbilityId!.Substring(GiftsProcess.Prefix.Length).Split(':');
        if (key.Length < 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId))
            return DecisionValidation.Fail(unavailable);
        var entry = state.Stack.LastOrDefault(candidate => candidate.Resolution.Id.Value == resolutionId);
        if (entry is null) return DecisionValidation.Fail(unavailable);
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return key[1] switch
        {
            "pick" => ApplyGiftsPick(state, request, answer, runtime, entry),
            "choose" => ApplyGiftsChoose(state, request, answer, runtime, entry, key),
            _ => DecisionValidation.Fail(unavailable),
        };
    }

    private DecisionValidation ApplyGiftsPick(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry)
    {
        const string unavailable = "That Gifts Ungiven choice is no longer available.";
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != GiftsProcess.PickPrompt
            || request.MinSelections != 0 || request.MaxSelections != 4 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(GiftsProcess.LibraryOptions(state, request.Player)))
            return DecisionValidation.Fail(unavailable);

        var found = answer.SelectedOptionIds
            .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        // "cards with different names": no two chosen cards share a name.
        var names = found.Select(id => state.Cards.GetDefinition(id).Name).ToArray();
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            return DecisionValidation.Fail(unavailable);
        if (found.Length > 0)
            runtime.Log($"{request.Player} reveals: {string.Join(", ", names)}.");

        var controller = entry.Controller;
        if (found.Length == 0)
        {
            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
            FinishGifts(state, entry, runtime);
            return DecisionValidation.Ok;
        }
        var opponent = entry.Resolution.PlayerTargets.FirstOrDefault();
        if (!opponent.IsValid || !state.OpponentsOf(controller).Any(candidate => candidate.Id == opponent))
        {
            MoveGiftsRest(state, runtime, found, []);
            runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
            FinishGifts(state, entry, runtime);
            return DecisionValidation.Ok;
        }
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), opponent, DecisionKind.ChooseCard,
            GiftsProcess.ChoosePrompt, GiftsProcess.FoundOptions(state, found),
            Math.Min(2, found.Length), Math.Min(2, found.Length),
            GiftsProcess.ChooseKey(entry.Resolution.Id, found)));
        return DecisionValidation.Ok;
    }

    private DecisionValidation ApplyGiftsChoose(MatchState state, DecisionRequest request, DecisionAnswer answer,
        IEffectRuntime runtime, StackEntry entry, string[] key)
    {
        const string unavailable = "That Gifts Ungiven choice is no longer available.";
        if (key.Length != 3) return DecisionValidation.Fail(unavailable);
        var found = key[2].Split(',').Select(part =>
            long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
                ? new CardInstanceId(value) : default(CardInstanceId)).ToArray();
        if (found.Any(card => !card.IsValid)) return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var expectedCount = Math.Min(2, found.Length);
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != GiftsProcess.ChoosePrompt
            || request.MinSelections != expectedCount || request.MaxSelections != expectedCount
            || request.RequiresOrdering || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(GiftsProcess.FoundOptions(state, found)))
            return DecisionValidation.Fail(unavailable);

        var chosen = answer.SelectedOptionIds
            .Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        MoveGiftsRest(state, runtime, found, chosen);
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, entry.Controller));
        FinishGifts(state, entry, runtime);
        return DecisionValidation.Ok;
    }

    private static void MoveGiftsRest(MatchState state, IEffectRuntime runtime,
        IReadOnlyList<CardInstanceId> found, IReadOnlyList<CardInstanceId> chosen)
    {
        foreach (var id in found)
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Library } card) continue;
            runtime.MoveCard(id, chosen.Contains(id)
                ? ZoneId.Of(ZoneKind.Graveyard, card.Owner)
                : ZoneId.Of(ZoneKind.Hand, card.Owner));
        }
    }

    private void FinishGifts(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        state.RemoveFromStack(entry.Id);
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is GiftsUngivenEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
    }
}
