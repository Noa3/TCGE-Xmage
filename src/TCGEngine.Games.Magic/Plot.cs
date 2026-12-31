// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Plot {cost} (CR 702.170): from the hand during your main phase with an empty stack, pay {cost} and exile the card; it becomes
/// plotted. On a later turn its owner may cast it from exile without paying its mana cost, as a sorcery. Plotting is modelled as
/// a sorcery-timed hand ability (as Suspend is); the plotted card carries the turn it was plotted (Plot.TagPrefix) and MagicRules
/// offers the cast (GetPlotActions) with the choice magic.plot.
/// </summary>
internal static partial class Plot
{
    internal const string Choice = "magic.plot";
    internal const string TagPrefix = "magic.plotted:";

    [GeneratedRegex(@"\APlot (?<cost>(?:\{(?:\d{1,2}|[WUBRGC])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static string? CostOf(string line) => Line().Match(line.Trim()) is { Success: true } match ? match.Groups["cost"].Value : null;

    internal static bool IsLine(string line) => CostOf(line) is not null;

    internal static bool Has(CardDefinition definition) => definition.OracleText.Split('$').Any(IsLine);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static ActivatedAbility Ability(XmageCard card, IReadOnlyList<ICost> price, string text) =>
        new($"{card.Id}:plot", "Plot", price, [], [new PlotEffect()], text,
            activation: [FromHandCondition.Instance, SorceryTimingCondition.Instance]);

    internal static bool Supports(CardDefinition definition, ICardAbility ability) =>
        ability is ActivatedAbility { Effects: [PlotEffect], Targets.Count: 0 } && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));

    /// <summary>The turn the card was plotted on, or null.</summary>
    internal static int? PlottedOn(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[TagPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) ? turn : null;

    /// <summary>Castable now: plotted on an earlier turn, its owner's main phase with an empty stack (as a sorcery).</summary>
    internal static bool CanCast(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone == ZoneId.Of(ZoneKind.Exile, player) && card.Owner == player && PlottedOn(card) is { } turn && turn < state.TurnNumber
        && state.IsActivePlayer(player) && state.Stack.Count == 0 && state.PhaseContext is null
        && state.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain);

    internal static void Forget(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
}

internal sealed class PlotEffect : EffectComponent
{
    public override string Id => "plot";
    public override string Describe() => "exile this card from your hand; it becomes plotted";

    public override void Resolve(EffectContext context)
    {
        var id = context.Resolution.Source;
        if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Hand } card || card.Owner != context.Controller) return;
        context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        var exiled = context.State.Cards.Get(id);
        exiled.Tags.Add(Plot.TagPrefix + context.State.TurnNumber.ToString(CultureInfo.InvariantCulture));
        context.Log($"{MagicCardNames.Name(context, exiled)} is plotted.");
    }
}

public sealed partial class MagicRules
{
    // Casts of plotted cards: one offer per target combination, without paying the mana cost.
    private IEnumerable<LegalAction> GetPlotActions(MatchState state, PlayerId player)
    {
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player)).Where(card => Plot.CanCast(state, card, player)).ToArray())
        {
            var def = state.Cards.GetDefinition(card.Id);
            if (RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, card.Id))
            {
                var cast = new PlayCardAction { Player = player, Card = card.Id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [Plot.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast plotted {def.Name}", def.Name);
            }
        }
    }

    // A plotted card that leaves exile is a new object and is no longer plotted.
    private static void TrackPlotted(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (to.Kind != ZoneKind.Exile && state.Cards.TryGet(id) is { } card && Plot.PlottedOn(card) is not null) Plot.Forget(card);
    }
}
