// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent sacrifices a creature with the greatest power among creatures they control."
/// (Crackling Doom): opponents choose in turn order (starting after the controller), each
/// restricted to their greatest-power creatures; opponents with no creatures are skipped.
/// Progress rides in announced modes on the resolution, one question at a time.
/// </summary>
internal sealed class CracklingDoomEffect : ResolutionChoiceEffect
{
    private const string DonePrefix = "crackling-doom-done:";

    public override string Id => "crackling-doom:sacrifice-greatest-power";
    public override string Describe() =>
        "each opponent sacrifices a creature with the greatest power among creatures they control";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Sacrifice a creature with the greatest power among creatures you control.";

    private static PlayerId[] OpponentsInOrder(MatchState state, PlayerId controller)
    {
        var order = state.TurnOrder.ToList();
        var start = order.IndexOf(controller);
        var rotated = start >= 0
            ? order.Skip(start + 1).Concat(order.Take(start + 1))
            : order;
        var opponents = state.OpponentsOf(controller).Select(opponent => opponent.Id).ToHashSet();
        return rotated.Where(seat => opponents.Contains(seat)
            && state.TryGetPlayer(seat, out var player) && !player.HasLost)
            .ToArray();
    }

    private static PlayerId? CurrentOpponent(MatchState state, AbilityResolution resolution)
    {
        var done = DoneOf(resolution);
        foreach (var opponent in OpponentsInOrder(state, resolution.Controller))
        {
            if (done.Contains(opponent.Value)) continue;
            if (state.Battlefields.Any(card => card.Controller == opponent
                && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))) return opponent;
        }
        return null;
    }

    private static HashSet<long> DoneOf(AbilityResolution resolution) =>
        (resolution.ChosenModes ?? [])
            .Where(mode => mode.StartsWith(DonePrefix, StringComparison.Ordinal))
            .Select(mode => long.Parse(mode[DonePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture))
            .ToHashSet();

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        CurrentOpponent(state, resolution) ?? resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (CurrentOpponent(state, resolution) is not { } opponent || opponent != chooser) return [];
        var creatures = state.Battlefields
            .Where(card => card.Controller == opponent && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .ToArray();
        if (creatures.Length == 0) return [];
        var greatest = creatures.Max(card => MagicRules.PowerOf(state, card));
        return creatures.Where(card => MagicRules.PowerOf(state, card) == greatest)
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"sacrifice:{opponent.Value}:{card.Id.Value}",
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return;
        var parts = selected[0].Split(':');
        if (parts.Length == 3 && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue))
            Sacrifices.One(runtime, new CardInstanceId(cardValue));
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        if (selected.Count == 0) return [];
        var parts = selected[0].Split(':');
        return parts.Length == 3 ? [new CracklingDoomAnnounceDoneEffect(parts[1]), this] : [];
    }
}

/// <summary>Records one opponent's completed sacrifice on the resolution (the phase marker).</summary>
internal sealed class CracklingDoomAnnounceDoneEffect(string player) : EffectComponent
{
    internal string Player { get; } = player;
    public override string Id => $"crackling-doom:announce-done:{Player}";
    public override string Describe() => "that opponent has sacrificed";

    public override void Resolve(EffectContext context) =>
        context.Resolution.AnnounceChosenMode($"crackling-doom-done:{Player}");
}
