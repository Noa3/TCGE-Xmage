// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile the top card of each player's library, then you may cast any number of spells from among those
/// cards without paying their mana costs." (Etali, Primal Storm): the exiled cards carry cascade's offer
/// tag for this source, so the free-cast path (Cascade.IsOffered) admits them; each cast re-asks with the
/// remaining offered cards until the controller stops or none can be cast.
/// </summary>
internal sealed class EtaliExileCastEffect : ResolutionChoiceEffect
{
    public override string Id => "etali-exile-cast";
    public override string Describe() => "exile the top card of each player's library, then cast any number of those spells without paying their costs";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Cast any number of the exiled spells without paying their mana costs, or stop.";

    private static string DoneTag(AbilityInstanceId resolution) =>
        "magic.etali-exiled:" + resolution.Value.ToString(CultureInfo.InvariantCulture);

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (context.State.Cards.TryGet(source) is { } sourceCard && !sourceCard.Tags.Contains(DoneTag(context.Resolution.Id)))
        {
            sourceCard.Tags.Add(DoneTag(context.Resolution.Id));
            foreach (var player in context.State.Players.ToArray())
            {
                if (player.HasLost) continue;
                var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, player.Id));
                if (library.Order.Count == 0) continue;
                var top = library.Order[0];
                context.Runtime.MoveCard(top, ZoneId.Of(ZoneKind.Exile, context.State.Cards.Get(top).Owner));
                context.State.Cards.Get(top).Tags.Add(Cascade.Offer(source));
                context.Log($"{player.DisplayName} exiles {context.State.Cards.GetDefinition(top).Name}.");
            }
        }
        base.Resolve(context);
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = new List<DecisionOption>();
        foreach (var card in state.Cards.All()
                     .Where(card => card.Zone.Kind == ZoneKind.Exile && card.Tags.Contains(Cascade.Offer(source)))
                     .OrderBy(card => card.Id.Value))
            foreach (var cast in Cascade.CastOptions(state, controller, card.Id))
                options.Add(new DecisionOption($"play:{card.Id.Value}:{cast.Id}", cast.Label, card.Id));
        if (options.Count > 0)
            options.Add(new DecisionOption(DecisionOptions.Decline, "Stop casting", source));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        // The cast itself happens in MagicRules.CastEtaliChoice during the answer (CR 608.2g).
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected is [var choice] && choice.StartsWith("play:", StringComparison.Ordinal) ? [this] : [new EtaliCleanupEffect()];

    internal override void NoOptions(EffectContext context) => EtaliCleanupEffect.Clean(context);

    /// <summary>Removes this resolution's free-cast offers from whatever remains exiled.</summary>
    internal sealed class EtaliCleanupEffect : EffectComponent
    {
        public override string Id => "etali-cleanup";
        public override string Describe() => "stop casting the exiled spells";

        public override void Resolve(EffectContext context) => Clean(context);

        internal static void Clean(EffectContext context)
        {
            var tag = Cascade.Offer(context.Resolution.Source);
            foreach (var card in context.State.Cards.All().Where(card => card.Tags.Contains(tag)))
                card.Tags.Remove(tag);
            if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
                source.Tags.Remove(DoneTag(context.Resolution.Id));
        }
    }
}

public sealed partial class MagicRules
{
    // The free cast an Etali answer chose, cast during that resolution (CR 608.2g), like cascade's.
    private void CastEtaliChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (selected is not [var choice] || !choice.StartsWith("play:", StringComparison.Ordinal)) return;
        var option = request.Options.FirstOrDefault(candidate => candidate.Id == choice);
        if (option?.Card is not { } card) return;
        var inner = choice[("play:" + card.Value.ToString(CultureInfo.InvariantCulture) + ":").Length..];
        if (Cascade.TargetsOf([inner]) is not var (targets, players)) return;
        var definition = state.Cards.GetDefinition(card);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = card, Targets = targets, PlayerTargets = players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        CastCard(state, play, runtime);
        state.Cards.Get(card).Tags.Remove(Cascade.Offer(entry.Resolution.Source));
    }
}
