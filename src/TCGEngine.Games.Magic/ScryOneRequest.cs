// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A snapshot-safe choice tied to an explicitly supported flat scry-one spell program.</summary>
internal static class ScryOneRequest
{
    public static string KeyFor(AbilityResolution resolution) => $"magic.scry-one:{resolution.Id.Value}";

    public static bool IsScry(DecisionRequest request) =>
        request.AbilityId?.StartsWith("magic.scry-one:", StringComparison.Ordinal) == true;

    public static int InstructionIndex(ICardAbility ability) => ability.Effects switch
    {
        _ when SpellRestrictionRecipe.CounterScryCount(ability) == 1 => 1,
        [ScryOneEffect, DrawCardsEffect { Count: 1, Who: null }] when ability.Targets.Count == 0 => 0,
        [PutCreatureOnOwnersLibraryEffect, ScryOneEffect] when ability.Targets.Count == 1 => 1,
        [ReturnToHandEffect { ToController: false }, ScryOneEffect] when ability.Targets.Count == 1 => 1,
        [DestroyEffect, ScryOneEffect] when ability.Targets.Count == 1 => 1,
        [ModifyAllCreatureStatsEffect { Power: -2, Toughness: -2 }, ScryOneEffect] when ability.Targets.Count == 0 => 1,
        [ModifyStatsEffect { Power: 1 or 3, Toughness: 0, DurationText: "until end of turn" },
            GrantKeywordUntilEndOfTurnEffect { Subject: KeywordGrantSubject.Target, TargetSlot: 0, Keywords: [MagicKeywords.FirstStrike] },
            ScryOneEffect] when ability.Targets.Count == 1 => 2,
        _ => -1,
    };

    public static CardInstanceId? CurrentTopCard(MatchState state, PlayerId player)
    {
        var order = state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order;
        // CR 111.6/111.7: an off-battlefield token may await SBA, but is not a card to scry.
        for (var index = 0; index < order.Count; index++)
            if (!state.Cards.Get(order[index]).IsToken) return order[index];
        return null;
    }

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        var index = entry is null ? -1 : InstructionIndex(entry.Resolution.Ability);
        return entry is { Kind: StackItemKind.Spell, Countered: false }
            && entry.Controller == request.Player && request.AbilityId == KeyFor(entry.Resolution)
            && index >= 0
            && (SpellRestrictionRecipe.CounterScryCount(entry.Resolution.Ability) == 1
                ? IsCounterScryContinuation(state, entry, request)
                : entry.Resolution.Targets.Count == entry.Resolution.Ability.Targets.Count && entry.Resolution.StackTargets.Count == 0)
            && state.Cards.TryGet(entry.SourceCard) is { Zone.Kind: ZoneKind.Stack }
            ? entry : null;
    }

    internal static bool IsCounterScryContinuation(MatchState state, StackEntry entry, DecisionRequest request) =>
        entry.Resolution.SuspendedDecision == request.Id && entry.Resolution.Controller == request.Player
        && entry.SourceCard == entry.Resolution.Source && state.TryGetPlayer(request.Player, out var payer) && !payer.HasLost
        && entry.Resolution is { Targets.Count: 0, PlayerTargets.Count: 0, StackTargets: [{ Value: > 0 }], ChosenModes.Count: 0 }
        && entry.Resolution.StackTargets[0] != entry.Id;

    public static bool OffersCurrentTop(MatchState state, DecisionRequest request, CardInstanceId card)
    {
        var library = state.Zone(ZoneId.Of(ZoneKind.Library, request.Player));
        return EntryFor(state, request) is not null
            && request.Kind == DecisionKind.ChooseOne && request.MinSelections == 1 && request.MaxSelections == 1
            && !request.RequiresOrdering && request.MoveToZone is null && !request.TapOnArrival
            && request.Options is [{ Id: "top", Enabled: true }, { Id: "bottom", Enabled: true }]
            && request.Options.All(option => option.Card == card)
            && CurrentTopCard(state, request.Player) == card
            && state.Cards.TryGet(card) is { } instance && instance.Owner == request.Player && instance.Zone == library.Id;
    }

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        if (!IsScry(request) || request.Options.FirstOrDefault()?.Card is not { } top
            || !OffersCurrentTop(state, request, top))
            return DecisionValidation.Fail("The resolving scry choice or its top card is no longer available.");
        return DecisionValidation.Ok;
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        if (answer.SelectedOptionIds[0] == "bottom")
            runtime.PutLibraryCardOnBottom(request.Options[0].Card!.Value);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
