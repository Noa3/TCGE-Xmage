// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public partial class MagicRules
{
    private static decimal StatCounterBonus(CardInstance card, bool toughness)
    {
        decimal result = 0;
        foreach (var counter in card.Counters)
        {
            var type = counter.Type.AsSpan(); var slash = type.IndexOf('/');
            if (slash <= 0 || slash == type.Length - 1) continue;
            var power = type[..slash]; var resistance = type[(slash + 1)..];
            if (!TryStatCounterNumber(power, out var powerDelta) || !TryStatCounterNumber(resistance, out var toughnessDelta)) continue;
            result += (decimal)(toughness ? toughnessDelta : powerDelta) * counter.Amount;
        }
        return result;
    }

    private static bool TryStatCounterNumber(ReadOnlySpan<char> text, out int number)
    {
        number = 0;
        if (text.Length < 2 || (text[0] != '+' && text[0] != '-')) return false;
        foreach (var digit in text[1..]) if (digit < '0' || digit > '9') return false;
        return int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    // The public stat API is Int32; sum first so large opposite groups cancel
    // exactly instead of wrapping or depending on counter enumeration order.
    private static int BoundedCurrentStat(decimal value) => (int)Math.Clamp(value, int.MinValue, int.MaxValue);

    private static void ApplyOpposingStatCounterStateBasedActions(MatchState state, List<string> applied)
    {
        foreach (var card in state.Cards.All().Where(card => card.Zone.Kind == ZoneKind.Battlefield).ToArray())
        {
            var positive = card.Counters.Where(counter => counter.Type == MagicCounters.PlusOnePlusOne && counter.Amount > 0)
                .Sum(counter => (long)counter.Amount);
            var negative = card.Counters.Where(counter => counter.Type == MagicCounters.MinusOneMinusOne && counter.Amount > 0)
                .Sum(counter => (long)counter.Amount);
            var pairs = Math.Min(positive, negative);
            if (pairs == 0) continue;
            foreach (var type in new[] { MagicCounters.PlusOnePlusOne, MagicCounters.MinusOneMinusOne })
            {
                var remaining = pairs;
                foreach (var counter in card.Counters.Where(counter => counter.Type == type && counter.Amount > 0))
                {
                    var remove = (int)Math.Min(remaining, counter.Amount);
                    counter.Add(-remove); remaining -= remove;
                    if (remaining == 0) break;
                }
            }
            card.Counters.RemoveAll(counter => counter.Amount == 0
                && (counter.Type == MagicCounters.PlusOnePlusOne || counter.Type == MagicCounters.MinusOneMinusOne));
            applied.Add("Opposing +1/+1 and -1/-1 counters were removed as pairs.");
        }
    }
}
