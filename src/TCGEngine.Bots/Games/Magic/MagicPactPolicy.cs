// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>
/// The pacts (Pact of Negation, Slaughter Pact, Summoner's Pact, Pact of the Titan, Intervention Pact): free now, and "At the
/// beginning of your next upkeep, pay {cost}. If you don't, you lose the game." The bot casts one only when the mana sources it
/// controls now (all of them untap before that upkeep, CR 502.3) can pay that cost, colours included, or when it would lose
/// otherwise: the creatures attacking it right now carry at least its life in power. A strategy estimate, never permission:
/// the engine still offers and validates every action and every payment.
/// </summary>
public static partial class MagicPactPolicy
{
    [GeneratedRegex(@"At the beginning of your next upkeep, pay ((?:\{[^}]+\})+)\. If you don't, you lose the game\.", RegexOptions.CultureInvariant)]
    private static partial Regex UpkeepPayment();

    [GeneratedRegex(@"\{([^}]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex Symbol();

    /// <summary>The upkeep cost a pact asks for, or null when the card is no pact.</summary>
    public static (int Generic, IReadOnlyList<MagicColors> Colored)? UpkeepCost(string? oracleText)
    {
        if (oracleText is null || UpkeepPayment().Match(oracleText) is not { Success: true } found) return null;
        var generic = 0;
        var colored = new List<MagicColors>();
        foreach (Match symbol in Symbol().Matches(found.Groups[1].Value))
        {
            var text = symbol.Groups[1].Value;
            if (int.TryParse(text, out var n)) generic += n;
            else if (text switch { "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red,
                         "G" => MagicColors.Green, "C" => MagicColors.Colorless, _ => (MagicColors?)null } is { } color) colored.Add(color);
            else return null;   // hybrid, X or anything unread: not judged as payable
        }
        return (generic, colored);
    }

    /// <summary>False when casting this card now would lose the game in the next upkeep and nothing forces it.</summary>
    public static bool Allows(MatchState state, PlayerId self, string? oracleText) =>
        UpkeepCost(oracleText) is not { } cost
        || CanPay(Sources(state.Battlefields.Where(card => card.Controller == self).Select(card => state.Cards.GetDefinition(card.Id))),
            cost.Generic, cost.Colored)
        || WouldLoseOtherwise(state, self);

    /// <summary>The offers without a pact the bot would lose to (the engine-state path of HeuristicMagicBot.Decide).</summary>
    public static IEnumerable<LegalAction> WithoutLosingPacts(MatchState state, PlayerId self, IEnumerable<LegalAction> offers) =>
        offers.Where(offer => offer.Action is not PlayCardAction play || state.Cards.TryGet(play.Card) is null
            || Allows(state, self, state.Cards.GetDefinition(play.Card).OracleText));


    [GeneratedRegex(@"^\{T\}: Add ((?:\{[WUBRGC]\})+|\{([WUBRGC])\} or \{([WUBRGC])\}|one mana of any color)\.?$", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex TapForMana();

    private static readonly (string Type, MagicColors Color)[] BasicTypes =
        [("Plains", MagicColors.White), ("Island", MagicColors.Blue), ("Swamp", MagicColors.Black), ("Mountain", MagicColors.Red), ("Forest", MagicColors.Green)];

    private static MagicColors ColorOf(string symbol) => symbol switch
    {
        "W" => MagicColors.White, "U" => MagicColors.Blue, "B" => MagicColors.Black, "R" => MagicColors.Red, "G" => MagicColors.Green,
        _ => MagicColors.Colorless,
    };

    /// <summary>
    /// The mana a disclosed permanent makes with one tap, read from its text and types: a basic land type (CR 305.6), "{T}: Add
    /// {B}{B}", "{T}: Add {W} or {U}", "{T}: Add one mana of any color". The view path's sources: the planning pool's
    /// definitions do not carry a basic land's intrinsic ability.
    /// </summary>
    public static List<IReadOnlyList<MagicColors>> TextSources(IEnumerable<(string OracleText, IReadOnlyList<string> Types)> permanents)
    {
        var sources = new List<IReadOnlyList<MagicColors>>();
        foreach (var (text, types) in permanents)
        {
            var basic = BasicTypes.Where(basic => types.Contains(basic.Type)).Select(basic => basic.Color).ToArray();
            if (basic.Length > 0) { sources.Add(basic); continue; }
            if (TapForMana().Match((text ?? string.Empty).Replace("{tap}", "{T}", StringComparison.Ordinal)) is not { Success: true } found) continue;
            if (found.Groups[1].Value == "one mana of any color") sources.Add(AddAnyManaEffect.AllColours);
            else if (found.Groups[2].Success) sources.Add([ColorOf(found.Groups[2].Value), ColorOf(found.Groups[3].Value)]);
            else foreach (Match symbol in Symbol().Matches(found.Groups[1].Value)) sources.Add([ColorOf(symbol.Groups[1].Value)]);
        }
        return sources;
    }

    /// <summary>True when a pact with this text may be cast with these mana sources, this life and these attackers.</summary>
    public static bool Allows(string? oracleText, List<IReadOnlyList<MagicColors>> sources, int life, int attackingPower) =>
        UpkeepCost(oracleText) is not { } cost || CanPay(sources, cost.Generic, cost.Colored) || attackingPower > 0 && attackingPower >= life;

    /// <summary>The colours each of these mana sources can make with one tap (one entry per mana).</summary>
    internal static List<IReadOnlyList<MagicColors>> Sources(IEnumerable<CardDefinition> permanents)
    {
        var sources = new List<IReadOnlyList<MagicColors>>();
        foreach (var definition in permanents)
        {
            foreach (var ability in definition.Abilities.OfType<ActivatedAbility>())
            {
                if (ability is not { Costs: [TapCost], Targets.Count: 0 }) continue;
                var effects = ability.Effects is [CompositeEffect composite] ? composite.Effects : ability.Effects;
                var made = new List<IReadOnlyList<MagicColors>>();
                foreach (var effect in effects)
                    switch (effect)
                    {
                        case AddManaEffect { Amount: > 0 } plain: for (var i = 0; i < plain.Amount; i++) made.Add([plain.Color]); break;
                        case AddManaOfEitherEffect dual: made.Add([dual.First, dual.Second]); break;
                        case AddAnyManaEffect any: for (var i = 0; i < Math.Max(1, any.Amount); i++) made.Add(any.Choices); break;
                        case AddCommanderIdentityManaEffect: made.Add(AddAnyManaEffect.AllColours); break;
                        default: made.Clear(); goto next;
                    }
                // One tap ability per permanent: a land with two is still one tap.
                if (made.Count > 0) { sources.AddRange(made); break; }
                next:;
            }
        }
        return sources;
    }

    public static bool CanPay(List<IReadOnlyList<MagicColors>> sources, int generic, IReadOnlyList<MagicColors> colored)
    {
        if (sources.Count < generic + colored.Count) return false;
        // Coloured pips first, the scarcest colour first; each pip takes the source that makes the fewest colours.
        var free = sources.OrderBy(source => source.Count).ToList();
        foreach (var pip in colored.OrderBy(pip => free.Count(source => source.Contains(pip))))
        {
            var index = free.FindIndex(source => source.Contains(pip));
            if (index < 0) return false;
            free.RemoveAt(index);
        }
        return free.Count >= generic;
    }

    /// <summary>The creatures attacking this player now carry at least its life in power.</summary>
    internal static bool WouldLoseOtherwise(MatchState state, PlayerId self) =>
        state.TryGetPlayer(self, out var me) && state.Battlefields.Where(card => card.IsAttacking && card.AttackingPlayer == self)
            .Sum(card => Math.Max(0, MagicRules.PowerOf(state, card))) is var power and > 0 && power >= me.Life;
}
