// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Look at / Reveal the top N cards of your library. [You may reveal a(n) &lt;kind&gt; card from among them and put it into your
/// hand | You may put a(n) &lt;kind&gt; card from among them onto the battlefield (tapped) | Put one/two of them into your hand]
/// and the rest on the bottom (in any / a random order) / into your graveyard / on top in any order." One question on
/// resolution: which card(s) (or none, when optional) are taken and, for "any order", the order of the rest. Taking a card is
/// not drawing (CR 121.1); the looked-at cards stay private to their owner.
/// </summary>
internal sealed partial class TopCardsPickEffect(int count, string? kind, bool optional, bool randomRest, bool restGraveyard = false,
    int picks = 1, bool restOnTop = false, TopCardsPickEffect.Destination to = TopCardsPickEffect.Destination.Hand, bool phased = false,
    bool drawWhenNoneTaken = false, IReadOnlyList<IEffect>? afterPick = null, string? putStampTag = null, bool anyNumber = false)
    : ResolutionChoiceEffect
{
    /// <summary>
    /// Too many looked-at cards for one combined pick-and-order question (Dig Through Time: 21 picks × 120 orders): the pick is
    /// asked first, then the rest go to the bottom one card at a time ("which card goes on the bottom next?"), each answer
    /// re-asking this same instruction (FollowUp) until one card is left. The waiting rest is marked on the cards
    /// (<see cref="RestTag"/>), so the phase survives a snapshot.
    /// </summary>
    internal bool Phased { get; } = phased;
    internal const string RestTag = "magic.top-pick-rest:";
    private static string RestTagOf(PlayerId controller) => RestTag + controller.Value.ToString(CultureInfo.InvariantCulture);
    private static CardInstanceId[] Waiting(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Where(card => state.Cards.Get(card).Tags.Contains(RestTagOf(controller))).ToArray();
    internal enum Destination { Hand, Battlefield, BattlefieldTapped }

    internal int Count { get; } = count;
    internal string? CardKind { get; } = kind;
    internal bool Optional { get; } = optional;
    internal bool RandomRest { get; } = randomRest;
    /// <summary>"You may reveal any number of &lt;kind&gt; cards from among them and put them into your hand."</summary>
    internal bool AnyNumber { get; } = anyNumber;
    /// <summary>"Put the rest into your graveyard" instead of the bottom of the library.</summary>
    internal bool RestGraveyard { get; } = restGraveyard;
    /// <summary>How many cards are taken ("Put two of them into your hand").</summary>
    internal int Picks { get; } = picks;
    /// <summary>"... and the rest on top of your library in any order".</summary>
    internal bool RestOnTop { get; } = restOnTop;
    internal Destination To { get; } = to;
    /// <summary>"If you didn't put a card into your hand this way, draw a card." (Adventure Awaits).</summary>
    internal bool DrawWhenNoneTaken { get; } = drawWhenNoneTaken;
    /// <summary>Instructions that run once the pick resolves (Warm Welcome's token).</summary>
    internal IReadOnlyList<IEffect> AfterPick { get; } = afterPick ?? [];
    /// <summary>Tag prefix stamped on each card put onto the battlefield (Aethermage's Touch's
    /// end-step return), completed with the picking player's seat at Apply.</summary>
    internal string? PutStampTag { get; } = putStampTag;

    public override string Id => $"top-pick:{Count}:{CardKind ?? "any"}:{Optional}:{RandomRest}:{RestGraveyard}"
        + (Picks != 1 || RestOnTop || To != Destination.Hand ? $":{Picks}:{RestOnTop}:{To}" : "") + (Phased ? ":phased" : "")
        + (DrawWhenNoneTaken ? ":draw-none" : "") + (AfterPick.Count > 0 ? ":after=" + string.Join("+", AfterPick.Select(effect => effect.Id)) : "")
        + (PutStampTag is not null ? ":put-stamp" : "") + (AnyNumber ? ":any-number" : "");
    public override string Describe() =>
        $"look at the top {Count} cards of your library, {(Optional ? "you may put" : "put")} "
        + (AnyNumber ? $"any number of {CardKind} cards" : CardKind is null ? (Picks == 1 ? "one" : Picks.ToString(CultureInfo.InvariantCulture)) : $"a {CardKind} card")
        + (To == Destination.Hand ? " into your hand" : To == Destination.Battlefield ? " onto the battlefield" : " onto the battlefield tapped")
        + (RestGraveyard ? " and the rest into your graveyard" : RestOnTop ? " and the rest on top" : " and the rest on the bottom");
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    private const string Counts = "two|three|four|five|six|seven";

    [GeneratedRegex(@"\A(?:look at|reveal) the top (?<n>" + Counts + @") cards of your library\. (?:You may (?:reveal (?:an? )?(?<kind>[A-Za-z ,-]+?) card from among them and put (?:it|that card) into your hand|put (?:an? )?(?<kind>[A-Za-z ,-]+?) card from among them (?<to>into your hand|onto the battlefield(?: tapped)?))\. (?<grantReturn>It (?:gains|has) ""At the beginning of your end step, return this creature to its owner's hand\."" )?(?:Then put|Put) the rest(?: of the cards revealed this way)?|You may reveal any number of (?<anykind>[A-Za-z ,-]+?) cards from among them and put (?:them|those cards) into your hand\. (?:Then put|Put) the rest(?: of the cards revealed this way)?|Put (?<picks>one|two) of (?:them|those cards) into your hand and the (?<rest>rest|other)) (?<dest>on the bottom of your library(?: in (?<order>any order|a random order))?|into your graveyard|on top of your library in any order)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    /// <summary>The effect of a whole lower-case body without its final period, or null.</summary>
    internal static TopCardsPickEffect? Read(string body)
    {
        if (Text().Match(body) is not { Success: true } match) return null;
        var count = Number(match.Groups["n"].Value);
        var anyNumber = match.Groups["anykind"].Success;
        var kind = anyNumber ? match.Groups["anykind"].Value
            : match.Groups["kind"].Success ? match.Groups["kind"].Value : null;
        if (kind is not null && Matcher(kind) is null) return null;
        var picks = match.Groups["picks"].Success && match.Groups["picks"].Value == "two" ? 2 : 1;
        var optional = kind is not null;
        var dest = match.Groups["dest"].Value;
        var graveyard = dest == "into your graveyard";
        var onTop = dest.StartsWith("on top", StringComparison.Ordinal);
        var random = match.Groups["order"].Value == "a random order";
        var to = match.Groups["to"].Value switch
        {
            "onto the battlefield" => Destination.Battlefield, "onto the battlefield tapped" => Destination.BattlefieldTapped, _ => Destination.Hand,
        };
        // A permanent put onto the battlefield from here is a land or a creature: no Aura attachment or other entry choice.
        if (to != Destination.Hand && kind is not ("land" or "creature" or "land or creature" or "creature or land")) return null;
        // "the other" is the single remaining card; an unordered bottom is only printed for one remaining card.
        if (match.Groups["rest"].Value == "other" && count - picks != 1) return null;
        if (dest == "on the bottom of your library" && count - picks != 1) return null;
        var anyOrder = !graveyard && !random;
        // "Any number" is one choice from every subset: keep it to a small top prefix (five cards = 32).
        if (anyNumber && (!random || count > 5)) return null;
        // "Any order" is one combined question; keep its option list small.
        long Factorial(int n) => n <= 1 ? 1 : n * Factorial(n - 1);
        long Choose(int n, int k) => Factorial(n) / (Factorial(k) * Factorial(n - k));
        var options = (anyNumber ? (1L << count) : Choose(count, picks) * (anyOrder ? Factorial(count - picks) : 1))
            + (!anyNumber && optional ? (anyOrder ? Factorial(count) : 1) : 0);
        var putStampTag = match.Groups["grantReturn"].Success ? PutReturnStamp.TagPrefix : null;
        if (options <= 120) return new TopCardsPickEffect(count, kind, optional, random, graveyard, picks, onTop, to, putStampTag: putStampTag, anyNumber: anyNumber);
        // The bottom order asked card by card (Phased).
        return !anyNumber && anyOrder && !onTop && Choose(count, picks) + 1 <= 120
            ? new TopCardsPickEffect(count, kind, optional, random, graveyard, picks, onTop, to, phased: true, putStampTag: putStampTag) : null;
    }

    private static int Number(string word) => word switch
    {
        "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, _ => 7,
    };

    private static readonly Dictionary<string, string> Types = new(StringComparer.Ordinal)
    {
        ["creature"] = MagicCardTypes.Creature, ["land"] = MagicCardTypes.Land, ["artifact"] = MagicCardTypes.Artifact,
        ["enchantment"] = MagicCardTypes.Enchantment, ["instant"] = MagicCardTypes.Instant, ["sorcery"] = MagicCardTypes.Sorcery,
        ["planeswalker"] = MagicCardTypes.Planeswalker,
    };

    // "creature", "instant or sorcery", "artifact or Pirate", "creature, land, or artifact", "Goblin", "legendary".
    private static readonly string[] BasicLandTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<kind>.+?) (?:card )?with (?:converted mana cost|mana value) (?<n>\d{1,2}) or (?<dir>less|greater)\z",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex WithManaValue();

    private static Func<CardDefinition, bool>? Matcher(string kind)
    {
        // "noncreature, nonland permanent": leading negations exclude card types, the rest must still match.
        var excluded = new List<string>();
        var rest = kind;
        while (rest.StartsWith("non", StringComparison.Ordinal))
        {
            var wordEnd = rest.IndexOfAny([' ', ',']);
            if (wordEnd <= 3 || !Types.TryGetValue(rest[3..wordEnd], out var excludedType)) break;
            excluded.Add(excludedType);
            rest = rest[wordEnd..].TrimStart(',', ' ');
        }
        if (excluded.Count > 0)
        {
            if (Matcher(rest) is not { } positive) return null;
            return card => positive(card) && excluded.All(type => !card.HasType(type));
        }
        // "Rebel permanent with converted mana cost 3 or less": the kind plus a printed mana value bound.
        if (WithManaValue().Match(kind) is { Success: true } bounded && Matcher(bounded.Groups["kind"].Value) is { } boundedKind)
        {
            var limit = int.Parse(bounded.Groups["n"].Value, CultureInfo.InvariantCulture);
            var greater = bounded.Groups["dir"].Value == "greater";
            return card => boundedKind(card) && (greater ? MagicPermanentManaValue.OfDefinition(card) >= limit
                : MagicPermanentManaValue.OfDefinition(card) <= limit);
        }
        // "basic Plains", "basic Mountain, Forest, or Plains": a basic land of one of the named basic land types.
        if (kind.StartsWith("basic ", StringComparison.Ordinal) && kind != "basic land")
        {
            var named = kind["basic ".Length..].Replace(", or ", " or ", StringComparison.Ordinal).Replace(", ", " or ", StringComparison.Ordinal)
                .Split(" or ", StringSplitOptions.TrimEntries);
            if (named.Length == 0 || !named.All(BasicLandTypes.Contains)) return null;
            return card => card.HasType(MagicCardTypes.Land) && card.HasType("Basic") && named.Any(type => HasSubtype(card, type));
        }
        var parts = kind.Replace(", or ", " or ", StringComparison.Ordinal).Replace(", ", " or ", StringComparison.Ordinal)
            .Split(" or ", StringSplitOptions.TrimEntries);
        var tests = new List<Func<CardDefinition, bool>>();
        foreach (var part in parts)
        {
            if (Types.TryGetValue(part, out var type)) tests.Add(card => card.HasType(type));
            else if (part == "legendary") tests.Add(card => card.HasType("Legendary"));
            else if (part == "snow") tests.Add(card => card.Types.Contains("Snow", StringComparer.OrdinalIgnoreCase));
            else if (part == "permanent")
                tests.Add(card => card.Types.Any(type => type is MagicCardTypes.Artifact or MagicCardTypes.Creature or MagicCardTypes.Enchantment
                    or MagicCardTypes.Land or MagicCardTypes.Planeswalker or MagicCardTypes.Battle));
            else if (part == "basic land") tests.Add(card => card.HasType(MagicCardTypes.Land) && card.HasType("Basic"));
            else if (part.Split(' ') is [var first, var second] && Types.TryGetValue(second, out var secondType)
                     && (Types.TryGetValue(first, out var firstType) || first == "legendary" && (firstType = "Legendary") is not null))
                tests.Add(card => card.HasType(firstType) && card.HasType(secondType));
            else if (part.Length > 1 && char.IsUpper(part[0]) && part.All(char.IsLetter)) tests.Add(card => HasSubtype(card, part));
            // "Rebel permanent": a permanent card of that subtype.
            else if (part.Split(' ') is [var typed, "permanent"] && typed.Length > 1 && char.IsUpper(typed[0]) && typed.All(char.IsLetter))
                tests.Add(card => HasSubtype(card, typed) && card.Types.Any(type => type is MagicCardTypes.Artifact or MagicCardTypes.Creature
                    or MagicCardTypes.Enchantment or MagicCardTypes.Land or MagicCardTypes.Planeswalker or MagicCardTypes.Battle));
            else if (part.Split(' ') is [var adjective, var noun] && Types.TryGetValue(noun, out var nounType)
                     && adjective.Length > 1 && char.IsUpper(adjective[0]) && adjective.All(char.IsLetter))
                tests.Add(card => card.HasType(nounType) && HasSubtype(card, adjective));
            else return null;
        }
        return card => tests.Any(test => test(card));
    }

    // Printed subtypes share one type-line entry ("Zombie Wizard"); a changeling has every creature type.
    private static bool HasSubtype(CardDefinition card, string subtype) =>
        card.Types.Any(type => type.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(subtype, StringComparer.OrdinalIgnoreCase))
        || card.HasKeyword(MagicKeywords.Changeling) && CreatureTypes.All.Contains(subtype);

    internal static Func<CardDefinition, bool>? KindMatcher(string kind) => Matcher(kind);

    private CardInstanceId[] Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        Phased && Waiting(state, controller) is { Length: > 0 } waiting
            ? "Choose the card to put on the bottom of your library next (each later card goes beneath it): "
                + string.Join("; ", waiting.Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"))
        : Phased
            ? (CardKind is null ? $"Put {(Picks == 1 ? "one" : "two")} of these into your hand" : $"You may put a {CardKind} card among these "
                + (To == Destination.Hand ? "into your hand" : "onto the battlefield")) + "; then order the rest on the bottom: "
                + string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"))
        : (AnyNumber ? $"You may reveal any number of {CardKind} cards among these and put them into your hand"
            : CardKind is null ? $"Put {(Picks == 1 ? "one" : "two")} of these into your hand" : $"You may put a {CardKind} card among these "
            + (To == Destination.Hand ? "into your hand" : "onto the battlefield"))
        + (RestGraveyard ? "; the rest go to your graveyard: " : RandomRest ? "; the rest go to the bottom in a random order: "
            : RestOnTop ? " and choose the order of the rest on top (listed top to bottom): "
            : " and choose the order of the rest on the bottom (listed top to bottom): ")
        + string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"));

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (Phased && Waiting(state, controller) is { Length: > 0 } waiting)
            return [.. waiting.Select(card => new DecisionOption(
                FormattableString.Invariant($"bottom:{card.Value};left:{waiting.Length - 1}"), $"Put {state.Cards.GetDefinition(card).Name} on the bottom next", card))];
        var cards = Top(state, controller);
        if (cards.Length == 0) return [];
        var matches = CardKind is null ? null : Matcher(CardKind);
        var eligible = Enumerable.Range(1, cards.Length).Where(index => matches is null || matches(state.Cards.GetDefinition(cards[index - 1]))).ToArray();
        var picks = new List<int[]>();
        if (AnyNumber)
        {
            for (var size = eligible.Length; size >= 0; size--)
                picks.AddRange(Combinations(eligible, size));
        }
        else
        {
            picks.AddRange(Combinations(eligible, Math.Min(Picks, eligible.Length)).Where(pick => pick.Length > 0));
            if (Optional || picks.Count == 0) picks.Add([]);
        }
        var options = new List<DecisionOption>();
        foreach (var pick in picks)
        {
            var rest = Enumerable.Range(1, cards.Length).Where(index => !pick.Contains(index)).ToArray();
            if (Phased)
            {
                var takenNames = pick.Length > 0 ? "Take " + string.Join(" and ", pick.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name)) : "Take nothing";
                options.Add(new DecisionOption($"pick:{(pick.Length > 0 ? string.Join(',', pick) : "none")};rest:{rest.Length}", takenNames,
                    pick.Length > 0 ? cards[pick[0] - 1] : cards[0]));
                continue;
            }
            var orders = RandomRest || RestGraveyard ? [rest] : Permutations(rest).ToArray();
            foreach (var order in orders)
            {
                var id = $"pick:{(pick.Length > 0 ? string.Join(',', pick) : "none")};order:{string.Join(',', order)}";
                var taken = pick.Length > 0 ? "Take " + string.Join(" and ", pick.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name)) : "Take nothing";
                var label = taken + (RandomRest || RestGraveyard || order.Length < 2 ? "" : (RestOnTop ? "; top order: " : "; bottom order: ") + string.Join(", ", order));
                options.Add(new DecisionOption(id, label, pick.Length > 0 ? cards[pick[0] - 1] : cards[order.FirstOrDefault(1) - 1]));
            }
        }
        return [.. options];
    }

    private void StampPut(MatchState state, CardInstanceId card, PlayerId controller)
    {
        if (PutStampTag is not null && state.Cards.TryGet(card) is { } put)
            put.Tags.Add(PutStampTag + controller.Value.ToString(CultureInfo.InvariantCulture));
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected[0].StartsWith("bottom:", StringComparison.Ordinal))
        {
            var next = new CardInstanceId(long.Parse(selected[0]["bottom:".Length..selected[0].IndexOf(';')], CultureInfo.InvariantCulture));
            PutWaitingOnBottom(state, runtime, controller, next);
            // The last waiting card has no choice left.
            if (Waiting(state, controller) is [var last]) PutWaitingOnBottom(state, runtime, controller, last);
            return;
        }
        var cards = Top(state, controller);
        var parts = selected[0].Split(';');
        if (Phased)
        {
            var picked = parts[0]["pick:".Length..] is "none" ? [] : parts[0]["pick:".Length..].Split(',').Select(index => int.Parse(index, CultureInfo.InvariantCulture)).ToArray();
            foreach (var index in picked)
            {
                var card = cards[index - 1];
                if (To == Destination.Hand) { runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, controller)); continue; }
                runtime.MoveCard(card, ZoneId.Battlefield);
                StampPut(state, card, controller);
                if (To == Destination.BattlefieldTapped && state.Cards.Get(card).Zone.Kind == ZoneKind.Battlefield) runtime.Tap(card);
            }
            var waiting = Enumerable.Range(1, cards.Length).Where(index => !picked.Contains(index)).Select(index => cards[index - 1])
                .Where(card => state.Cards.Get(card).Zone == ZoneId.Of(ZoneKind.Library, controller)).ToArray();
            if (waiting is [var only]) runtime.PutLibraryCardOnBottom(only);
            else foreach (var card in waiting) state.Cards.Get(card).Tags.Add(RestTagOf(controller));
            return;
        }
        var pick = parts[0]["pick:".Length..];
        if (pick != "none")
            foreach (var index in pick.Split(','))
            {
                var card = cards[int.Parse(index, CultureInfo.InvariantCulture) - 1];
                if (To == Destination.Hand) { runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, controller)); continue; }
                runtime.MoveCard(card, ZoneId.Battlefield);
                StampPut(state, card, controller);
                if (To == Destination.BattlefieldTapped && state.Cards.Get(card).Zone.Kind == ZoneKind.Battlefield) runtime.Tap(card);
            }
        var rest = parts[1]["order:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1]).ToList();
        if (rest.Count == 0) return;
        if (RestGraveyard)
        {
            foreach (var card in rest) runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, controller));
            return;
        }
        if (RandomRest)
            for (var i = rest.Count - 1; i > 0; i--)
            {
                var j = runtime.Rng.NextInt(i + 1);
                (rest[i], rest[j]) = (rest[j], rest[i]);
            }
        var looked = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(rest.Count).ToArray();
        if (RestOnTop) runtime.ReorderLibraryPrefix(controller, looked, rest, []);
        else runtime.ReorderLibraryPrefix(controller, looked, [], rest);
    }

    private static IEnumerable<int[]> Combinations(int[] values, int size)
    {
        if (size == 0) { yield return []; yield break; }
        for (var i = 0; i <= values.Length - size; i++)
            foreach (var tail in Combinations(values[(i + 1)..], size - 1))
                yield return new[] { values[i] }.Concat(tail).ToArray();
    }

    internal override void NoOptions(EffectContext context) { }

    /// <summary>The cards this answer puts into the hand or the graveyard, as <see cref="Apply"/> moves them (the bottom is the same library).</summary>
    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || option.StartsWith("bottom:", StringComparison.Ordinal)) return [];
        var cards = Top(state, controller);
        var parts = option.Split(';');
        int[] Indices(string part) => part is "none" ? [] : [.. part.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => int.TryParse(index, NumberStyles.None, CultureInfo.InvariantCulture, out var at) && at >= 1 && at <= cards.Length ? at : 0)
            .Where(at => at > 0)];
        if (parts.Length < 1 || !parts[0].StartsWith("pick:", StringComparison.Ordinal)) return [];
        var moves = new List<(CardInstanceId, ZoneKind)>();
        if (To == Destination.Hand)
            moves.AddRange(Indices(parts[0]["pick:".Length..]).Select(index => (cards[index - 1], ZoneKind.Hand)));
        if (!Phased && RestGraveyard && parts.Length > 1 && parts[1].StartsWith("order:", StringComparison.Ordinal))
            moves.AddRange(Indices(parts[1]["order:".Length..]).Select(index => (cards[index - 1], ZoneKind.Graveyard)));
        return moves;
    }

    private static void PutWaitingOnBottom(MatchState state, IEffectRuntime runtime, PlayerId controller, CardInstanceId card)
    {
        state.Cards.Get(card).Tags.Remove(RestTagOf(controller));
        runtime.PutLibraryCardOnBottom(card);
    }

    // Phased: the pick and every bottom placement but the last re-ask this instruction.
    // Non-phased: the conditional draw (when nothing was taken) and any after-pick instructions.
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected)
    {
        if (!Phased)
        {
            var result = new List<IEffect>();
            if (DrawWhenNoneTaken && selected.Count > 0
                && selected[0].Contains("pick:none", StringComparison.Ordinal))
                result.Add(new DrawCardsEffect(1));
            result.AddRange(AfterPick);
            return result;
        }
        if (selected is not [var option]) return [];
        var marker = option.IndexOf(";rest:", StringComparison.Ordinal) is var rest and >= 0 ? rest + ";rest:".Length
            : option.IndexOf(";left:", StringComparison.Ordinal) is var left and >= 0 ? left + ";left:".Length : -1;
        return marker >= 0 && int.Parse(option[marker..], CultureInfo.InvariantCulture) >= 2 ? [this] : AfterPick;
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>
/// "reveal the top N cards of your library. Put all &lt;kind&gt; cards revealed this way into your hand and the rest into your
/// graveyard / on the bottom of your library in any order." Only the order of the rest (when it goes to the bottom) is a
/// question; everything else follows from the revealed cards.
/// </summary>
internal sealed partial class RevealTakeAllEffect(int count, string kind, bool restGraveyard) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    internal string CardKind { get; } = kind;
    internal bool RestGraveyard { get; } = restGraveyard;
    public override string Id => $"reveal-take-all:{Count}:{CardKind}:{RestGraveyard}";
    public override string Describe() => $"reveal the top {Count} cards, put all {CardKind} cards into your hand and the rest {(RestGraveyard ? "into your graveyard" : "on the bottom")}";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;
    internal override bool AutoSingle => true;

    [GeneratedRegex(@"\Areveal the top (?<n>two|three|four|five|six|seven) cards of your library\. Put all (?<kind>[A-Za-z ,]+?) cards revealed this way into your hand and the rest (?<rest>into your graveyard|on the bottom of your library in any order)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    internal static RevealTakeAllEffect? Read(string body)
    {
        if (Text().Match(body) is not { Success: true } match || TopCardsPickEffect.KindMatcher(match.Groups["kind"].Value.Replace(" and ", " or ", StringComparison.Ordinal)) is null)
            return null;
        var count = match.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, _ => 7 };
        var graveyard = match.Groups["rest"].Value == "into your graveyard";
        return !graveyard && count > 4 ? null : new RevealTakeAllEffect(count, match.Groups["kind"].Value, graveyard);
    }

    private Func<CardDefinition, bool> Matches => TopCardsPickEffect.KindMatcher(CardKind.Replace(" and ", " or ", StringComparison.Ordinal))!;

    private CardInstanceId[] Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        $"Revealed: {string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"))}. "
        + (RestGraveyard ? "The rest go to your graveyard." : "Choose the order of the rest on the bottom (listed top to bottom).");

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, controller);
        if (cards.Length == 0) return [];
        var rest = Enumerable.Range(1, cards.Length).Where(index => !Matches(state.Cards.GetDefinition(cards[index - 1]))).ToArray();
        var orders = RestGraveyard || rest.Length < 2 ? [rest] : Permutations(rest).ToArray();
        return [.. orders.Select(order => new DecisionOption($"order:{string.Join(',', order)}",
            order.Length < 2 || RestGraveyard ? "Continue" : "Bottom order: " + string.Join(", ", order), cards[order.FirstOrDefault(1) - 1]))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = Top(state, controller);
        var order = selected[0]["order:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => cards[int.Parse(index, System.Globalization.CultureInfo.InvariantCulture) - 1]).ToList();
        foreach (var card in cards.Where(card => !order.Contains(card)))
            runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, controller));
        if (order.Count == 0) return;
        if (RestGraveyard)
        {
            foreach (var card in order) runtime.MoveCard(card, ZoneId.Of(ZoneKind.Graveyard, controller));
            return;
        }
        var looked = state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(order.Count).ToArray();
        runtime.ReorderLibraryPrefix(controller, looked, [], order);
    }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>
/// "look at the top N cards of your library, then put them back in any order[. You may shuffle (your library)]" (CR 401.4): one
/// question on resolution, the new order of those cards (listed top to bottom) or, when printed, a shuffle instead.
/// </summary>
internal sealed partial class TopCardsReorderEffect(int count, bool mayShuffle) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    internal bool MayShuffle { get; } = mayShuffle;
    public override string Id => $"top-reorder:{Count}:{MayShuffle}";
    public override string Describe() => $"look at the top {Count} cards of your library, then put them back in any order"
        + (MayShuffle ? "; you may shuffle" : "");
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override bool LooksAtLibrary => true;

    [GeneratedRegex(@"\Alook at the top (?<n>two|three|four|five) cards of your library,? then put them back in any order(?<shuffle>\. You may shuffle(?: your library)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Text();

    /// <summary>The effect of a whole lower-case body without its final period, or null.</summary>
    internal static TopCardsReorderEffect? Read(string body) =>
        Text().Match(body) is { Success: true } match
            ? new TopCardsReorderEffect(match.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, _ => 5 }, match.Groups["shuffle"].Success)
            : null;

    private CardInstanceId[] Top(MatchState state, PlayerId controller) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order.Take(Count).ToArray();

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Put these back in any order (listed top to bottom)" + (MayShuffle ? ", or shuffle your library" : "") + ": "
        + string.Join("; ", Top(state, controller).Select((card, index) => $"{index + 1} — {state.Cards.GetDefinition(card).Name}"));

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = Top(state, controller);
        if (cards.Length == 0) return [];
        var options = Permutations(Enumerable.Range(1, cards.Length).ToArray())
            .Select(order => new DecisionOption("order:" + string.Join(',', order),
                "Top order: " + string.Join(", ", order.Select(index => state.Cards.GetDefinition(cards[index - 1]).Name)), cards[order[0] - 1]))
            .ToList();
        if (MayShuffle) options.Add(new DecisionOption("shuffle", "Shuffle your library"));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected[0] == "shuffle")
        {
            runtime.ShuffleLibraryExcept(controller, []);
            return;
        }
        var cards = Top(state, controller);
        var order = selected[0]["order:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(index => cards[int.Parse(index, CultureInfo.InvariantCulture) - 1]).ToList();
        runtime.ReorderLibraryPrefix(controller, cards, order, []);
    }

    internal override void NoOptions(EffectContext context) { }

    private static IEnumerable<int[]> Permutations(int[] values)
    {
        if (values.Length == 0) { yield return []; yield break; }
        foreach (var first in values)
            foreach (var tail in Permutations(values.Where(value => value != first).ToArray()))
                yield return new[] { first }.Concat(tail).ToArray();
    }
}

/// <summary>
/// "It gains 'At the beginning of your end step, return this creature to its owner's hand.'"
/// (Aethermage's Touch): cards put onto the battlefield by a pick instruction carry this tag
/// (completed with the picking player's seat); at the beginning of that player's end step they
/// return to their owner's hand, collected in CollectStepTriggers like the Blitz sacrifice.
/// </summary>
internal static class PutReturnStamp
{
    internal const string TagPrefix = "magic.put-return-end-step:";

    internal static void Sweep(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Cards.All().Where(card => card.Tags.Any(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
        var stamp = TagPrefix + state.ActivePlayer.Value.ToString(CultureInfo.InvariantCulture);
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(stamp)).ToArray())
        {
            card.Tags.Remove(stamp);
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
            runtime.Log($"{MagicCardNames.Name(state, card)} returns to its owner's hand.");
        }
    }
}
