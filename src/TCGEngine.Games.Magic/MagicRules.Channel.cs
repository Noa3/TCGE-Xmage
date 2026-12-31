// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public const string ChannelPayment = "magic.channel.pay-life";
    private const string ChannelGrantPrefix = "magic.channel.grant:";
    private readonly Dictionary<PlayerId, ChannelGrant> _channelGrants = new();
    private sealed record ChannelGrant(int Turn, CardInstanceId Source, AbilityInstanceId Resolution, StackItemId Copy = default);

    private void RecordChannelGrant(MatchState state, StackEntry entry, CardDefinition definition)
    {
        if (ChannelRecipe.IsProgram(entry.Resolution.Ability) && ChannelRecipe.HasBoundProgram(_pool, definition)
            && state.Player(entry.Controller).Resources[ChannelPermissionEffect.TurnKey] == state.TurnNumber)
            _channelGrants[entry.Controller] = new(state.TurnNumber, entry.SourceCard, entry.Resolution.Id);
    }

    private bool HasCurrentChannelGrant(MatchState state, PlayerId player) =>
        _channelGrants.TryGetValue(player, out var grant) && grant.Turn == state.TurnNumber
        && state.Player(player).Resources[ChannelPermissionEffect.TurnKey] == grant.Turn;

    private void RecordCopiedChannelGrant(MatchState state, StackEntry entry)
    {
        if (state.Player(entry.Controller).Resources[ChannelPermissionEffect.TurnKey] == state.TurnNumber)
            _channelGrants[entry.Controller] = new(state.TurnNumber, CardInstanceId.None, entry.Resolution.Id, entry.Id);
    }

    private int ChannelCastManaCapacity(MatchState state, PlayerId player)
    {
        if (!HasCurrentChannelGrant(state, player) || AbilityPhaseError(state) is not null) return 0;
        var life = Math.Max(0, ScoreSystem.ScoreOf(state, player));
        var room = (long)int.MaxValue - state.Player(player).Resources[MagicColors.Colorless.ResourceKey()];
        return (int)Math.Clamp(room, 0, life);
    }

    private string? SpellManaError(MatchState state, PlayerId payer, MagicMana.ManaCost cost, bool allowChannel = true) =>
        MagicMana.CanPayWithColorlessCapacity(state, payer, cost, allowChannel ? ChannelCastManaCapacity(state, payer) : 0);

    private LegalAction DescribeDeferredCastCost(MatchState state, LegalAction offer)
    {
        if (offer.Action is not PlayCardAction play) return offer;
        var card = state.Cards.Get(play.Card);
        var original = state.Cards.GetDefinition(play.Card);
        if (!BindSplitCast(original, play.ChosenModes, out var spell, out _).Accepted || IsLand(spell)
            || SpellCostFor(state, card, spell, play.Player, play.ChosenModes, out var cost) is not null
            || MagicMana.CanPay(state, play.Player, cost) is null) return offer;

        return offer with { DeferredManaCost = DescribeFundingCost(cost) };
    }

    private ActionResult ValidateChannelPayment(MatchState state, TakeSpecialAction action)
    {
        var player = state.Player(action.Player);
        if (action.PermissionId != ChannelPayment || !HasCurrentChannelGrant(state, action.Player))
            return ActionResult.Rejected("This player has no active Channel permission.");
        if (state.PendingDecisions.Count == 0
            ? state.PriorityPlayer != action.Player || AbilityPhaseError(state) is not null
            : !HasManaPaymentWindow(state, action.Player))
            return ActionResult.Rejected("Channel requires priority or an open mana payment for this player.");
        if (ScoreSystem.ScoreOf(state, action.Player) < 1)
            return ActionResult.Rejected("Channel requires one life to pay.");
        if (player.Resources[MagicColors.Colorless.ResourceKey()] == int.MaxValue)
            return ActionResult.Rejected("The colorless mana pool is full.");
        return ActionResult.AcceptedResult;
    }

    private void OfferChannelPayment(MatchState state, PlayerId player, List<LegalAction> actions)
    {
        if (!_channelGrants.ContainsKey(player)) return;
        var action = new TakeSpecialAction { Player = player, PermissionId = ChannelPayment };
        if (Validate(state, action).Accepted)
            actions.Add(new LegalAction(action, "Channel: Pay 1 life to add {C}"));
    }

    private static void PayChannelLife(MatchState state, PlayerId payer, IEffectRuntime runtime)
    {
        // CR 116.2c / 119.4: pay exactly one life; this is neither damage nor a stack ability.
        runtime.LoseLife(payer, 1);
        MagicMana.Add(state, payer, MagicColors.Colorless, 1, runtime);
        if (state.PendingDecisions.Count == 0)
        {
            state.PriorityPassedTwice = false;
            state.PriorityChainStart = state.PriorityPlayer;
        }
    }

    private void ExpireChannelGrants(MatchState state, IEffectRuntime runtime)
    {
        _channelGrants.Clear();
        ChannelPermissionEffect.Expire(state, runtime);
    }

    private void RemoveChannelGrant(MatchState state, PlayerId player, IEffectRuntime runtime)
    {
        _channelGrants.Remove(player);
        ChannelPermissionEffect.SetTurn(state.Player(player), 0, runtime);
    }

    private static string ChannelGrantKey(int player) => FormattableString.Invariant($"{ChannelGrantPrefix}{player}:");

    private void CaptureChannelGrants(Dictionary<string, long> counters)
    {
        foreach (var (player, grant) in _channelGrants.OrderBy(pair => pair.Key.Value))
        {
            var key = ChannelGrantKey(player.Value);
            counters[key + "turn"] = grant.Turn;
            counters[key + "source"] = grant.Source.Value;
            counters[key + "resolution"] = grant.Resolution.Value;
            if (grant.Copy != StackItemId.None) counters[key + "copy"] = grant.Copy.Value;
        }
    }

    private void RestoreChannelGrants(IReadOnlyDictionary<string, long> counters)
    {
        _channelGrants.Clear();
        foreach (var (key, turn) in counters)
        {
            if (!key.StartsWith(ChannelGrantPrefix, StringComparison.Ordinal) || !key.EndsWith(":turn", StringComparison.Ordinal))
                continue;
            // Snapshot preflight has already checked canonical keys and the bounded values.
            var player = int.Parse(key.AsSpan(ChannelGrantPrefix.Length, key.Length - ChannelGrantPrefix.Length - ":turn".Length),
                System.Globalization.CultureInfo.InvariantCulture);
            var prefix = ChannelGrantKey(player);
            _channelGrants[new PlayerId(player)] = new((int)turn, new(counters[prefix + "source"]),
                new(counters[prefix + "resolution"]), new(counters.GetValueOrDefault(prefix + "copy")));
        }
    }

    private bool TryValidateChannelGrants(MatchSnapshot.SnapshotState state, out string? error)
    {
        var counters = state.ModuleCounters;
        var remaining = counters.Keys.Count(key => key.StartsWith(ChannelGrantPrefix, StringComparison.Ordinal));
        var resolutions = new HashSet<long>();
        var copies = new HashSet<long>();
        error = "The Magic snapshot contains an invalid Channel permission binding.";
        foreach (var player in state.Players)
        {
            var key = ChannelGrantKey(player.Id);
            // A legacy marker without a rules-side resolution receipt may be restored but cannot
            // authorize a payment. This is structural consistency, not a signature on the save.
            if (!counters.TryGetValue(key + "turn", out var turn)) continue;
            if (player.HasLost || turn <= 0 || turn != state.TurnNumber
                || player.Resources.GetValueOrDefault(ChannelPermissionEffect.TurnKey) != turn
                || !counters.TryGetValue(key + "source", out var source)
                || !counters.TryGetValue(key + "resolution", out var resolution) || resolution <= 0
                || resolution >= counters.GetValueOrDefault(AbilityCounter) || !resolutions.Add(resolution)
                || state.Stack.Any(entry => entry.Ability == resolution))
                return false;
            remaining -= 3;
            if (counters.TryGetValue(key + "copy", out var copy))
            {
                if (source != 0 || copy <= 0 || copy >= counters.GetValueOrDefault(StackCounter)
                    || !copies.Add(copy) || state.Stack.Any(entry => entry.Id == copy) || ChannelCopyProgram() is null)
                    return false;
                remaining--;
            }
            else if (source <= 0 || state.Cards.FirstOrDefault(card => card.Id == source) is not { } bound
                || _pool.Find(bound.DefinitionId) is not { } definition || !ChannelRecipe.HasBoundProgram(_pool, definition))
                return false;
        }
        if (remaining != 0) return false;
        error = null;
        return true;
    }
}
