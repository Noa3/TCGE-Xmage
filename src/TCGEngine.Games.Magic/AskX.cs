// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A spell with {X} in its cost is offered once per target, before any mana is in the pool, and X is asked afterwards
/// (CR 601.2b: the value of X is announced as the spell is cast, then the total cost is paid, CR 601.2f-h).
/// </summary>
/// <remarks>
/// <para>Before, an X spell was offered only for X values the pool already held, one offer per X: with untapped lands and
/// an empty pool it was not offered at all, so a player had to tap every land by hand first and then pick one of up to 63
/// buttons. Now the X card carries one offer per target combination with the choice <see cref="Mode"/> as long as its
/// fixed part (X = 0) can be paid from the pool and the player's untapped mana sources. Submitting it opens one question:
/// the largest payable X, with steps down and up, X = 0, the largest X and a refusal. Confirming casts the spell exactly as
/// an offer for that X always did, and its ordinary payment question carries <see cref="DecisionOptions.AutoPay"/>, which
/// taps the player's sources and pays. Refusing either question leaves the card in hand and every land untapped.</para>
/// <para>The announced cast and the current X travel in the question's ability id, and the payment question is the
/// ordinary one with one more option, so snapshots, saves, replays and the wire carry both with nothing new. The offers
/// for an explicit X are listed as before whenever the pool holds the mana; such actions are judged and run as before.</para>
/// </remarks>
internal static class AskX
{
    internal const string Mode = "magic.ask-x";
    internal const string QuestionPrefix = "magic.ask-x:";
    internal const string Cast = "magic.x.cast";
    internal const string Down = "magic.x.down";
    internal const string Up = "magic.x.up";
    internal const string Zero = "magic.x.zero";
    internal const string Largest = "magic.x.largest";

    /// <summary>The most X a question offers; the per-X offers were capped at 62 the same way.</summary>
    internal const int Ceiling = 62;

    internal static bool IsAsked(PlayCardAction action) =>
        action.ChosenModes.Contains(Mode) && action.ChosenCostCards.Count == 0;

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(QuestionPrefix, StringComparison.Ordinal) == true;

    internal sealed record Announced(long Player, long Card, long[] Targets, long[] Stack, long[] Players, string[] Modes, int X, int Max);

    internal static string Encode(PlayCardAction action, int x, int max) => QuestionPrefix + JsonSerializer.Serialize(new Announced(
        action.Player.Value, action.Card.Value, action.Targets.Select(id => id.Value).ToArray(),
        action.StackTargets.Select(id => id.Value).ToArray(), action.PlayerTargets.Select(id => (long)id.Value).ToArray(),
        action.ChosenModes.Where(mode => mode != Mode).ToArray(), x, max));

    internal static Announced? Decode(DecisionRequest request)
    {
        if (!IsQuestion(request)) return null;
        try { return JsonSerializer.Deserialize<Announced>(request.AbilityId![QuestionPrefix.Length..]); }
        catch (JsonException) { return null; }
    }

    /// <summary>The cast for one X, exactly as an offer for that X names it.</summary>
    internal static PlayCardAction CastFor(Announced announced, int x) => new()
    {
        Player = new PlayerId((int)announced.Player), Card = new CardInstanceId(announced.Card),
        Targets = announced.Targets.Select(id => new CardInstanceId(id)).ToArray(),
        StackTargets = announced.Stack.Select(id => new StackItemId(id)).ToArray(),
        PlayerTargets = announced.Players.Select(id => new PlayerId((int)id)).ToArray(),
        ChosenModes = [XValue.Choice(x), .. announced.Modes],
    };

    internal static PlayCardAction CastFor(PlayCardAction asked, int x) =>
        asked with { ChosenModes = [XValue.Choice(x), .. asked.ChosenModes.Where(mode => mode != Mode)] };
}

public sealed partial class MagicRules
{

    /// <summary>Set while a cast confirmed in the X question is put on the stack: its payment question may tap sources.</summary>
    private bool _xFundedFromSources;

    /// <summary>One untapped mana source of the payer: a tap-only mana ability with a fixed production.</summary>
    private sealed record ManaSource(CardInstanceId Card, ActivateAbilityAction Action, IReadOnlyDictionary<string, int> Gain);

    /// <summary>Every tap-only mana ability of the player's untapped permanents, each choice of colour on its own.</summary>
    private List<ManaSource> UntappedManaSources(MatchState state, PlayerId player)
    {
        var sources = new List<ManaSource>();
        foreach (var card in state.Battlefields.Where(permanent => permanent.Controller == player && !permanent.IsFaceDown
                     && !permanent.IsTapped).OrderBy(permanent => permanent.Id.Value).ToArray())
        {
            if (HasCurrentType(state, card.Id, MagicCardTypes.Creature) && card.HasSummoningSickness && !HasHaste(state, card)) continue;
            foreach (var ability in GetCurrentActivatedAbilities(state, card))
            {
                if (!ability.IsManaAbility || ability.Targets.Count != 0) continue;
                var action = new ActivateAbilityAction { Player = player, Card = card.Id, AbilityId = ability.Id };
                IEnumerable<ActivateAbilityAction> choices;
                try { choices = DualManaChoices.Expand(state, ability, action, other => ((IGameRules)this).OpponentsOf(state, other)).ToArray(); }
                catch (InvalidOperationException) { continue; }
                foreach (var choice in choices)
                    if (FixedResourceGain(state, ability, choice) is { Count: > 0 } gain && gain.All(pair => pair.Value > 0))
                        sources.Add(new(card.Id, choice, gain));
            }
        }
        return sources;
    }

    /// <summary>Runs <paramref name="check"/> as though the pool also held <paramref name="gains"/>, and restores the pool.</summary>
    private static bool WithHypotheticalMana(MatchState state, PlayerId player, IEnumerable<IReadOnlyDictionary<string, int>> gains, Func<bool> check)
    {
        var seat = state.Player(player);
        var saved = seat.Resources;
        var pool = new ResourcePool(saved.Amounts.Select(pair => (pair.Key, pair.Value)).ToArray());
        foreach (var gain in gains)
            foreach (var (key, amount) in gain)
            {
                if ((long)pool[key] + amount > int.MaxValue) return false;
                pool.Add(key, amount);
            }
        seat.Resources = pool;
        try { return check(); }
        finally { seat.Resources = saved; }
    }

    /// <summary>
    /// The sources to tap, one choice per permanent, so that <paramref name="paid"/> holds; empty when the pool already pays,
    /// null when even every source together does not.
    /// </summary>
    /// <remarks>Colours first, from the sources that make the fewest colours, then generic mana; a plan the cheap pass misses is
    /// found by tapping everything and leaving out, one by one, what the cost does not need.</remarks>
    private List<ManaSource>? PlanManaSources(MatchState state, PlayerId player, MagicMana.ManaCost cost,
        IReadOnlyList<MagicColors>? spendOnly, Func<bool> paid, bool prune = true)
    {
        if (paid()) return [];
        var sources = UntappedManaSources(state, player);
        if (sources.Count == 0) return null;
        var byCard = sources.GroupBy(source => source.Card).Select(group => group.ToList()).ToList();
        int Colours(List<ManaSource> options) => options.SelectMany(option => option.Gain.Keys).Distinct().Count();
        bool Holds(IEnumerable<ManaSource> plan) => WithHypotheticalMana(state, player, plan.Select(source => source.Gain), paid);

        // The cheap pass: one source per coloured symbol the pool lacks, then the largest producers for the rest.
        var pool = state.Player(player).Resources;
        var need = cost.Colors.GroupBy(colour => colour.ResourceKey()).ToDictionary(group => group.Key, group => group.Count());
        foreach (var key in need.Keys.ToArray()) need[key] = Math.Max(0, need[key] - pool[key]);
        var plan = new List<ManaSource>();
        var free = byCard.OrderBy(Colours).ThenBy(options => options[0].Card.Value).ToList();
        foreach (var (key, count) in need.OrderBy(pair => free.Count(options => options.Any(option => option.Gain.ContainsKey(pair.Key)))))
            for (var left = count; left > 0;)
            {
                var options = free.FirstOrDefault(candidate => candidate.Any(option => option.Gain.ContainsKey(key)));
                if (options is null) break;
                var option = options.Where(candidate => candidate.Gain.ContainsKey(key)).MaxBy(candidate => candidate.Gain[key])!;
                plan.Add(option);
                free.Remove(options);
                left -= option.Gain[key];
            }
        long have = MagicMana.Total(state, player) + plan.Sum(source => (long)source.Gain.Values.Sum());
        var spendKeys = spendOnly?.Select(colour => colour.ResourceKey()).ToHashSet();
        foreach (var options in free.OrderByDescending(candidate => spendKeys is not null && candidate.Any(option => option.Gain.Keys.Any(spendKeys.Contains)))
                     .ThenBy(Colours).ToArray())
        {
            if (have >= cost.TotalRequired) break;
            var option = spendKeys is not null && options.FirstOrDefault(candidate => candidate.Gain.Keys.Any(spendKeys.Contains)) is { } spend
                ? spend : options.MaxBy(candidate => candidate.Gain.Values.Sum())!;
            plan.Add(option);
            free.Remove(options);
            have += option.Gain.Values.Sum();
        }
        if (Holds(plan)) return plan;

        // The fallback: every source, then leave out what is not needed.
        plan = byCard.Select(options => options.MaxBy(option => option.Gain.Values.Sum())!).ToList();
        if (!Holds(plan))
        {
            // A source that can make several colours may be needed for another one than its largest.
            plan = byCard.Select(options => options.FirstOrDefault(option => need.Keys.Any(option.Gain.ContainsKey)) ?? options[0]).ToList();
            if (!Holds(plan)) return null;
        }
        if (!prune) return plan;
        foreach (var source in plan.OrderByDescending(source => Colours(byCard.First(options => options[0].Card == source.Card))).ToArray())
            if (Holds(plan.Where(other => !ReferenceEquals(other, source)))) plan.Remove(source);
        return plan;
    }

    /// <summary>The sources that let this cast (with its X) be cast, or null when it cannot be, even with every source tapped.</summary>
    private List<ManaSource>? PlanXCast(MatchState state, PlayCardAction cast, bool prune = false)
    {
        var card = state.Cards.Get(cast.Card);
        var definition = state.Cards.GetDefinition(cast.Card);
        if (SpellCostFor(state, card, definition, cast.Player, cast.ChosenModes, out var cost, cast.Targets, cast.PlayerTargets.Count,
                cast.StackTargets) is not null)
            return null;
        return PlanManaSources(state, cast.Player, cost, SpendOnlyX.ColorsOf(definition), () => Validate(state, cast).Accepted, prune);
    }

    /// <summary>The asked-X offer of one target combination, or null when even X = 0 cannot be paid from pool and sources.</summary>
    private LegalAction? AskedXOffer(MatchState state, PlayCardAction zeroCast, CardDefinition definition)
    {
        if (PlanXCast(state, zeroCast) is null) return null;
        var asked = zeroCast with { ChosenModes = [AskX.Mode, .. zeroCast.ChosenModes.Where(mode => !mode.StartsWith("x:", StringComparison.Ordinal))] };
        return new LegalAction(asked, FormattableString.Invariant($"{definition.Name} (choose X)"), definition.Name);
    }

    /// <summary>The announced cast: legal when its X = 0 cast is, with the pool and every untapped source together.</summary>
    private ActionResult ValidateAskedX(MatchState state, PlayCardAction action)
    {
        if (!RequiresX(state.Cards.GetDefinition(action.Card)) || action.ChosenModes.Any(mode => mode.StartsWith("x:", StringComparison.Ordinal)))
            return ActionResult.Rejected("This spell does not ask for X afterwards.");
        var zero = AskX.CastFor(action, 0);
        if (PlanXCast(state, zero) is not null) return ActionResult.AcceptedResult;
        var plain = Validate(state, zero);
        return plain.Accepted ? ActionResult.AcceptedResult : plain;
    }

    /// <summary>The largest X this cast can be paid for now, at most <see cref="AskX.Ceiling"/>; -1 when not even X = 0.</summary>
    private int LargestPayableX(MatchState state, PlayCardAction asked)
    {
        var definition = state.Cards.GetDefinition(asked.Card);
        var printed = _pool.GetManaCost(definition);
        var symbols = Math.Max(1, VariableEntryCreatureRecipe.XSymbols(definition));
        long capacity = MagicMana.Total(state, asked.Player) + ChannelCastManaCapacity(state, asked.Player)
            + UntappedManaSources(state, asked.Player).GroupBy(source => source.Card).Sum(group => (long)group.Max(source => source.Gain.Values.Sum()));
        var upper = (int)Math.Clamp((capacity - printed.Colors.Count - printed.Value
            - SpellGenericAdjustment(state, state.Cards.Get(asked.Card), definition, asked.Player)) / symbols, 0, AskX.Ceiling);
        for (var x = upper; x >= 0; x--)
            if (PlanXCast(state, AskX.CastFor(asked, x)) is not null) return x;
        return -1;
    }

    private void AskForX(MatchState state, PlayCardAction asked, IEffectRuntime runtime)
    {
        var max = LargestPayableX(state, asked);
        if (max < 0) throw new InvalidOperationException("The announced X spell can no longer be paid for.");
        CreateXQuestion(state, asked, max, max, runtime);
    }

    private void CreateXQuestion(MatchState state, PlayCardAction asked, int x, int max, IEffectRuntime runtime)
    {
        var name = state.Cards.GetDefinition(asked.Card).Name;
        var options = new[]
        {
            new DecisionOption(AskX.Cast, FormattableString.Invariant($"Cast with X = {x}")),
            new DecisionOption(AskX.Down, "Lower X by one", Enabled: x > 0),
            new DecisionOption(AskX.Up, "Raise X by one", Enabled: x < max),
            new DecisionOption(AskX.Zero, "Set X to zero", Enabled: x != 0),
            new DecisionOption(AskX.Largest, FormattableString.Invariant($"Largest X ({max})"), Enabled: x != max),
            new DecisionOption(DecisionOptions.Decline, "Do not cast it"),
        };
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), asked.Player, DecisionKind.ChooseOne,
            FormattableString.Invariant($"Choose X for {name}: X = {x}, at most {max}."), options, 1, 1, AskX.Encode(asked, x, max)));
    }

    private string? AskXAnswerError(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        if (AskX.Decode(request) is not { } announced || state.Cards.TryGet(new CardInstanceId(announced.Card)) is not { } card
            || card.Zone != ZoneId.Of(ZoneKind.Hand, new PlayerId((int)announced.Player)) && !CanCastFromCommandZone(state, card, new PlayerId((int)announced.Player)))
            return "This spell can no longer be cast.";
        if (answer.SelectedOptionIds is not [var chosen]) return "Choose one option.";
        if (request.Options.FirstOrDefault(option => option.Id == chosen) is not { Enabled: true }) return "Choose among the offered options.";
        return null;
    }

    private DecisionValidation ApplyAskXAnswer(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var announced = AskX.Decode(request)!; // Bound and validated before execution.
        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        var asked = AskX.CastFor(announced, 0) with { ChosenModes = [AskX.Mode, .. announced.Modes] };
        switch (answer.SelectedOptionIds[0])
        {
            case AskX.Down: CreateXQuestion(state, asked, announced.X - 1, announced.Max, runtime); break;
            case AskX.Up: CreateXQuestion(state, asked, announced.X + 1, announced.Max, runtime); break;
            case AskX.Zero: CreateXQuestion(state, asked, 0, announced.Max, runtime); break;
            case AskX.Largest: CreateXQuestion(state, asked, announced.Max, announced.Max, runtime); break;
            case AskX.Cast when PlanXCast(state, AskX.CastFor(announced, announced.X)) is null:
                // The table changed under the question (it cannot while it is open, but a restored save may differ): ask again.
                var max = LargestPayableX(state, asked);
                if (max >= 0) CreateXQuestion(state, asked, Math.Min(announced.X, max), max, runtime);
                break;
            case AskX.Cast:
                _xFundedFromSources = true;
                try { CastCard(state, AskX.CastFor(announced, announced.X), runtime); }
                finally { _xFundedFromSources = false; }
                break;
            default:
                runtime.Log($"{request.Player} does not cast {state.Cards.GetDefinition(new CardInstanceId(announced.Card)).Name}.");
                break;
        }
        return DecisionValidation.Ok;
    }

    /// <summary>The sources the automatic payment of an unpaid spell taps, or null when they cannot pay it.</summary>
    private List<ManaSource>? AutoPaySources(MatchState state, UnpaidSpellCost spell)
    {
        var definition = state.Cards.GetDefinition(spell.Card);
        return PlanManaSources(state, spell.Payer, spell.Cost, SpendOnlyX.ColorsOf(definition), () =>
        {
            using var restricted = MagicMana.ForSpellCost(definition, spell.Cost);
            return MagicMana.HasPayment(state, spell.Payer, spell.Cost);
        });
    }

    /// <summary>Taps the planned sources and names the pool payment they make; null when the sources cannot pay.</summary>
    private string? TapForAutoPay(MatchState state, UnpaidSpellCost spell, IEffectRuntime runtime)
    {
        if (AutoPaySources(state, spell) is not { } plan) return null;
        foreach (var source in plan) ActivateAbility(state, source.Action, runtime);
        using var restricted = MagicMana.ForSpellCost(state.Cards.GetDefinition(spell.Card), spell.Cost);
        return MagicMana.PaymentOptions(state, spell.Payer, spell.Cost, 1) is [var payment, ..] ? MagicPayment.PaymentId(payment) : null;
    }

    private static bool OffersAutoPay(DecisionRequest request) => request.Options.Any(option => option.Id == DecisionOptions.AutoPay);
}
