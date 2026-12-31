// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string SpellPaymentPrefix="magic.spell-payment:";
    private static readonly MagicColors[] SpellPaymentManaTypes=
    [MagicColors.White,MagicColors.Blue,MagicColors.Black,MagicColors.Red,MagicColors.Green,MagicColors.Colorless];

    private static string SpellPaymentKey(DecisionId question,string field) =>
        FormattableString.Invariant($"{SpellPaymentPrefix}{question.Value}:{field}");

    private void CaptureSpellPaymentCounters(IDictionary<string,long> counters)
    {
        foreach(var (question,spell) in _unpaidSpells.OrderBy(item=>item.Key.Value))
        {
            counters[SpellPaymentKey(question,"payer")]=spell.Payer.Value;
            counters[SpellPaymentKey(question,"card")]=spell.Card.Value;
            counters[SpellPaymentKey(question,"entry")]=spell.Entry.Value;
            counters[SpellPaymentKey(question,"generic")]=spell.Cost.Value;
            counters[SpellPaymentKey(question,"origin")]=(int)spell.Origin.Kind;
            if (spell.DiscardCard is { } discard) counters[SpellPaymentKey(question, "discard")] = discard.Value;
            if (spell.SecondDiscardCard is { } second) counters[SpellPaymentKey(question, "discard2")] = second.Value;
            for (var index = 0; index < spell.FurtherCostCards.Count; index++)
                counters[SpellPaymentKey(question, FurtherCostKey(index))] = spell.FurtherCostCards[index].Value;
            if (spell.DiscardUnavailable) counters[SpellPaymentKey(question, "discard-unavailable")] = 1;
            if (spell.SacrificeCard is { } sacrifice) counters[SpellPaymentKey(question, "sacrifice")] = sacrifice.Value;
            if (spell.SecondSacrificeCard is { } secondSacrifice) counters[SpellPaymentKey(question, "sacrifice2")] = secondSacrifice.Value;
            if (spell.SacrificeUnavailable) counters[SpellPaymentKey(question, "sacrifice-unavailable")] = 1;
            foreach(var type in SpellPaymentManaTypes)
                counters[SpellPaymentKey(question,type.ToString())]=spell.Cost.Colors.Count(color=>color==type);
        }
    }

    private static bool TryReadSpellPaymentCounters(IReadOnlyDictionary<string,long> counters,
        out Dictionary<DecisionId,UnpaidSpellCost> spells,out string? error)
    {
        spells=new();error=null;
        var groups=new Dictionary<DecisionId,Dictionary<string,long>>();
        foreach(var (key,value) in counters.Where(item=>item.Key.StartsWith(SpellPaymentPrefix,StringComparison.Ordinal)))
        {
            var suffix=key[SpellPaymentPrefix.Length..];var separator=suffix.IndexOf(':');
            if(separator<=0 || !long.TryParse(suffix[..separator],NumberStyles.None,CultureInfo.InvariantCulture,out var id)
                || id<=0 || key!=SpellPaymentKey(new DecisionId(id),suffix[(separator+1)..]))
            { error="The snapshot contains an invalid spell-payment counter key.";return false; }
            var question=new DecisionId(id);
            if(!groups.TryGetValue(question,out var fields)) groups[question]=fields=new(StringComparer.Ordinal);
            fields.Add(suffix[(separator+1)..],value);
        }
        foreach(var (question,fields) in groups)
        {
            var hasDiscard = fields.TryGetValue("discard", out var discard);
            var hasSecond = fields.TryGetValue("discard2", out var second);
            var further = new List<long>();
            while (fields.TryGetValue(FurtherCostKey(further.Count), out var next)) further.Add(next);
            var unavailable = fields.TryGetValue("discard-unavailable", out var unavailableValue);
            var hasSacrifice = fields.TryGetValue("sacrifice", out var sacrifice);
            var hasSecondSacrifice = fields.TryGetValue("sacrifice2", out var secondSacrifice);
            var sacrificeUnavailable = fields.TryGetValue("sacrifice-unavailable", out var sacrificeUnavailableValue);
            if(fields.Count!=5+SpellPaymentManaTypes.Length+(hasDiscard ? 1 : 0)+(hasSecond ? 1 : 0)+(unavailable ? 1 : 0)
                +(hasSacrifice ? 1 : 0)+(hasSecondSacrifice ? 1 : 0)+(sacrificeUnavailable ? 1 : 0)+further.Count
                || further.Count > 0 && (!hasSecond || further.Any(value => value <= 0)
                    || further.Append(discard).Append(second).Distinct().Count() != further.Count + 2)
                || hasDiscard && discard <= 0
                || hasSecond && (!hasDiscard || second <= 0 || second == discard)
                || unavailable && (!hasDiscard || unavailableValue != 1)
                || hasSacrifice && (sacrifice <= 0 || hasDiscard)
                || hasSecondSacrifice && (!hasSacrifice || secondSacrifice <= 0 || secondSacrifice == sacrifice)
                || sacrificeUnavailable && (!hasSacrifice || sacrificeUnavailableValue != 1)
                || !fields.TryGetValue("payer",out var payer) || payer<0 || payer>int.MaxValue
                || !fields.TryGetValue("card",out var card) || card<=0
                || !fields.TryGetValue("entry",out var entry) || entry<=0
                || !fields.TryGetValue("generic",out var generic) || generic<0 || generic>int.MaxValue
                || !fields.TryGetValue("origin",out var origin)
                // The zone a spell is cast from: a hand, a command zone, a graveyard (flashback, escape, jump-start) or exile.
                || (origin!=(int)ZoneKind.Hand && origin!=(int)ZoneKind.CommandZone && origin!=(int)ZoneKind.Graveyard
                    && origin!=(int)ZoneKind.Exile))
            { error="The snapshot contains invalid spell-payment fields.";return false; }
            var colors=new List<MagicColors>();long total=generic;
            foreach(var type in SpellPaymentManaTypes)
            {
                if(!fields.TryGetValue(type.ToString(),out var count) || count<0 || count>256
                    || (total+=count)>int.MaxValue)
                { error="The snapshot contains an invalid spell-payment mana cost.";return false; }
                colors.AddRange(Enumerable.Repeat(type,(int)count));
            }
            spells[question]=new UnpaidSpellCost(new PlayerId((int)payer),new CardInstanceId(card),new StackItemId(entry),
                new MagicMana.ManaCost((int)generic,colors),ZoneId.Of((ZoneKind)origin,new PlayerId((int)payer)))
                { DiscardCard = hasDiscard ? new CardInstanceId(discard) : null,
                    SecondDiscardCard = hasSecond ? new CardInstanceId(second) : null, DiscardUnavailable = unavailable,
                    FurtherCostCards = further.Select(value => new CardInstanceId(value)).ToArray(),
                    SacrificeCard = hasSacrifice ? new CardInstanceId(sacrifice) : null,
                    SecondSacrificeCard = hasSecondSacrifice ? new CardInstanceId(secondSacrifice) : null, SacrificeUnavailable = sacrificeUnavailable };
        }
        return true;
    }

    /// <summary>
    /// The zone an unpaid spell was cast from, on the card while its payment is open - only when it is not the hand, so every
    /// cast from a hand (and every game without another) carries nothing new (second review, N3): a declined payment returns
    /// the card there (CR 601.2a), so the saved origin is compared with it at restore.
    /// </summary>
    private const string SpellPaymentOriginTag = "magic.spell-payment-origin:";

    private static string SpellPaymentOriginOf(ZoneKind origin) =>
        FormattableString.Invariant($"{SpellPaymentOriginTag}{(int)origin}");

    /// <summary>Marks the card of a new unpaid spell with the zone it was cast from (not the hand).</summary>
    private static void MarkSpellPaymentOrigin(MatchState state, UnpaidSpellCost spell)
    {
        if (spell.Origin.Kind != ZoneKind.Hand && state.Cards.TryGet(spell.Card) is { } card)
            card.Tags.Add(SpellPaymentOriginOf(spell.Origin.Kind));
    }

    /// <summary>Removes the mark once the payment is closed or the card has left the stack.</summary>
    private static void UnmarkSpellPaymentOrigin(MatchState state, CardInstanceId id)
    {
        if (state.Cards.TryGet(id) is { Tags.Count: > 0 } card)
            card.Tags.RemoveWhere(tag => tag.StartsWith(SpellPaymentOriginTag, StringComparison.Ordinal));
    }

    /// <summary>
    /// Both ways: each saved unpaid spell's origin is the zone its card is marked with (none for the hand), and each mark
    /// belongs to an unpaid spell of that card with that origin.
    /// </summary>
    private static bool TryValidateSpellPaymentOriginSnapshot(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = null;
        if (!TryReadSpellPaymentCounters(state.ModuleCounters, out var spells, out _)) return true;
        var expected = spells.Values.GroupBy(spell => spell.Card.Value)
            .ToDictionary(group => group.Key, group => group.Select(spell => spell.Origin.Kind).Distinct().ToArray());
        foreach (var card in state.Cards)
        {
            var marks = card.Tags.Where(tag => tag.StartsWith(SpellPaymentOriginTag, StringComparison.Ordinal)).ToArray();
            var origins = expected.GetValueOrDefault(card.Id) ?? [];
            if (origins.Length > 1 || marks.Length > 1
                || marks.Length == 1 && (origins is not [var marked] || marked == ZoneKind.Hand || marks[0] != SpellPaymentOriginOf(marked))
                || marks.Length == 0 && origins is [var origin] && origin != ZoneKind.Hand)
            {
                error = "The snapshot contains a spell payment whose origin does not match the zone its spell was cast from.";
                return false;
            }
        }
        return true;
    }

    // "discard3", "discard4", ...: an escape cast's third and later named cards.
    private static string FurtherCostKey(int index) => FormattableString.Invariant($"discard{index + 3}");

    private void RestoreSpellPaymentCounters(IReadOnlyDictionary<string,long> counters)
    {
        if(!TryReadSpellPaymentCounters(counters,out var spells,out var error))
            throw new ArgumentException(error,nameof(counters));
        _unpaidSpells.Clear();
        foreach(var (question,spell) in spells) _unpaidSpells.Add(question,spell);
    }
}
