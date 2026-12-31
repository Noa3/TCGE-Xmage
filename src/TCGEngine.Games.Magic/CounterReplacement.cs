// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If one or more +1/+1 counters would be put on a creature you control, that many plus one +1/+1 counters are put on it
/// instead." (Hardened Scales) and "... twice that many +1/+1 counters ..." (Corpsejack Menace), CR 614.1: replacements of
/// +1/+1 counters put on a creature their controller controls, also as it enters with counters (CR 614.1c). Additions are
/// applied before doublings, the order that puts the most.
/// Innkeeper's Talent level 3 widens the doubling to every kind of counter put on any permanent or player.
/// </summary>
internal static class CounterReplacement
{
    private const string Head = "If one or more +1/+1 counters would be put on a creature you control, ";
    private const string PlusOne = Head + "that many plus one +1/+1 counters are put on it instead.";
    private const string PlusOneThatCreature = Head + "that many plus one +1/+1 counters are put on that creature instead.";
    private const string Twice = Head + "twice that many +1/+1 counters are put on it instead.";
    private const string InnkeeperTwice = "If you would put one or more counters on a permanent or player, put twice that many of each of those kinds of counters on that permanent or player instead.";
    private const string SeasonTwice = "If an effect would place one or more counters on a permanent you control, it places twice that many of those counters on that permanent instead.";
    private const string SeasonTwicePut = "If an effect would put one or more counters on a permanent you control, it puts twice that many of those counters on that permanent instead.";

    // Older printings say "placed" for "put".
    private static string Modern(string line) => line.Trim().Replace(" be placed on ", " be put on ", StringComparison.Ordinal)
        .Replace(" are placed on ", " are put on ", StringComparison.Ordinal);

    internal static bool IsLine(string line) => Modern(line) is PlusOne or PlusOneThatCreature or Twice or InnkeeperTwice or SeasonTwice or SeasonTwicePut;

    /// <summary>How many universal doublings (Innkeeper's Talent at its band) are on the battlefield.</summary>
    internal static int InnkeeperDoublings(MatchState state)
    {
        var doublings = 0;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            if (!definition.OracleText.Contains(InnkeeperTwice, StringComparison.Ordinal)) continue;
            foreach (var line in definition.OracleText.Split('$'))
                if (Modern(line) == InnkeeperTwice
                    && permanent.CounterTotal(LevelUp.Counter) >= ClassEnchantment.RequiredCounters(definition, line.Trim()))
                    doublings++;
        }
        return doublings;
    }

    /// <summary>Counters put on a player (poison): only the universal doubling reaches them.</summary>
    internal static int ApplyToPlayer(MatchState state, int amount)
    {
        long total = amount;
        for (var i = 0; i < InnkeeperDoublings(state) && total < int.MaxValue; i++) total *= 2;
        return (int)Math.Min(int.MaxValue, total);
    }

    internal static int Apply(MatchState state, CardInstanceId id, string counterType, int amount)
    {
        if (state.Cards.TryGet(id) is not { } card) return amount;
        long total = amount;
        var doublings = 0;
        var extra = CounterReplacementStatics.Extra(state, card, counterType);
        total += extra.PlusOnes;
        doublings += extra.Doublings;
        if (counterType == MagicCounters.PlusOnePlusOne
            && (state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)))
        {
            foreach (var permanent in state.Battlefields)
            {
                if (permanent.Controller != card.Controller || permanent.IsFaceDown) continue;
                var text = state.Cards.GetDefinition(permanent.Id).OracleText;
                if (!text.Contains("+1/+1 counters would be ", StringComparison.Ordinal)) continue;
                foreach (var line in text.Split('$').Select(Modern))
                {
                    if (line is PlusOne or PlusOneThatCreature) total++;
                    else if (line == Twice) doublings++;
                }
            }
        }
        // Doubling Season: every kind of counter on a permanent its controller controls.
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.Controller != card.Controller || permanent.IsFaceDown) continue;
            var text = state.Cards.GetDefinition(permanent.Id).OracleText;
            if (!text.Contains(SeasonTwice, StringComparison.Ordinal) && !text.Contains(SeasonTwicePut, StringComparison.Ordinal)) continue;
            foreach (var line in text.Split('$').Select(Modern))
                if (line is SeasonTwice or SeasonTwicePut) doublings++;
        }
        for (var i = 0; i < doublings && total < int.MaxValue; i++) total *= 2;
        for (var i = 0; i < InnkeeperDoublings(state) && total < int.MaxValue; i++) total *= 2;
        return (int)Math.Min(int.MaxValue, total);
    }
}

public sealed partial class MagicRules
{
    public int ReplaceCountersPut(MatchState state, CardInstanceId card, string counterType, int amount) =>
        CounterReplacementStatics.ProhibitsCounters(state, card) ? 0
            : CounterReplacement.Apply(state, card, counterType, amount);
}
