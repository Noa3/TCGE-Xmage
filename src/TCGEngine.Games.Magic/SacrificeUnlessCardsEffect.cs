// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "sacrifice it unless you discard a creature card / return an untapped Forest you control to its owner's hand / sacrifice
/// two Mountains / tap an untapped artifact you control" (the Mirage and Ice Age drawback creatures): on resolution its
/// controller pays the non-mana cost with cards they choose or sacrifices the source. "discard a card at random" pays with a
/// random discard (CR 701.9b).
/// </summary>
internal sealed partial class SacrificeUnlessCardsEffect(SelectedCardsCost cost, bool atRandom) : ResolutionChoiceEffect
{
    internal SelectedCardsCost Cost { get; } = cost;
    internal bool AtRandom { get; } = atRandom;

    public override string Id => $"sacrifice-unless-cards:{Cost.Mode}:{Cost.Tap}:{Cost.Filter}:{Cost.Count}:{Cost.Another}:{Cost.Untapped}:{AtRandom}";
    public override string Describe() => $"sacrifice this permanent unless you {(AtRandom ? "discard a card at random" : Cost.Describe())}";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"{(AtRandom ? "Discard a card at random" : char.ToUpperInvariant(Cost.Describe()[0]) + Cost.Describe()[1..])}, or sacrifice this permanent.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = new List<DecisionOption>();
        if (AtRandom)
        {
            if (state.Zone(ZoneId.Of(ZoneKind.Hand, controller)).Order.Count > 0) options.Add(new DecisionOption("pay", "Discard a card at random"));
        }
        else
            foreach (var chosen in Cost.Choices(state, controller, source))
                options.Add(new DecisionOption("pay:" + string.Join(',', chosen.Select(id => id.Value)),
                    Cost.Describe() + ": " + string.Join(", ", chosen.Select(id => state.Cards.GetDefinition(id).Name)), chosen[0]));
        options.Add(new DecisionOption("sacrifice", "Sacrifice this permanent", source));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("pay:", StringComparison.Ordinal)) return;
        var chosen = option["pay:".Length..].Split(',').Select(value => new CardInstanceId(long.Parse(value, System.Globalization.CultureInfo.InvariantCulture))).ToArray();
        switch (Cost.Mode)
        {
            case SelectedCardsMode.Discard: runtime.DiscardCardsTogether(chosen); break;
            case SelectedCardsMode.Sacrifice: Sacrifices.Together(runtime, chosen); break;
            default: Cost.Pay(state, chosen, runtime); break;
        }
    }

    /// <summary>
    /// The cards a chosen payment moves, as <see cref="Apply"/> pays it (Oathbreaker 906.10's held question): discarded or
    /// sacrificed to the graveyard, returned to the hand, exiled from the graveyard; a tap moves nothing.
    /// </summary>
    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("pay:", StringComparison.Ordinal)) return [];
        ZoneKind? to = Cost.Mode switch
        {
            SelectedCardsMode.Discard or SelectedCardsMode.Sacrifice => ZoneKind.Graveyard,
            SelectedCardsMode.Return => ZoneKind.Hand,
            _ => Cost.Tap ? null : ZoneKind.Exile,
        };
        return to is { } zone
            ? option["pay:".Length..].Split(',').Select(value => (new CardInstanceId(long.Parse(value, System.Globalization.CultureInfo.InvariantCulture)), zone)).ToArray()
            : [];
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => selected switch
    {
        ["pay"] => [new DiscardAtRandomEffect(1, null)],
        ["sacrifice"] => [new SacrificeSourceEffect()],
        _ => [],
    };

    [GeneratedRegex(@"\Asacrifice (?<who>.+?) unless you (?<cost>(?:discard|return|sacrifice|tap) .+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static SacrificeUnlessCardsEffect? Read(string text, Func<string, bool> isSelf)
    {
        if (Sentence().Match(text.Trim()) is not { Success: true } match || !isSelf(match.Groups["who"].Value)) return null;
        var cost = match.Groups["cost"].Value;
        if (cost == "discard a card at random") return new SacrificeUnlessCardsEffect(new SelectedCardsCost(false, "card", 1) { Mode = SelectedCardsMode.Discard }, true);
        return OracleInterpreter.ReadUnlessCardCost(char.ToUpperInvariant(cost[0]) + cost[1..]) is { } selected
            ? new SacrificeUnlessCardsEffect(selected, false) : null;
    }
}
