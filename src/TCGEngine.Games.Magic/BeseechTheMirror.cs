// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Beseech the Mirror: "Search your library for a card, exile it face down, then shuffle. If this spell was bargained, you may
/// cast the exiled card without paying its mana cost if that spell's mana value is 4 or less. Put the exiled card into your hand
/// if it wasn't cast this way." Two questions in one program: the search (<see cref="BeseechSearchEffect"/>), then the free cast
/// or the hand (<see cref="BeseechCastEffect"/>). The exiled card is linked to the spell by a tag.
/// </summary>
internal static class BeseechTheMirror
{
    internal const string ProgramText = "Search your library for a card, exile it face down, then shuffle. If this spell was bargained, you may cast the exiled card without paying its mana cost if that spell's mana value is 4 or less. Put the exiled card into your hand if it wasn't cast this way.";

    internal const string LinkPrefix = "magic.beseech-exiled:";
    internal const string OfferPrefix = "magic.beseech-offer:";

    internal static string Link(CardInstanceId source) => LinkPrefix + source.Value.ToString(CultureInfo.InvariantCulture);

    internal static CardInstance? Exiled(MatchState state, CardInstanceId source) =>
        state.Cards.All().FirstOrDefault(card => card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(Link(source)));

    internal static bool IsOffered(CardInstance card) =>
        card.Zone.Kind == ZoneKind.Exile && card.Tags.Any(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    /// <summary>Puts the exiled card into its owner's hand face up and forgets the link.</summary>
    internal static void ToHand(MatchState state, IEffectRuntime runtime, CardInstanceId source)
    {
        if (Exiled(state, source) is not { } card) return;
        card.Tags.RemoveWhere(tag => tag.StartsWith(LinkPrefix, StringComparison.Ordinal) || tag.StartsWith(OfferPrefix, StringComparison.Ordinal));
        card.IsFaceDown = false;
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
    }
}

/// <summary>"Search your library for a card, exile it face down, then shuffle."</summary>
internal sealed class BeseechSearchEffect : ResolutionChoiceEffect
{
    internal const string Question = "Search your library for a card to exile face down.";
    public override string Id => "beseech-search";
    public override string Describe() => "search your library for a card, exile it face down, then shuffle";
    internal override bool LooksAtLibrary => true;
    internal override string Prompt(MatchState state, PlayerId controller) => Question;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Select(id => new DecisionOption("card:" + id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(id).Name, id))];

    // The spell's entry is off the stack while the answer is applied; MagicRules.ExileBeseechChoice links the card to it.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override void NoOptions(EffectContext context) => context.Runtime.ShuffleLibraryExcept(context.Controller, []);
}

/// <summary>
/// "If this spell was bargained, you may cast the exiled card without paying its mana cost if that spell's mana value is 4 or
/// less. Put the exiled card into your hand if it wasn't cast this way." Without the bargain, a mana value above 4 or no legal
/// cast, the card goes to the hand without a question.
/// </summary>
internal sealed class BeseechCastEffect : ResolutionChoiceEffect
{
    internal const string Question = "Cast the exiled card without paying its mana cost, or put it into your hand.";
    internal const string HandOption = "hand";
    public override string Id => "beseech-cast";
    public override string Describe() => "if bargained, you may cast the exiled card (mana value 4 or less) free; otherwise put it into your hand";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => Question;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (!Bargain.IsChosen(resolution.ChosenModes) || BeseechTheMirror.Exiled(state, resolution.Source) is not { } card
            || card.Owner != chooser || MagicPermanentManaValue.OfDefinition(state.Cards.GetDefinition(card.Id)) > 4) return [];
        var casts = Cascade.CastOptions(state, chooser, card.Id);
        if (casts.Count == 0) return [];
        casts.Add(new DecisionOption(HandOption, $"Put {state.Cards.GetDefinition(card.Id).Name} into your hand", card.Id));
        return [.. casts];
    }

    // MagicRules.CastBeseechChoice casts the card or puts it into the hand.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }

    internal override void NoOptions(EffectContext context) => BeseechTheMirror.ToHand(context.State, context.Runtime, context.Resolution.Source);
}

public sealed partial class MagicRules
{
    // "exile it face down, then shuffle": the chosen library card, linked to the resolving spell.
    private static void ExileBeseechChoice(MatchState state, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        var controller = entry.Resolution.Controller;
        if (selected is [var option] && state.Cards.TryGet(ResolutionChoiceEffect.CardOf(option)) is { Zone.Kind: ZoneKind.Library } card
            && card.Owner == controller)
        {
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
            var exiled = state.Cards.Get(card.Id);
            exiled.IsFaceDown = true;
            exiled.Tags.Add(BeseechTheMirror.Link(entry.Resolution.Source));
        }
        runtime.ShuffleLibraryExcept(controller, []);
    }

    // The free cast of the card Beseech the Mirror exiled; a cast that cannot be made puts the card into the hand.
    private void CastBeseechChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        var source = entry.Resolution.Source;
        if (BeseechTheMirror.Exiled(state, source) is not { } card) return;
        if (Cascade.TargetsOf(selected) is var (targets, players) && card.Owner == request.Player)
        {
            var definition = state.Cards.GetDefinition(card.Id);
            var play = new PlayCardAction
            {
                Player = request.Player, Card = card.Id, Targets = targets, PlayerTargets = players,
                ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
            };
            if (ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted)
            {
                // Casting the exiled card turns it face up (CR 708.2).
                card.IsFaceDown = false;
                card.Tags.Add(BeseechTheMirror.OfferPrefix + entry.Id.Value.ToString(CultureInfo.InvariantCulture));
                CastCard(state, play, runtime);
                if (state.Cards.TryGet(card.Id) is { } after)
                    after.Tags.RemoveWhere(tag => tag.StartsWith(BeseechTheMirror.OfferPrefix, StringComparison.Ordinal)
                        || after.Zone.Kind != ZoneKind.Exile && tag.StartsWith(BeseechTheMirror.LinkPrefix, StringComparison.Ordinal));
            }
        }
        if (state.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Exile }) BeseechTheMirror.ToHand(state, runtime, source);
    }
}
