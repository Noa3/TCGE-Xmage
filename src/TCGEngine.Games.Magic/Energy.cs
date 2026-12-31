// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Energy counters (CR 122.1, 107.14): a player's counters, kept with poison in the player's resources (snapshotted with
/// the player). "you get {E}{E}" gives them (<see cref="GetEnergyEffect"/>), "Pay {E}{E}" spends them as an activation
/// cost (<see cref="EnergyCost"/>) and "you may pay {E}{E}. If you do, ..." spends them on resolution
/// (<see cref="PayEnergyThenEffect"/>). Mana emptying never touches them.
/// </summary>
internal static partial class Energy
{
    internal const string Key = "energy";

    [GeneratedRegex(@"\A(?:(?:\{E\})+|(?<word>one|two|three|four|five|six|seven|eight|nine|ten) \{E\})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Symbols();

    /// <summary>"{E}{E}{E}" or "six {E}": how many energy counters, or null.</summary>
    internal static int? Count(string symbols)
    {
        if (Symbols().Match(symbols.Trim()) is not { Success: true } match) return null;
        return match.Groups["word"].Success
            ? match.Groups["word"].Value switch
            {
                "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8,
                "nine" => 9, _ => 10,
            }
            : symbols.Trim().Length / 3;
    }

    internal static int Of(MatchState state, PlayerId player) =>
        state.TryGetPlayer(player, out var target) ? target.Resources[Key] : 0;

    internal static void Give(MatchState state, IEffectRuntime runtime, PlayerId player, int amount)
    {
        if (amount <= 0 || !state.TryGetPlayer(player, out var target) || target.HasLost) return;
        // Solemnity: "Players can't get counters." (CR 122.1)
        if (CounterReplacementStatics.PlayersCantGetCounters(state)) return;
        target.Resources.Add(Key, amount);
        runtime.Log($"{player} gets {amount} energy ({Of(state, player)} total).");
    }

    internal static bool TryPay(MatchState state, IEffectRuntime runtime, PlayerId player, int amount)
    {
        if (amount <= 0 || !state.TryGetPlayer(player, out var target) || target.Resources[Key] < amount) return false;
        target.Resources.Set(Key, target.Resources[Key] - amount);
        runtime.Log($"{player} pays {amount} energy ({Of(state, player)} left).");
        return true;
    }
}

/// <summary>"you get {E}{E}": the controller gets that many energy counters.</summary>
internal sealed class GetEnergyEffect(int amount) : EffectComponent
{
    internal int Amount { get; } = amount;
    public override string Id => FormattableString.Invariant($"get-energy:{Amount}");
    public override string Describe() => FormattableString.Invariant($"you get {Amount} energy");
    public override void Resolve(EffectContext context) => Energy.Give(context.State, context.Runtime, context.Controller, Amount);
}

/// <summary>"you may pay {E}{E}. If you do, &lt;instructions&gt;": the yes branch pays, and only a payment performs them.</summary>
internal sealed class PayEnergyThenEffect(int amount, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => FormattableString.Invariant($"pay-energy:{Amount}:") + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => FormattableString.Invariant($"pay {Amount} energy; if you do, ")
        + string.Join(" and ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (!Energy.TryPay(context.State, context.Runtime, context.Controller, Amount)) return;
        foreach (var effect in Inner) EffectExecutor.Execute(effect, context);
    }
}

/// <summary>"Pay {E}{E}" as an activation cost (CR 107.14): paid from the activating player's energy.</summary>
internal sealed record EnergyCost(int Count) : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => FormattableString.Invariant($"pay {Count} energy");
}

/// <summary>
/// "you may pay N life. If you do, &lt;instructions&gt;." (CR 119.4, 608.2c): the yes of the question pays the life, which a player
/// can do only while their life total is at least N; only then are the instructions done.
/// </summary>
internal sealed class PayLifeThenEffect(int amount, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal int Amount { get; } = amount;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => FormattableString.Invariant($"pay-life:{Amount}:") + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => FormattableString.Invariant($"pay {Amount} life; if you do, ")
        + string.Join(" and ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (!context.State.TryGetPlayer(context.Controller, out var player) || player.Life < Amount) return;
        context.Runtime.LoseLife(context.Controller, Amount);
        foreach (var effect in Inner) EffectExecutor.Execute(effect, context);
    }
}
