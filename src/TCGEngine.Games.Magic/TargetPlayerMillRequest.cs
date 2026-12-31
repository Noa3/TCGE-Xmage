// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Authoritative owner ordering of a public, already-milled graveyard prefix.</summary>
internal static class TargetPlayerMillRequest
{
    private const string Prefix = "magic.target-player-mill:";
    private const string LocusPrefix = Prefix + "locus:";
    public static string KeyFor(AbilityResolution resolution, PlayerId physicalOwner) =>
        FormattableString.Invariant($"{Prefix}{resolution.Id.Value}:owner:{physicalOwner.Value}");
    internal static string LocusKey(AbilityInstanceId resolution, int moved) =>
        FormattableString.Invariant($"{LocusPrefix}{resolution.Value}:{moved}");
    internal static bool IsLocusKey(string? key) => key?.StartsWith(LocusPrefix, StringComparison.Ordinal) == true;
    public static bool IsMill(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static string Prompt(int count) => FormattableString.Invariant($"Mill: order {count} cards in your graveyard, top first.");
    internal static DecisionOption Option(CardInstanceId id, string label) =>
        new(FormattableString.Invariant($"mill-order:{id.Value}"), label, id);

    private static bool TryReadOwner(AbilityResolution resolution, DecisionRequest request, out PlayerId owner)
    {
        owner = PlayerId.None;
        if (!IsMill(request)) return false;
        var parts = request.AbilityId![Prefix.Length..].Split(':');
        if (parts.Length != 3 || parts[1] != "owner"
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0
            || id != resolution.Id.Value
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var player) || player < 0) return false;
        owner = new PlayerId(player);
        return request.AbilityId == KeyFor(resolution, owner);
    }

    public static bool IsContinuation(StackEntry entry, DecisionRequest request) =>
        !entry.Countered && entry.Resolution.Ability.Targets is [PlayerTargetSpec]
        && entry.Resolution.Targets.Count == 0 && entry.Resolution.StackTargets.Count == 0
        && entry.Resolution.PlayerTargets is [var recipient] && recipient == request.Player
        && request.Kind == DecisionKind.OrderCards
        // A triggered or activated "target player mills five cards" waits for the order like the spell (CR 701.17a).
        && (entry.Kind is StackItemKind.Spell or StackItemKind.TriggeredAbility or StackItemKind.ActivatedAbility
                && AnnouncedXProgram.Of(entry.Resolution) is [MillTargetPlayerEffect { CountsControlledLoci: false }]
                && TryReadOwner(entry.Resolution, request, out _)
            || entry.Kind == StackItemKind.ActivatedAbility && LocusLandRecipe.IsTrenchpostMill(entry.Resolution.Ability)
                && entry.Resolution.SuspendedDecision == request.Id && request.MinSelections >= 2
                && request.AbilityId == LocusKey(entry.Resolution.Id, request.MinSelections));

    public static StackEntry? EntryFor(MatchState state, DecisionRequest request)
    {
        var entry = state.Stack.LastOrDefault();
        if (entry is null || !IsContinuation(entry, request)
            || !state.TryGetPlayer(request.Player, out var chooser) || chooser.HasLost) return null;
        // An already-started ability doesn't need a physical source in any specific zone (or at all, CR 113.7a).
        if (entry.Kind is StackItemKind.ActivatedAbility or StackItemKind.TriggeredAbility) return entry;
        if (!TryReadOwner(entry.Resolution, request, out var owner)
            || !state.TryGetPlayer(owner, out var physicalOwner)) return null;
        // CR 608.2m: only the captured physical owner's departure explains the missing source.
        var source = state.Cards.TryGet(entry.SourceCard);
        return source is { Zone.Kind: ZoneKind.Stack } && source.Owner == owner
            || source is null && physicalOwner.HasLost ? entry : null;
    }

    public static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;
        var entry = EntryFor(state, request);
        if (entry is null || request.MoveToZone is not null || request.TapOnArrival || !request.RequiresOrdering
            || request.MinSelections < 2 || request.MinSelections != request.MaxSelections
            || request.Options.Count != request.MinSelections
            || request.Options.Any(option => !option.Enabled || option.Amount != 0 || option.Group is not null
                || option.Card is not { IsValid: true } card || option.Id != FormattableString.Invariant($"mill-order:{card.Value}")))
            return DecisionValidation.Fail("The resolving target-player mill order is no longer available.");
        var cards = request.Options.Select(option => option.Card!.Value).ToArray();
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, request.Player));
        var effect = (MillTargetPlayerEffect)AnnouncedXProgram.Of(entry.Resolution)[0];
        // The dynamic quantity is frozen when the group moves. Another player can leave while the owner is ordering.
        var originalLibrary = effect.CountsControlledLoci ? 0 : (long)MillTargetPlayerEffect.LibraryCards(state, request.Player).Length + cards.Length;
        var expected = effect.CountsControlledLoci ? request.MinSelections
            : effect.Count is { } fixedCount ? Math.Min(fixedCount, originalLibrary) : originalLibrary / 2;
        return expected == cards.Length && cards.Distinct().Count() == cards.Length
            && graveyard.Order.Take(cards.Length).ToHashSet().SetEquals(cards)
            && request.Options.All(option => state.Cards.TryGet(option.Card!.Value) is { } card && card.Owner == request.Player
                && card.Zone == graveyard.Id && !card.IsToken && option.Label == state.Cards.GetDefinition(card.Id).Name)
            ? DecisionValidation.Ok : DecisionValidation.Fail("The public milled group or its quantity is no longer available.");
    }

    public static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var validation = Validate(state, request, answer);
        if (!validation.Success) return validation;
        var ordered = answer.SelectedOptionIds.Select(id => request.Options.Single(option => option.Id == id).Card!.Value).ToArray();
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, request.Player));
        var group = ordered.ToHashSet();
        // Same-zone ordering only: preserve the older graveyard and never mill a second time.
        graveyard.Reorder(ordered.Concat(graveyard.Order.Where(id => !group.Contains(id))).ToArray());
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
