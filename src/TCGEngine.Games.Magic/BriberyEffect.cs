// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Search target opponent's library for a creature card and put that card onto the battlefield
/// under your control. Then that player shuffles their library." (Bribery): the caster chooses
/// a creature card in the targeted opponent's library (or fails to find one); the chosen card
/// enters under the caster's control and the library is shuffled either way.
/// </summary>
internal sealed class BriberySearchEffect : ResolutionChoiceEffect
{
    public override string Id => "bribery:search-opponent-library-creature";
    public override string Describe() =>
        "search target opponent's library for a creature card and put that card onto the battlefield under your control; that player shuffles their library";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Search your opponent's library for a creature card.";

    private static PlayerId? TargetOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target] ? target : null;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (TargetOf(resolution) is not { } target || target == chooser) return [];
        return
        [
            .. state.Zone(ZoneId.Of(ZoneKind.Library, target)).Order
                .Where(id => state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature))
                .Select(id => new DecisionOption($"card:{target.Value}:{id.Value}",
                    state.Cards.GetDefinition(id).Name, id)),
            new DecisionOption($"decline:{target.Value}", "Fail to find a creature card"),
        ];
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    private static (PlayerId Target, CardInstanceId? Card) Parse(string selected)
    {
        var parts = selected.Split(':');
        var target = parts.Length > 1 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var targetValue)
            ? new PlayerId(targetValue) : default;
        var card = parts.Length > 2 && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue)
            ? new CardInstanceId(cardValue) : (CardInstanceId?)null;
        return (target, card);
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var (target, card) = Parse(selected[0]);
        if (card is { } found && state.Cards.TryGet(found) is { } stolen)
        {
            stolen.Controller = controller;
            runtime.MoveCard(found, ZoneId.Battlefield);
            runtime.Log(FormattableString.Invariant(
                $"{controller} puts {state.Cards.GetDefinition(found).Name} from {target}'s library onto the battlefield under their control."));
        }
        else
        {
            runtime.Log($"{controller} searches {target}'s library but finds no creature card.");
        }
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, target));
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Count > 0 && Parse(selected[0]).Card is { } card ? [(card, ZoneKind.Battlefield)] : [];

    internal override void NoOptions(EffectContext context)
    {
        if (TargetOf(context.Resolution) is not { } target) return;
        context.Log($"{context.Controller} searches {target}'s library but finds no creature card.");
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, target));
    }
}
