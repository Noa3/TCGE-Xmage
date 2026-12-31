// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Magic mana is stored by type: the five colors and colorless (CR 106.1b).
/// Specific symbol requirements reserve matching mana before the generic cost is paid
/// from the remaining types (CR 107.4a-c). Generic mana is a cost, not a seventh pool.
/// </summary>
public static class MagicMana
{
    /// <summary>Colours a single mana symbol can be, in the order Magic checks them (CR 202.1b).</summary>
    public static readonly MagicColors[] ColoredSymbols =
    {
        MagicColors.White,
        MagicColors.Blue,
        MagicColors.Black,
        MagicColors.Red,
        MagicColors.Green,
    };

    // Colorless is a mana type, not a sixth card color (CR 106.1b, 107.4b/c).
    private static readonly MagicColors[] ManaTypes = [.. ColoredSymbols, MagicColors.Colorless];

    /// <summary>Empties the six mana types at step/phase boundaries (CR 106.4), not cost metadata.</summary>
    public static void EmptyAllPools(MatchState state, PlayerId player, IEffectRuntime runtime, bool endOfTurn = false)
    {
        var pools = state.Player(player).Resources;
        var retention = ManaRetention.For(state, player, endOfTurn);
        void EmptyKey(string key)
        {
            var before = pools[key];
            if (before <= 0) return;
            pools.Set(key, 0);
            runtime.Emit(new ResourceChangedEvent(player, key, before, 0));
        }
        foreach (var color in ManaTypes)
        {
            // Static retention and "until end of turn" colour retention keep every pool of that colour.
            if (retention.Retains(color))
                continue;
            EmptyKey(color.ResourceKey());
            EmptyKey(SnowKey(color));
            // Mana tagged by a "this mana doesn't empty until end of turn" effect survives
            // intermediate steps and phases, and empties when the turn ends.
            if (endOfTurn)
            {
                EmptyKey(RetainedKey(color));
                EmptyKey(RetainedSnowKey(color));
            }
        }
        // Restricted mana empties with the rest (CR 106.4), unless a retention rule covers its colour.
        foreach (var key in RestrictedKeys(pools).ToArray())
        {
            if (retention.Retains(ColorOfPoolKey(key)))
                continue;
            EmptyKey(key);
        }
        if (pools[TreasureManaKey] > 0)
            EmptyKey(TreasureManaKey);
    }

    private static MagicColors? ColorOfPoolKey(string key)
    {
        var rest = key;
        if (rest.StartsWith(RestrictedPrefix, StringComparison.Ordinal))
        {
            var separator = rest.LastIndexOf('|');
            if (separator < 0) return null;
            rest = rest[(separator + 1)..];
        }
        if (rest.StartsWith("snow:", StringComparison.Ordinal)) rest = rest["snow:".Length..];
        return MagicColorExtensions.FromResourceKey(rest);
    }

    // ---- Expend (CR 701.54): "Whenever you expend 4" - the Nth total mana a player spent this turn. ----

    private const string ExpendTurnKey = "magic.expend-turn";
    private const string ExpendSpentKey = "magic.expend-spent";
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MatchState, object> ExpendGames = new();

    // Counted only in games whose cards mention expending, so other games' snapshots carry no extra resources.
    private static void TrackExpend(MatchState state, PlayerId player, int paid, IEffectRuntime runtime)
    {
        if (paid <= 0) return;
        var watched = (bool)ExpendGames.GetValue(state, game => game.Cards.All()
            .Any(card => game.Cards.GetDefinition(card.Id).OracleText.Contains("you expend ", StringComparison.Ordinal)));
        if (!watched) return;
        var pools = state.Player(player).Resources;
        if (pools[ExpendTurnKey] != state.TurnNumber) { pools.Set(ExpendTurnKey, state.TurnNumber); pools.Set(ExpendSpentKey, 0); }
        var before = pools[ExpendSpentKey];
        pools.Set(ExpendSpentKey, before + paid);
        for (var threshold = before + 1; threshold <= before + paid; threshold++)
            runtime.ReportPlayerAction(player, "expend " + threshold.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---- Restricted mana (CR 106.6): "Spend this mana only to cast creature spells." ----

    /// <summary>Prefix of the pools that hold restricted mana: "mana-only:&lt;restriction&gt;|&lt;mana type key&gt;".</summary>
    internal const string RestrictedPrefix = "mana-only:";

    /// <summary>Pool keys for mana that "doesn't empty as steps and phases end" until end of turn (ManaRetention).</summary>
    internal const string RetainedPrefix = "mana-retained:";
    internal const string RetainedSnowPrefix = "mana-retained-snow:";
    internal static string RetainedKey(MagicColors color) => RetainedPrefix + color.ResourceKey();
    internal static string RetainedSnowKey(MagicColors color) => RetainedSnowPrefix + color.ResourceKey();

    [ThreadStatic] private static bool _retaining;

    /// <summary>While disposed-not, mana added goes to the retained-until-end-of-turn pools (ManaRetention).</summary>
    internal static RetainScope Retaining()
    {
        var scope = new RetainScope(_retaining);
        _retaining = true;
        return scope;
    }

    internal sealed class RetainScope : IDisposable
    {
        private readonly bool _previous;
        private bool _active = true;
        internal RetainScope(bool previous) => _previous = previous;
        public void Dispose()
        {
            if (!_active) return;
            _active = false;
            _retaining = _previous;
        }
    }

    /// <summary>
    /// Unspent mana produced by Treasures this step (Alchemist's Talent level 3 watches casts that spend it):
    /// a marker balance alongside the plain pools, decremented by every payment (treasure mana is spent
    /// first in practice, as the player would choose) and emptied with the pools. Recorded on the spell by
    /// SpentManaEntry.RecordRestrictedTakes as the "treasure" restriction.
    /// </summary>
    internal const string TreasureManaKey = "magic.treasure-mana";

    [ThreadStatic] private static string? _restricting;
    [ThreadStatic] private static Func<string, bool>? _usable;
    [ThreadStatic] private static IReadOnlyList<MagicColors>? _spendOnlyColors;
    [ThreadStatic] private static int _spendOnlyPortion = -1;

    /// <summary>While disposed-not, mana added goes to the pool of this restriction (RestrictedManaEffect).</summary>
    internal static Scope Restricting(string restriction)
    {
        var previous = (_restricting, _usable, _spendOnlyColors, _spendOnlyPortion);
        _restricting = restriction;
        return new Scope(previous);
    }

    /// <summary>While disposed-not, restricted mana that may pay for this spell counts as available and is spent first;
    /// a "Spend only ... mana on X" spell also restricts the generic part to those colours (SpendOnlyX).
    /// <paramref name="spendOnlyPortion"/> is how much of the generic part (the announced X) the
    /// restriction covers; null means the whole generic part (activations like Crimson Hellkite's {X}).</summary>
    internal static Scope ForSpell(CardDefinition spell, int? spendOnlyPortion = null)
    {
        var previous = (_restricting, _usable, _spendOnlyColors, _spendOnlyPortion);
        _usable = restriction => ManaRestriction.AllowsSpell(restriction, spell);
        _spendOnlyColors = SpendOnlyX.ColorsOf(spell);
        _spendOnlyPortion = _spendOnlyColors is null ? -1 : spendOnlyPortion ?? -1;
        return new Scope(previous);
    }

    /// <summary>ForSpell for a cost already computed: the restricted portion is the generic part
    /// beyond the printed generic (the announced X, as far as reductions left it).</summary>
    internal static Scope ForSpellCost(CardDefinition spell, ManaCost cost) =>
        ForSpell(spell, Math.Max(0, cost.Value - spell.ManaValue));

    /// <summary>While disposed-not, restricted mana that may pay for an ability of this source counts as available.</summary>
    internal static Scope ForAbility(CardDefinition source)
    {
        var previous = (_restricting, _usable, _spendOnlyColors, _spendOnlyPortion);
        _usable = restriction => ManaRestriction.AllowsAbility(restriction, source);
        _spendOnlyColors = SpendOnlyX.ColorsOf(source);
        _spendOnlyPortion = _spendOnlyColors is null ? -1 : -1;
        return new Scope(previous);
    }

    internal readonly struct Scope((string? Restricting, Func<string, bool>? Usable, IReadOnlyList<MagicColors>? SpendOnlyColors, int SpendOnlyPortion) previous) : IDisposable
    {
        private readonly bool _active = true;
        public void Dispose() { if (_active) (_restricting, _usable, _spendOnlyColors, _spendOnlyPortion) = previous; }
    }

    private static bool SpendOnlyAllows(MagicColors color) =>
        _spendOnlyColors is null || _spendOnlyColors.Contains(color);

    /// <summary>How much of a generic part of <paramref name="genericNeeded"/> the spend-only restriction covers.</summary>
    private static int SpendOnlyRequired(int genericNeeded) =>
        _spendOnlyColors is null ? 0 : _spendOnlyPortion < 0 ? genericNeeded : Math.Min(_spendOnlyPortion, genericNeeded);

    private static IEnumerable<string> RestrictedKeys(ResourcePool pools) =>
        pools.Amounts.Where(pair => pair.Value > 0 && pair.Key.StartsWith(RestrictedPrefix, StringComparison.Ordinal)).Select(pair => pair.Key);

    /// <summary>The pool key of one colour's snow mana (CR 106.4f): plain snow mana of that colour.</summary>
    internal static string SnowKey(MagicColors color) => $"snow:{color.ResourceKey()}";

    private static bool IsSnowPoolKey(string key) =>
        key.StartsWith("snow:", StringComparison.Ordinal) || key.Contains("|snow:", StringComparison.Ordinal);

    private static string RestrictionOfKey(string key)
    {
        var rest = key[RestrictedPrefix.Length..];
        var separator = rest.LastIndexOf('|');
        return separator > 0 ? rest[..separator] : rest;
    }

    // The restricted pools of this mana type the current spend may use, largest first is irrelevant: in key order.
    private static IEnumerable<string> UsableKeys(ResourcePool pools, MagicColors color)
    {
        if (_usable is not { } usable) yield break;
        var suffix = "|" + color.ResourceKey();
        var snowSuffix = "|snow:" + color.ResourceKey();
        foreach (var key in RestrictedKeys(pools).OrderBy(key => key, StringComparer.Ordinal))
            if ((key.EndsWith(suffix, StringComparison.Ordinal) || key.EndsWith(snowSuffix, StringComparison.Ordinal))
                && usable(RestrictionOfKey(key))) yield return key;
    }

    /// <summary>Snow mana of this type the current spend may use: the plain snow pool plus usable restricted snow pools.</summary>
    internal static int SnowAvailable(ResourcePool pools, MagicColors color)
    {
        var amount = (long)pools[SnowKey(color)] + pools[RetainedSnowKey(color)];
        foreach (var key in UsableKeys(pools, color))
            if (IsSnowPoolKey(key)) amount += pools[key];
        return (int)Math.Min(int.MaxValue, amount);
    }

    /// <summary>Total snow mana the current spend may use, across colours (for {S} symbols).</summary>
    internal static int SnowTotal(ResourcePool pools)
    {
        var total = ManaTypes.Sum(color => (long)SnowAvailable(pools, color));
        return (int)Math.Min(int.MaxValue, total);
    }

    // Whether enough snow mana survives the coloured symbols, which Pay spends non-snow first.
    private static bool SnowSurvivesColored(ResourcePool pools, ManaCost cost, int extraColorless)
    {
        var snowUsed = 0;
        foreach (var group in cost.Colors.GroupBy(color => color))
        {
            var nonSnow = Available(pools, group.Key) - SnowAvailable(pools, group.Key)
                + (group.Key == MagicColors.Colorless ? extraColorless : 0);
            snowUsed += Math.Max(0, group.Count() - nonSnow);
        }
        return SnowTotal(pools) - snowUsed >= cost.Snow;
    }

    /// <summary>Mana of this type the current spend may use: plain, usable restricted, and snow pools.</summary>
    private static int Available(ResourcePool pools, MagicColors color)
    {
        var amount = (long)pools[color.ResourceKey()] + pools[SnowKey(color)]
            + pools[RetainedKey(color)] + pools[RetainedSnowKey(color)];
        foreach (var key in UsableKeys(pools, color)) amount += pools[key];
        return (int)Math.Min(int.MaxValue, amount);
    }

    private static void SpendFromKey(ResourcePool pools, PlayerId player, string key, int take, IEffectRuntime runtime)
    {
        var before = pools[key];
        pools.Add(key, -take);
        runtime.Emit(new ResourceChangedEvent(player, key, before, pools[key]));
    }

    // Spends usable restricted pools first (they can pay for less), then the plain pool, and snow
    // pools last of all: a {S} symbol later in the same payment still needs its snow mana.
    private static void Take(ResourcePool pools, PlayerId player, MagicColors color, int amount, IEffectRuntime runtime)
    {
        var usable = UsableKeys(pools, color).ToArray();
        foreach (var key in usable.Where(k => !IsSnowPoolKey(k)))
        {
            if (amount <= 0) return;
            var take = Math.Min(amount, pools[key]);
            if (take > 0) { SpendFromKey(pools, player, key, take, runtime); amount -= take; }
        }
        if (amount > 0)
        {
            var retained = RetainedKey(color);
            var retainedTake = Math.Min(amount, pools[retained]);
            if (retainedTake > 0) { SpendFromKey(pools, player, retained, retainedTake, runtime); amount -= retainedTake; }
        }
        if (amount > 0)
        {
            var plain = color.ResourceKey();
            var take = Math.Min(amount, pools[plain]);
            if (take > 0) { SpendFromKey(pools, player, plain, take, runtime); amount -= take; }
        }
        foreach (var key in usable.Where(IsSnowPoolKey))
        {
            if (amount <= 0) return;
            var take = Math.Min(amount, pools[key]);
            if (take > 0) { SpendFromKey(pools, player, key, take, runtime); amount -= take; }
        }
        if (amount > 0)
        {
            var retainedSnow = RetainedSnowKey(color);
            var retainedSnowTake = Math.Min(amount, pools[retainedSnow]);
            if (retainedSnowTake > 0) { SpendFromKey(pools, player, retainedSnow, retainedSnowTake, runtime); amount -= retainedSnowTake; }
        }
        if (amount <= 0) return;
        var snow = SnowKey(color);
        var snowTake = Math.Min(amount, pools[snow]);
        if (snowTake > 0) SpendFromKey(pools, player, snow, snowTake, runtime);
    }

    // One {S} symbol: snow mana of any colour, taken from the colour whose snow pool the planned
    // generic payment needs least (so an offered allocation stays payable as offered).
    private static void TakeSnowSymbol(ResourcePool pools, PlayerId player, IEffectRuntime runtime,
        IReadOnlyList<(MagicColors Color, int Amount)> planned)
    {
        var best = MagicColors.Colorless;
        var bestSurplus = int.MinValue;
        var found = false;
        foreach (var color in ManaTypes)
        {
            var available = SnowAvailable(pools, color);
            if (available <= 0) continue;
            var surplus = available - planned.Where(part => part.Color == color).Sum(part => part.Amount);
            if (!found || surplus > bestSurplus) { best = color; bestSurplus = surplus; found = true; }
        }
        if (!found)
            throw new InvalidOperationException("The payment does not cover the {S} the cost requires.");
        var remaining = 1;
        foreach (var key in UsableKeys(pools, best).Where(IsSnowPoolKey).ToArray())
        {
            if (remaining <= 0) return;
            var take = Math.Min(remaining, pools[key]);
            if (take > 0) { SpendFromKey(pools, player, key, take, runtime); remaining -= take; }
        }
        if (remaining > 0) SpendFromKey(pools, player, SnowKey(best), remaining, runtime);
    }

    /// <summary>Adds mana of a given colour to the matching pool.</summary>
    public static void Add(MatchState state, PlayerId player, MagicColors color, int amount, IEffectRuntime runtime)
    {
        if (amount == 0)
            return;

        var key = _retaining ? RetainedKey(color)
            : _restricting is { } restriction && amount > 0 ? $"{RestrictedPrefix}{restriction}|{color.ResourceKey()}" : color.ResourceKey();
        var pools = state.Player(player).Resources;
        var before = pools[key];
        pools.Add(key, amount);
        runtime.Emit(new ResourceChangedEvent(player, key, before, pools[key]));
    }

    /// <summary>Adds snow mana of a given colour (CR 106.4f): mana produced by a snow permanent.</summary>
    public static void AddSnow(MatchState state, PlayerId player, MagicColors color, int amount, IEffectRuntime runtime)
    {
        if (amount == 0)
            return;

        var key = _retaining ? RetainedSnowKey(color)
            : _restricting is { } restriction ? $"{RestrictedPrefix}{restriction}|snow:{color.ResourceKey()}" : SnowKey(color);
        var pools = state.Player(player).Resources;
        var before = pools[key];
        pools.Add(key, amount);
        runtime.Emit(new ResourceChangedEvent(player, key, before, pools[key]));
    }

    /// <summary>Whether this source is currently a snow permanent (its mana is snow mana, CR 106.4f).</summary>
    internal static bool IsSnowSource(MatchState state, CardInstanceId source) =>
        source.IsValid && state.Cards.TryGet(source) is { IsFaceDown: false }
        && MagicRules.HasCurrentSupertype(state, source, "Snow");

    /// <summary>Records mana just produced by a Treasure toward the cast-spending marker.</summary>
    internal static void CreditTreasureMana(MatchState state, PlayerId player, int amount, IEffectRuntime runtime)
    {
        if (amount <= 0) return;
        var pools = state.Player(player).Resources;
        var before = pools[TreasureManaKey];
        pools.Add(TreasureManaKey, amount);
        runtime.Emit(new ResourceChangedEvent(player, TreasureManaKey, before, pools[TreasureManaKey]));
    }

    /// <summary>Adds mana produced by a source: snow mana when the source is a snow permanent.</summary>
    public static void AddProduced(MatchState state, PlayerId player, CardInstanceId source, MagicColors color, int amount, IEffectRuntime runtime)
    {
        if (IsSnowSource(state, source)) AddSnow(state, player, color, amount, runtime);
        else Add(state, player, color, amount, runtime);
    }

    /// <summary>
    /// Total spendable mana across all six types. Legacy counters and cost modifiers do not
    /// contribute; precise affordability checks must also reserve specific symbol requirements.
    /// </summary>
    public static long Total(MatchState state, PlayerId player)
    {
        var pools = state.Player(player).Resources;
        return ManaTypes.Sum(c => (long)Available(pools, c));
    }

    /// <summary>
    /// How much generic mana a player's spells cost less than printed (CR 607.2).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A cost modifier is a property of the player, not of the card: "Blasphemous Act costs {1} less to
    /// cast for each creature on the battlefield" is a rule about the board, and the same Act costs
    /// different amounts in two games that differ only in what is on the table.
    /// </para>
    /// <para>
    /// Only the generic part is reduced. A coloured symbol cannot be made cheaper - there is no
    /// version of the rules where a {R} becomes half a {R} - and a card that reduces its whole cost
    /// would be a card the rules module has to special-case per sentence.
    /// </para>
    /// </remarks>
    public static int GenericReduction(MatchState state, PlayerId player) =>
        state.Player(player).Resources[GenericReductionKey];

    /// <summary>The resource key the generic reduction is stored under.</summary>
    public const string GenericReductionKey = "mana:cost-reduction";

    /// <summary>Applies the player's cost reduction to a printed cost (CR 607.2).</summary>
    public static ManaCost Reduced(MatchState state, PlayerId player, ManaCost cost)
    {
        var reduction = GenericReduction(state, player);

        if (reduction <= 0)
            return cost;

        // The generic part cannot go below zero: a card that costs {0} still has to be cast for the
        // colours it prints, and a negative value would make the cost check pay the player.
        var value = Math.Max(0, cost.Value - reduction);
        return new ManaCost(value, cost.Colors, cost.Snow);
    }

    /// <summary>
    /// The printed cost of a card, as a mana value plus the coloured symbols it needs. This is
    /// the data a real card pool would parse from Oracle text; the starter set fills it in by
    /// hand because it is small and fully known.
    /// </summary>
    public readonly record struct ManaCost(int Value, IReadOnlyList<MagicColors> Colors, int Snow = 0)
    {
        // The legacy ICost/PendingPayment contract is Int32; never wrap an unsupported total.
        public int TotalRequired => checked(Value + Colors.Count + Snow);

        public string Describe()
        {
            // Printed order is the generic value first, then the coloured symbols: {1}{G}, never
            // {G}{1}. This matches how the cards are actually printed. Snow symbols ({S}, CR 107.4a)
            // follow the colours; their printed position varies and Describe normalizes it.
            var symbols = string.Concat(Colors.Select(c => $"{{{c.Letter()}}}"))
                + string.Concat(Enumerable.Repeat("{S}", Math.Max(0, Snow)));
            return Value > 0 ? $"{{{Value}}}{symbols}" : symbols;
        }
    }

    /// <summary>
    /// Checks whether a cost can be paid from the current pools (CR 107.4a-c).
    /// Returns the shortfall description, or null when the cost is payable.
    /// Colored and explicit colorless requirements reserve their matching mana first;
    /// the generic portion can use any remaining mana type, including colorless.
    /// </summary>
    public static string? CanPay(MatchState state, PlayerId player, ManaCost cost) =>
        CanPayWithColorlessCapacity(state, player, cost, 0);

    // For announcement only. Actual payment validation and options use the real pools.
    internal static string? CanPayWithColorlessCapacity(MatchState state, PlayerId player, ManaCost cost,
        int extraColorless)
    {
        if (cost.Value < 0) return "A mana cost cannot be negative.";
        var pools = state.Player(player).Resources;

        // Simulate on a copy so a failed check never mutates the real pools.
        var available = new Dictionary<MagicColors, int>();
        foreach (var color in ManaTypes)
            available[color] = Available(pools, color);
        available[MagicColors.Colorless] += extraColorless;

        foreach (var required in cost.Colors)
        {
            if (!available.TryGetValue(required, out var amount))
                return "The mana cost contains an unsupported symbol.";
            if (amount <= 0)
            {
                // Sunglasses of Urza: white mana may be spent as though it were red.
                if (required == MagicColors.Red && SunglassesStatics.HoldsFor(state, player)
                    && available.TryGetValue(MagicColors.White, out var white) && white > 0)
                {
                    available[MagicColors.White]--;
                    continue;
                }
                return $"Needs {{{required.Letter()}}} mana, but none is available.";
            }

            available[required]--;
        }

        // Snow feasibility: the coloured symbols above take non-snow mana first when they can (Pay's
        // order), so {S} sees what snow survives that preference.
        if (cost.Snow > 0 && !SnowSurvivesColored(pools, cost, extraColorless))
            return SnowTotal(pools) == 0
                ? "Needs {S} mana, but none is available."
                : "Needs {S} mana, but the pools hold insufficient snow mana.";

        // Generic mana may be paid by any colour that is left over (CR 202.3b), except the X portion
        // under a "Spend only ... mana on X" restriction, which only the named colours can cover (SpendOnlyX).
        var genericNeeded = cost.Value;
        var totalRemaining = ManaTypes.Sum(c => (long)available[c]);
        if (_spendOnlyColors is { } only)
        {
            var restrictedPortion = SpendOnlyRequired(genericNeeded);
            var restrictedRemaining = ManaTypes.Where(only.Contains).Sum(c => (long)available[c]);
            if (restrictedRemaining < restrictedPortion)
                return $"Spend only {{{string.Concat(only.Select(c => c.Letter()))}}} mana on X: need {restrictedPortion} of it, have {restrictedRemaining}.";
        }

        if (totalRemaining < genericNeeded)
        {
            return $"Not enough mana: need {(long)cost.Value + cost.Colors.Count}, have {totalRemaining + cost.Colors.Count}.";
        }

        return null;
    }

    /// <summary>
    /// Spends a cost, taking coloured mana from matching pools and the remainder as generic
    /// (CR 202.3b). Callers must check with <see cref="CanPay"/> first; the throw below is a
    /// guard against the pool and the rules disagreeing, which would corrupt the replay.
    /// </summary>
    public static void Pay(
        MatchState state,
        PlayerId player,
        ManaCost cost,
        ManaPayment payment,
        IEffectRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(payment);

        var pools = state.Player(player).Resources;

        // CR 202.3b, in this order and no other: the coloured symbols a cost REQUIRES come off
        // their own pools first, and only what is left is available for the generic part.
        //
        // The order is not cosmetic. {2}{R} with two red in the pool is payable exactly once:
        // one red is the {R}, and one red is the generic. Spending the generic first would take
        // both reds and then find no red for the {R} - a cast the player could afford, refused
        // for a bookkeeping reason. It is also why a payment names only the generic part: the
        // coloured symbols are not the player's choice, they are the cost's.
        foreach (var required in cost.Colors)
        {
            if (Available(pools, required) <= 0)
            {
                // Sunglasses of Urza: white mana may be spent as though it were red.
                if (required == MagicColors.Red && SunglassesStatics.HoldsFor(state, player)
                    && Available(pools, MagicColors.White) > 0)
                {
                    Take(pools, player, MagicColors.White, 1, runtime);
                    continue;
                }
                throw new InvalidOperationException(
                    $"The payment does not cover the {{{required.Letter()}}} the cost requires.");
            }

            Take(pools, player, required, 1, runtime);
        }

        // Snow symbols ({S}) come off snow pools of any colour, after the colours the cost requires
        // took theirs preferring non-snow mana, and before the player's generic choice.
        for (var i = 0; i < cost.Snow; i++)
            TakeSnowSymbol(pools, player, runtime, payment.Mana);

        // And now the player's choice, which is the whole of CR 202.3b: the generic part may be
        // paid by any combination of what is left. Spending the pools in a fixed order here would
        // make the choice a decoration - the order the old code used is the enum's declaration
        // order, so a player offered "spend the green" would silently get "spend the blue" and
        // the option list would be a lie.
        foreach (var (color, take) in payment.Mana)
        {
            if (take <= 0)
                continue;

            if (Available(pools, color) < take)
            {
                throw new InvalidOperationException(
                    $"The payment spends {take} {color.Letter()} but only {Available(pools, color)} is left.");
            }

            Take(pools, player, color, take, runtime);
        }

        // A spend-only restriction is checked on the whole generic part: the named colours must
        // have covered the X portion of it (SpendOnlyX).
        if (_spendOnlyColors is { } only)
        {
            var required = SpendOnlyRequired(cost.Value);
            var paidRestricted = payment.Mana
                .Where(part => only.Contains(part.Color)).Sum(part => Math.Max(0, part.Amount));
            if (paidRestricted < required)
                throw new InvalidOperationException(
                    $"Spend only {{{string.Concat(only.Select(c => c.Letter()))}}} mana on X: need {required} of the generic part in those colours, paid {paidRestricted}.");
        }

        var paid = cost.Colors.Count + cost.Snow + payment.Mana.Sum(part => Math.Max(0, part.Item2));
        TrackExpend(state, player, paid, runtime);
        // Treasure mana is spent first in practice: the marker balance falls by what this payment spent,
        // and SpentManaEntry sees the fall as "mana from a Treasure was spent" for this cast.
        var treasureSpent = Math.Min(pools[TreasureManaKey], paid);
        if (treasureSpent > 0)
        {
            var before = pools[TreasureManaKey];
            pools.Add(TreasureManaKey, -treasureSpent);
            runtime.Emit(new ResourceChangedEvent(player, TreasureManaKey, before, pools[TreasureManaKey]));
        }
    }

        /// <summary>
    /// The payment to use when the caller has none: the first option the engine offers.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>A named policy, not a silent default.</b> CR 202.3b gives the player a choice, so every
    /// real payment arrives with one. This is what a caller uses when the choice has not happened
    /// yet - a cost the module pays itself, an attack tax charged before the action was shaped -
    /// and naming it keeps the two cases distinguishable: a bug that arrives here is a bug that
    /// skipped the choice, and the name says so.
    /// </para>
    /// <para>
    /// <b>The first option is the same one the old fixed order produced, for a monocoloured
    /// pool.</b> That is the point of keeping it: every existing test that paid a cost with one
    /// colour in the pool still pays the same mana, so the change is visible only where the rules
    /// make it visible.
    /// </para>
    /// <para>
    /// <b>Throws when nothing can pay.</b> Silently paying less would resolve a spell the player
    /// could not afford, which is a worse failure than an exception.
    /// </para>
    /// </remarks>
    public static ManaPayment FirstPayment(MatchState state, PlayerId player, ManaCost cost)
    {
        var pools = state.Player(player).Resources;
        if (cost.Snow > 0) return FirstSnowPayment(pools, player, cost);
        var available = ManaTypes.Select(type => Available(pools, type)).ToArray();
        foreach (var required in cost.Colors)
        {
            var index = Array.IndexOf(ManaTypes, required);
            if (index < 0) throw CannotPay();
            if (available[index] > 0) { available[index]--; continue; }
            // Sunglasses of Urza: white mana may be spent as though it were red.
            var whiteIndex = Array.IndexOf(ManaTypes, MagicColors.White);
            if (required == MagicColors.Red && whiteIndex >= 0 && available[whiteIndex] > 0
                && SunglassesStatics.HoldsFor(state, player)) { available[whiteIndex]--; continue; }
            throw CannotPay();
        }
        var restrictedPortion = SpendOnlyRequired(cost.Value);
        var allowedAvailable = _spendOnlyColors is { } only
            ? ManaTypes.Select((type, index) => only.Contains(type) ? (long)available[index] : 0L).Sum()
            : long.MaxValue;
        if (cost.Value < 0 || available.Sum(amount => (long)amount) < cost.Value || allowedAvailable < restrictedPortion) throw CannotPay();

        // PaymentOptions searches ascending amounts in mana-type order. Its first solution
        // therefore uses the last available types first; emit the result in the original order.
        // The spend-only portion is filled from its colours first, the rest from anything left.
        var amounts = new int[ManaTypes.Length];
        var remaining = cost.Value;
        var restrictedLeft = restrictedPortion;
        for (var index = ManaTypes.Length - 1; index >= 0 && restrictedLeft > 0; index--)
        {
            if (!SpendOnlyAllows(ManaTypes[index])) continue;
            amounts[index] = Math.Min(Math.Max(0, available[index]), restrictedLeft);
            restrictedLeft -= amounts[index];
            remaining -= amounts[index];
        }
        for (var index = ManaTypes.Length - 1; index >= 0 && remaining > 0; index--)
        {
            var take = Math.Min(Math.Max(0, available[index] - amounts[index]), remaining);
            amounts[index] += take;
            remaining -= take;
        }
        // The legacy search retains zero contributions for available leading sources too.
        var payment = cost.Value == 0 ? Array.Empty<(MagicColors, int)>()
            : ManaTypes.Select((type, index) => (Type: type, Amount: amounts[index], Available: available[index]))
                .Where(part => part.Available > 0).Select(part => (part.Type, part.Amount)).ToArray();
        return new ManaPayment(payment);

        InvalidOperationException CannotPay() => new(
            $"There is no way to pay {cost.Describe()} from the pool of {player}.");
    }

    // The FirstPayment twin for costs with {S} symbols: simulate Pay's own order (coloured
    // non-snow first, then snow symbols, then the generic part) so the returned allocation is
    // payable exactly as Pay will spend it.
    private static ManaPayment FirstSnowPayment(ResourcePool pools, PlayerId player, ManaCost cost)
    {
        InvalidOperationException CannotPay() => new(
            $"There is no way to pay {cost.Describe()} from the pool of {player}.");
        if (cost.Value < 0) throw CannotPay();
        var nonSnow = ManaTypes.ToDictionary(type => type, type => Available(pools, type) - SnowAvailable(pools, type));
        var snow = ManaTypes.ToDictionary(type => type, type => SnowAvailable(pools, type));
        foreach (var required in cost.Colors)
        {
            var take = 1;
            var fromNonSnow = Math.Min(take, nonSnow[required]);
            nonSnow[required] -= fromNonSnow;
            take -= fromNonSnow;
            if (take > 0)
            {
                if (snow[required] < take) throw CannotPay();
                snow[required] -= take;
            }
        }
        if (snow.Values.Sum(amount => (long)amount) < cost.Snow) throw CannotPay();
        // Reserve the {S} symbols from the colours with the largest snow surplus.
        var snowNeeded = cost.Snow;
        foreach (var color in ManaTypes.OrderByDescending(type => snow[type]))
        {
            if (snowNeeded <= 0) break;
            var take = Math.Min(snow[color], snowNeeded);
            snow[color] -= take;
            snowNeeded -= take;
        }
        var remaining = ManaTypes.ToDictionary(type => type, type => nonSnow[type] + snow[type]);
        var restrictedPortion = SpendOnlyRequired(cost.Value);
        var allowedPool = _spendOnlyColors is { } only
            ? ManaTypes.Where(only.Contains).Sum(type => (long)remaining[type])
            : long.MaxValue;
        if (remaining.Values.Sum(amount => (long)amount) < cost.Value || allowedPool < restrictedPortion) throw CannotPay();
        var amounts = new Dictionary<MagicColors, int>();
        var genericLeft = cost.Value;
        var restrictedLeft = restrictedPortion;
        for (var index = ManaTypes.Length - 1; index >= 0 && restrictedLeft > 0; index--)
        {
            var type = ManaTypes[index];
            if (!SpendOnlyAllows(type)) continue;
            amounts[type] = Math.Min(Math.Max(0, remaining[type]), restrictedLeft);
            restrictedLeft -= amounts[type];
            genericLeft -= amounts[type];
        }
        for (var index = ManaTypes.Length - 1; index >= 0 && genericLeft > 0; index--)
        {
            var type = ManaTypes[index];
            var already = amounts.GetValueOrDefault(type);
            var take = Math.Min(Math.Max(0, remaining[type] - already), genericLeft);
            amounts[type] = already + take;
            genericLeft -= take;
        }
        var payment = cost.Value == 0 ? Array.Empty<(MagicColors, int)>()
            : ManaTypes.Where(type => remaining[type] > 0)
                .Select(type => (type, amounts.GetValueOrDefault(type))).ToArray();
        return new ManaPayment(payment);
    }

    /// <summary>
    /// Every way this player could pay this cost, as the engine offers them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why the engine has to offer them at all.</b> CR 202.3b gives the player the choice, so
    /// a client that only receives "you may play this" cannot implement the rule: it would have to
    /// re-derive every legal combination, and a client that re-derives rules disagrees with the
    /// server. The option list is the rule, shipped.
    /// </para>
    /// <para>
    /// <b>Coloured symbols first, then every combination for the generic part.</b> A {U} in the
    /// cost is spent from blue - there is no choosing there. The generic part is then filled from
    /// whatever is left, in every combination. Enumerating the combinations is exponential in the
    /// generic count, which is bounded by ten in practice (the largest printed generic cost is
    /// {10}), and the real limit is lower: only the pools that actually hold something are
    /// considered, so a player holding two colours gets few options, not many.
    /// </para>
    /// <para>
    /// <b>A full pool is the exception.</b> Twenty mana of every colour and an {X} make millions of combinations: the match stood
    /// still for hours over one question. Above <see cref="ListedPayments"/> the list holds a selection instead: what to spend
    /// first, and which one or two colours to keep.
    /// </para>
    /// <para>
    /// <b>Empty when the cost cannot be paid at all.</b> An empty list is the honest answer and
    /// the one <see cref="CanPay"/> already gives; returning a partial option list would let a
    /// client offer a payment that cannot complete.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<ManaPayment> PaymentOptions(
        MatchState state,
        PlayerId player,
        ManaCost cost) => PaymentOptions(state, player, cost, ListedPayments);

    /// <summary>The most payments one cost lists in full; a cost with more of them lists a selection.</summary>
    internal const int ListedPayments = 512;

    /// <summary>Whether the pool can pay this cost at all, without listing the ways.</summary>
    internal static bool HasPayment(MatchState state, PlayerId player, ManaCost cost) => PaymentOptions(state, player, cost, 1).Count > 0;

    /// <summary><see cref="PaymentOptions(MatchState, PlayerId, ManaCost)"/> with every payment up to <paramref name="listed"/> of them, a selection above.</summary>
    internal static IReadOnlyList<ManaPayment> PaymentOptions(MatchState state, PlayerId player, ManaCost cost, int listed)
    {
        if (GenericSources(state, player, cost) is not { } generic) return Array.Empty<ManaPayment>();
        var (sources, restrictedPortion) = generic;
        var genericNeeded = cost.Value;

        if (sources.Count == 0)
        {
            return genericNeeded == 0
                ? new[] { new ManaPayment(Array.Empty<(MagicColors, int)>()) }
                : Array.Empty<ManaPayment>();
        }

        var optionen = new List<ManaPayment>();
        var aktuell = new List<(MagicColors, int)>();

        // Every combination of the sources that sums to the generic part. The recursion is on the
        // COUNT of sources, not on the generic number, so a cost of {10} spread over two colours
        // produces two options rather than eleven.
        // rest[i] is the most the sources from i on can give: a branch they cannot complete is never entered.
        var rest = new long[sources.Count + 1];
        for (var index = sources.Count - 1; index >= 0; index--) rest[index] = rest[index + 1] + sources[index].Take;

        void Suche(int index, int offen)
        {
            if (optionen.Count > listed) return;
            if (offen == 0)
            {
                optionen.Add(new ManaPayment(aktuell.ToArray()));
                return;
            }

            if (index >= sources.Count)
                return;

            var quelle = sources[index];

            for (var take = (int)Math.Max(0, offen - rest[index + 1]); take <= quelle.Take && take <= offen; take++)
            {
                aktuell.Add((quelle.Color, take));
                Suche(index + 1, offen - take);
                aktuell.RemoveAt(aktuell.Count - 1);
            }
        }

        Suche(0, genericNeeded);
        if (optionen.Count > listed) optionen = SelectedPayments(sources, genericNeeded, listed);

        // A spend-only restriction covering only the X portion filters the combinations to those
        // whose named-colour part covers that portion (the rest of the generic part is free).
        if (_spendOnlyColors is { } onlyColors && _spendOnlyPortion >= 0 && restrictedPortion > 0)
            optionen.RemoveAll(option => option.Mana
                .Where(part => onlyColors.Contains(part.Color)).Sum(part => Math.Max(0, part.Amount)) < restrictedPortion);

        return optionen;
    }

    /// <summary>
    /// The payments offered when listing all of them would stop the match: the plain one (colourless first, then the colour there is
    /// most of), each colour spent first, each colour kept to the last, and each pair of colours kept to the last.
    /// </summary>
    private static List<ManaPayment> SelectedPayments(IReadOnlyList<(MagicColors Color, int Take)> sources, int needed, int listed)
    {
        var plain = sources.OrderBy(source => source.Color == MagicColors.Colorless ? 0 : 1).ThenByDescending(source => source.Take)
            .Select(source => source.Color).ToArray();
        var orders = new List<IEnumerable<MagicColors>> { plain };
        // The colours a spend-only restriction names come first once, so its portion is always covered by one payment.
        if (_spendOnlyColors is { } only) orders.Add(plain.OrderBy(color => only.Contains(color) ? 0 : 1));
        orders.AddRange(plain.Select(first => plain.OrderBy(color => color == first ? 0 : 1)));
        orders.AddRange(plain.Select(kept => plain.OrderBy(color => color == kept ? 1 : 0)));
        var always = orders.Count;
        for (var a = 0; a < plain.Length; a++)
            for (var b = a + 1; b < plain.Length; b++)
            {
                var (one, two) = (plain[a], plain[b]);
                orders.Add(plain.OrderBy(color => color == one || color == two ? 1 : 0));
            }

        var payments = new List<ManaPayment>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var order in orders.Take(Math.Max(always, listed)))
        {
            var left = needed;
            var spent = new Dictionary<MagicColors, int>();
            foreach (var color in order)
                left -= spent[color] = Math.Min(left, sources.First(source => source.Color == color).Take);
            var payment = new ManaPayment(sources.Select(source => (source.Color, spent[source.Color])).ToArray());
            if (left == 0 && seen.Add(MagicPayment.PaymentId(payment))) payments.Add(payment);
        }
        return payments;
    }

    /// <summary>How much mana a payment id spends on the generic part, or null when it is no payment.</summary>
    internal static long? PaidGeneric(string paymentId)
    {
        const string prefix = "pay:";
        if (!paymentId.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var total = 0L;
        foreach (var part in paymentId[prefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = part.LastIndexOf('=');
            if (cut < 0 || !int.TryParse(part.AsSpan(cut + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) return null;
            total += amount;
        }
        return total;
    }

    /// <summary>Whether this id names a payment of this cost out of this pool, without listing the others.</summary>
    /// <remarks>
    /// A question with N payments is checked once per payment when its answers are offered, and again for every seat's view.
    /// Listing all N each time made a big X out of a full pool stand still for minutes.
    /// </remarks>
    internal static bool OffersPayment(MatchState state, PlayerId player, ManaCost cost, string paymentId) =>
        ReadPayment(state, player, cost, paymentId) is not null;

    /// <summary>The payment this id names, when it pays this cost out of this pool; otherwise null.</summary>
    internal static ManaPayment? ReadPayment(MatchState state, PlayerId player, ManaCost cost, string paymentId)
    {
        const string prefix = "pay:";
        if (PaidGeneric(paymentId) != cost.Value || GenericSources(state, player, cost) is not { } generic) return null;
        var named = new List<(MagicColors Color, int Amount)>();
        foreach (var part in paymentId[prefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var cut = part.LastIndexOf('=');
            if (cut < 0 || !int.TryParse(part.AsSpan(cut + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) return null;
            var source = generic.Sources.FindIndex(entry => part.AsSpan(0, cut).SequenceEqual(entry.Color.ResourceKey()));
            if (source < 0 || amount < 1 || amount > generic.Sources[source].Take
                || named.Any(entry => entry.Color == generic.Sources[source].Color)) return null;
            named.Add((generic.Sources[source].Color, amount));
        }

        var payment = new ManaPayment(named);
        return (_spendOnlyColors is not { } only || _spendOnlyPortion < 0 || generic.Restricted <= 0
                || named.Where(entry => only.Contains(entry.Color)).Sum(entry => entry.Amount) >= generic.Restricted)
            // The id is the canonical one: colours in their fixed order, no leading zeros.
            && MagicPayment.PaymentId(payment) == paymentId ? payment : null;
    }

    /// <summary>
    /// What the generic part of a cost may be taken from once its coloured and snow symbols are covered, each colour with the most it
    /// can give, and how much of it a spend-only restriction claims; null when the cost cannot be paid.
    /// </summary>
    private static (List<(MagicColors Color, int Take)> Sources, int Restricted)? GenericSources(MatchState state, PlayerId player, ManaCost cost)
    {
        if (cost.Value < 0) return null;
        var pools = state.Player(player).Resources;

        // The coloured requirements come off the top, and a pool that cannot cover them means
        // the cost is not payable - there is no combination to enumerate.
        var available = new Dictionary<MagicColors, int>();

        foreach (var color in ManaTypes)
            available[color] = Available(pools, color);

        foreach (var required in cost.Colors)
        {
            if (!available.TryGetValue(required, out var amount))
                return null;
            if (amount > 0) { available[required]--; continue; }
            // Sunglasses of Urza: white mana may be spent as though it were red.
            if (required == MagicColors.Red && SunglassesStatics.HoldsFor(state, player)
                && available.TryGetValue(MagicColors.White, out var white) && white > 0)
            {
                available[MagicColors.White]--;
                continue;
            }
            return null;
        }

        if (cost.Snow > 0 && !SnowSurvivesColored(pools, cost, 0))
            return null;

        var genericNeeded = cost.Value;
        var genericTotal = available.Values.Sum(amount => (long)amount);
        if (genericTotal < genericNeeded)
            return null;
        // A spend-only restriction with a known X portion filters the combinations below; with the
        // whole generic part restricted, only the named colours are sources at all.
        var restrictedPortion = SpendOnlyRequired(genericNeeded);
        if (_spendOnlyColors is { } only && restrictedPortion >= genericNeeded
            && ManaTypes.Where(only.Contains).Sum(c => (long)available[c]) < restrictedPortion)
            return null;

        // Only the colours that can contribute anything, and only up to what each can give.
        var sources = ManaTypes
            .Where(c => _spendOnlyColors is null || _spendOnlyPortion >= 0 || SpendOnlyAllows(c))
            .Select(c => (Color: c, Take: Math.Min(available[c], genericNeeded)))
            .Where(x => x.Take > 0)
            .ToList();
        return (sources, restrictedPortion);
    }
}

/// <summary>
/// One way a player can pay a cost: how much of each colour the payment spends.
/// </summary>
/// <remarks>
/// <para>
/// <b>A value, not a command.</b> It says what would be spent, so the engine can offer it, the
/// client can display it as "spend 1U and 1G" and the replay can record it. A command -
/// "TapPlains" - would make the client choose which lands to tap, which is a different question
/// and not one the rules ask at payment time.
/// </para>
/// <para>
/// <b>Coloured requirements are NOT in here.</b> They are decided by the cost and spent on top of
/// the player's choice, so including them would let a payment claim a {U} that the cost already
/// takes. <see cref="MagicMana.PaymentOptions"/> therefore offers only the generic part.
/// </para>
/// </remarks>
public sealed record ManaPayment(IReadOnlyList<(MagicColors Color, int Amount)> Mana)
{
    /// <summary>The total this payment spends across every colour.</summary>
    public int Summe => Mana.Sum(m => m.Amount);
}
/// <summary>
/// Bridges a printed mana cost into the generic <see cref="ICost"/> model. The engine's cost pipeline
/// stays game-agnostic; only Magic knows that "cost" means coloured plus generic mana.
/// </summary>
/// <remarks>
/// Shared rather than duplicated: a cost built by hand for a starter card and a cost read from a
/// catalogue file have to mean the same thing, and two implementations of the same idea would drift
/// exactly where it matters - in what a deck is charged.
/// </remarks>
public sealed record MagicManaCost(MagicMana.ManaCost Cost) : ICost
{
    /// <summary>Mana is the resource this cost draws from; colour handling stays in MagicMana.</summary>
    public string ResourceType => MagicResources.Mana;

    public string Describe() => $"mana {Cost.Describe()}";

    /// <summary>Total mana this cost needs, ignoring colour. The rules do the precise check.</summary>
    public int Amount => Cost.TotalRequired;
}
