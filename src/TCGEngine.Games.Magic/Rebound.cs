// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Rebound (CR 702.88a): "If you cast this spell from your hand, exile it as it resolves. At the beginning of your next upkeep, you may
/// cast this card from exile without paying its mana cost." A cast from the hand tags the spell (MagicRules.CompleteSpellCast); its
/// resolution exiles it with the turn it was exiled on; the owner's next upkeep binds the cast trigger from exile (a validated
/// resolution choice, cast during that resolution like Suspend's). A countered spell is not exiled.
/// </summary>
internal static partial class Rebound
{
    internal const string CastTag = "magic.rebound-cast";
    internal const string ExiledPrefix = "magic.rebound-exiled:";
    internal const string PendingTag = "magic.rebound-pending";
    internal const string OfferTag = Cascade.OfferPrefix + "rebound";

    [GeneratedRegex(@"\ARebound(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)) && definition.OracleText.Split('$').Any(IsLine);

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:rebound-cast", "Rebound: cast it", TriggerType.OnTurnStart, [], [], [new ReboundCastEffect()], text,
            [new SelfCastOnlyCondition()], needsOnBattlefield: false, step: "");

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Conditions: [SelfCastOnlyCondition], Effects: [ReboundCastEffect], Targets.Count: 0 }
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));

    internal static string Exiled(int turn) => ExiledPrefix + turn.ToString(CultureInfo.InvariantCulture);

    internal static int? ExiledTurn(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(ExiledPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[ExiledPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) ? turn : null;
}

internal sealed class ReboundCastEffect : ResolutionChoiceEffect
{
    public override string Id => "rebound-cast";
    public override string Describe() => "you may cast this card from exile without paying its mana cost";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Rebound: cast this card without paying its mana cost?";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { Zone.Kind: ZoneKind.Exile } card || card.Owner != controller || !card.Tags.Contains(Rebound.PendingTag)) return [];
        var options = Cascade.CastOptions(state, controller, source);
        options.Add(new DecisionOption("decline", "Leave it exiled", source));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

public sealed partial class MagicRules
{
    // CR 702.88a: only a spell cast from its owner's hand rebounds.
    private void RecordReboundCast(MatchState state, CardInstanceId card, ZoneId origin)
    {
        if (origin.Kind != ZoneKind.Hand || state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack } cast) return;
        var definition = state.Cards.GetDefinition(card);
        if (Rebound.Has(definition) && _pool.GetTriggeredAbilities(definition).Any(ability => Rebound.Supports(definition, ability)))
            cast.Tags.Add(Rebound.CastTag);
    }

    // The resolving spell is exiled instead of being put into its owner's graveyard.
    private bool ExileRebounding(MatchState state, CardInstance card, IEffectRuntime runtime)
    {
        if (!card.Tags.Remove(Rebound.CastTag)) return false;
        runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        if (state.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Exile } exiled) exiled.Tags.Add(Rebound.Exiled(state.TurnNumber));
        return true;
    }

    private void CollectReboundUpkeep(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.Upkeep)) return;
        // CR 805.4a: with shared team turns every active player's upkeep begins.
        foreach (var card in state.ActivePlayers.SelectMany(player => state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player)))
                     .Where(card => Rebound.ExiledTurn(card) is { } turn && turn < state.TurnNumber).OrderBy(card => card.Id.Value).ToArray())
        {
            card.Tags.RemoveWhere(tag => tag.StartsWith(Rebound.ExiledPrefix, StringComparison.Ordinal));
            var definition = state.Cards.GetDefinition(card.Id);
            foreach (var ability in _pool.GetTriggeredAbilities(definition).Where(ability => Rebound.Supports(definition, ability)).Take(1))
            {
                card.Tags.Add(Rebound.PendingTag);
                _waitingTriggers.Add(new TriggerEngine.Pending
                {
                    Id = FormattableString.Invariant($"{ability.Trigger}:{card.Id}:{_triggers.NextSequence++}"),
                    Ability = ability, Source = card.Id, Controller = card.Owner, Reason = "rebound",
                });
                runtime.Log($"{card.Owner} has a waiting trigger: {ability.Name}");
            }
        }
    }

    private void CastReboundChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (state.Cards.TryGet(entry.Resolution.Source) is not { Zone.Kind: ZoneKind.Exile } card || !card.Tags.Remove(Rebound.PendingTag)) return;
        if (Cascade.TargetsOf(selected) is not var (targets, players)) return;
        var definition = state.Cards.GetDefinition(card.Id);
        var play = new PlayCardAction
        {
            Player = request.Player, Card = card.Id, Targets = targets, PlayerTargets = players,
            ChosenModes = RequiresX(definition) ? [Cascade.FreeCastChoice, XValue.Choice(0)] : [Cascade.FreeCastChoice],
        };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        card.Tags.Add(Rebound.OfferTag);
        CastCard(state, play, runtime);
        state.Cards.Get(card.Id).Tags.Remove(Rebound.OfferTag);
    }
}
