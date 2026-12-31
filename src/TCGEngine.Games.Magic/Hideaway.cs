// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Hideaway (CR 702.74): when the permanent enters, look at the top N cards of your library
/// (four unless the line prints a number), exile one face down linked to this permanent, and put
/// the rest on the bottom in a random order. The payoff activations ("you may play the exiled card
/// without paying its mana cost if ...") are read by OracleInterpreter.ReadLandAbility.
/// </summary>
internal static partial class Hideaway
{
    internal const string LinkedPrefix = "magic.hideaway:";
    internal const string OfferPrefix = "magic.hideaway.offer:";

    [GeneratedRegex(@"\AHideaway(?: (?<n>\d+))?(?:\s|\(|$)", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordLine();

    internal static bool IsLine(string line) => KeywordLine().IsMatch(line.Trim());

    /// <summary>Hideaway lands enter tapped (the keyword's own definition, CR 702.74a).</summary>
    internal static bool EntersTapped(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(line));

    internal static TriggeredAbility? ReadTrigger(XmageCard card, string line, int index)
    {
        if (KeywordLine().Match(line.Trim()) is not { Success: true } match) return null;
        var count = match.Groups["n"].Success ? int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture) : 4;
        if (count <= 0) return null;
        return new TriggeredAbility($"{card.Id}:hideaway", "Hideaway", TriggerType.OnEnterBattlefield,
            [], [], [new HideawayExileEffect(count)], line.Trim(), [], needsOnBattlefield: true, step: "");
    }

    internal static string LinkedTag(CardInstanceId source) =>
        string.Create(CultureInfo.InvariantCulture, $"{LinkedPrefix}{source.Value}");

    /// <summary>The face-down card this permanent exiled, while it is still in exile.</summary>
    internal static CardInstance? LinkedCard(MatchState state, CardInstanceId source) =>
        state.Cards.All().FirstOrDefault(card => card.Zone.Kind == ZoneKind.Exile
            && card.Tags.Contains(LinkedTag(source)));

    internal static bool IsOffered(CardInstance card) =>
        card.Tags.Any(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));

    internal static void Unoffer(CardInstance card) =>
        card.Tags.RemoveWhere(tag => tag.StartsWith(OfferPrefix, StringComparison.Ordinal));
}

/// <summary>"Look at the top N cards of your library, exile one face down, then put the rest on the
/// bottom of your library in a random order." (CR 702.74): choose the card to exile on resolution.</summary>
internal sealed class HideawayExileEffect(int count) : ResolutionChoiceEffect
{
    private CardInstanceId? _source;

    internal int Count { get; } = count;
    public override string Id => $"hideaway-exile:{Count}";
    public override string Describe() => $"look at the top {Count} cards of your library, exile one face down, then put the rest on the bottom of your library in a random order";
    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Hideaway: exile one of the top {Count} cards of your library face down.";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;
    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        _source = source;
        return state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count)
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)).ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var top = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();
        if (selected is not [var chosen] || !long.TryParse(chosen.AsSpan("card:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            return;
        var exiled = new CardInstanceId(value);
        if (!top.Contains(exiled)) return;
        var sourceName = _source is { } source ? state.Cards.GetDefinition(source).Name : "Hideaway";
        runtime.MoveCard(exiled, ZoneId.Of(ZoneKind.Exile, controller));
        var card = state.Cards.Get(exiled);
        card.IsFaceDown = true;
        if (_source is { } link) card.Tags.Add(Hideaway.LinkedTag(link));
        runtime.Log($"{controller} exiles a card face down with {sourceName}.");
        var rest = top.Where(id => id != exiled).ToList();
        // The rest go to the bottom in a random order (CR 702.74a).
        for (var i = rest.Count - 1; i > 0; i--)
        {
            var j = runtime.Rng.NextUnbiasedInt(i + 1);
            (rest[i], rest[j]) = (rest[j], rest[i]);
        }
        foreach (var id in rest) runtime.PutLibraryCardOnBottom(id);
    }
}

/// <summary>"You may play the exiled card without paying its mana cost if ...": cast the linked
/// face-down card for free during this resolution (Cascade.CastOptions shapes the choices).</summary>
internal sealed class HideawayPlayEffect : ResolutionChoiceEffect
{
    public override string Id => "hideaway-play";
    public override string Describe() => "you may play the exiled card without paying its mana cost";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Play the exiled card without paying its mana cost?";

    internal static bool IsOffered(CardInstance card) => Hideaway.IsOffered(card);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (Hideaway.LinkedCard(state, source) is not { } linked || linked.Owner != controller) return [];
        var definition = state.Cards.GetDefinition(linked.Id);
        var options = definition.HasType(MagicCardTypes.Land)
            ? new List<DecisionOption> { new("cast", $"Play {definition.Name}", linked.Id) }
            : Cascade.CastOptions(state, controller, linked.Id);
        options.Add(new DecisionOption(DecisionOptions.Decline, "Leave it exiled"));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

public sealed partial class MagicRules
{
    // The free cast a Hideaway payoff chose, cast during that resolution (CR 608.2g, as cascade/rebound).
    private void CastHideawayChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (Hideaway.LinkedCard(state, entry.Resolution.Source) is not { } linked || linked.Owner != request.Player) return;
        if (Cascade.TargetsOf(selected) is not var (targets, players)) return;
        var definition = state.Cards.GetDefinition(linked.Id);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = linked.Id, Targets = targets, PlayerTargets = players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        // Playing the exiled card turns it face up as it is cast/played (CR 708.2).
        linked.IsFaceDown = false;
        linked.Tags.Add(Hideaway.OfferPrefix + entry.Id.Value.ToString(CultureInfo.InvariantCulture));
        CastCard(state, play, runtime);
        state.Cards.Get(linked.Id).Tags.RemoveWhere(tag => tag.StartsWith(Hideaway.OfferPrefix, StringComparison.Ordinal));
    }
}
