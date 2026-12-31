// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    // CR 601.2d / 115.3: the entries name each recipient once per point of damage; every recipient is a legal target.
    private ActionResult ValidateDividedAmongTargets(MatchState state, DividedDamageAmongSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (stack.Count != 0 || !spec.HasDivisionShape(cards, players))
            return ActionResult.Rejected($"Divide {spec.Amount} damage among at most {spec.MaxRecipients} recipient(s), naming each once per point.");
        if (cards.Distinct().Any(id => state.Cards.TryGet(id) is null || !spec.IsLegalPermanentTarget(state, id, chooser)
            || !CanTargetByShroudAndHexproof(state, chooser, id, Teams)))
            return ActionResult.Rejected("A selected permanent is not a legal damage target.");
        var legalPlayers = spec.GetLegalPlayerTargets(state, chooser);
        return players.All(legalPlayers.Contains) ? ActionResult.AcceptedResult
            : ActionResult.Rejected("A selected player is not a legal damage target.");
    }

    // Every division of the amount among up to MaxRecipients recipients, smallest recipient sets first, within the budget.
    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateDividedAmongOffers(MatchState state, DividedDamageAmongSpec spec, CardInstanceId source, int budget,
            IReadOnlyList<string>? announcedColors, PlayerId? chosenBy = null)
    {
        var chooser = chosenBy ?? state.PriorityPlayer;
        var recipients = spec.GetLegalPlayerTargets(state, chooser).Select(player => ((CardInstanceId?)null, (PlayerId?)player))
            .Concat(spec.GetLegalTargets(state, chooser)
                .Where(id => CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                    && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
                .Distinct().Select(id => ((CardInstanceId?)id, (PlayerId?)null)))
            .ToArray();
        var emitted = 0;
        for (var size = 1; size <= Math.Min(spec.MaxRecipients, Math.Min(spec.Amount, recipients.Length)); size++)
            foreach (var chosen in DividedAmongCombinations(recipients.Length, size))
            foreach (var shares in DividedAmongCompositions(spec.Amount, size))
            {
                if (emitted++ >= budget) yield break;
                var cards = new List<CardInstanceId>();
                var players = new List<PlayerId>();
                for (var i = 0; i < size; i++)
                {
                    var (card, player) = recipients[chosen[i]];
                    for (var n = 0; n < shares[i]; n++)
                        if (card is { } id) cards.Add(id); else players.Add(player!.Value);
                }
                yield return (cards, Array.Empty<StackItemId>(), players);
            }
    }

    private static IEnumerable<int[]> DividedAmongCombinations(int count, int size)
    {
        var indices = Enumerable.Range(0, size).ToArray();
        while (true)
        {
            yield return (int[])indices.Clone();
            var i = size - 1;
            while (i >= 0 && indices[i] == count - size + i) i--;
            if (i < 0) yield break;
            indices[i]++;
            for (var j = i + 1; j < size; j++) indices[j] = indices[j - 1] + 1;
        }
    }

    // The ways to write amount as an ordered sum of parts positive integers.
    private static IEnumerable<int[]> DividedAmongCompositions(int amount, int parts)
    {
        if (parts == 1) { yield return [amount]; yield break; }
        for (var first = 1; first <= amount - parts + 1; first++)
            foreach (var rest in DividedAmongCompositions(amount - first, parts - 1))
                yield return [first, .. rest];
    }

    // A divided-damage trigger ("When ~ enters, it deals 3 damage divided as you choose among one, two, or three targets."):
    // one option per division, chosen as the trigger is put on the stack (CR 603.3d, 601.2d).
    private DecisionOption[] DividedAmongTriggerOptions(MatchState state, TriggerEngine.Pending pending, DividedDamageAmongSpec spec) =>
        EnumerateDividedAmongOffers(state, spec, pending.Source, 512, null, pending.Controller)
            .Select(offer => new DecisionOption(DivisionKey(offer.Cards, offer.Players), string.Join(", ",
                offer.Cards.GroupBy(id => id).Select(group => $"{(state.Cards.Get(group.Key).IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(group.Key).Name)} {group.Count()}")
                    .Concat(offer.Players.GroupBy(id => id).Select(group => $"{state.Player(group.Key).DisplayName} {group.Count()}")))))
            .ToArray();

    private static string DivisionKey(IReadOnlyList<CardInstanceId> cards, IReadOnlyList<PlayerId> players) =>
        "divide:" + string.Join(",", cards.Select(id => "c" + id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Concat(players.Select(id => "p" + id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    private static (CardInstanceId[] Cards, PlayerId[] Players) ParseDivisionKey(string key)
    {
        var entries = key["divide:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries);
        return (entries.Where(entry => entry[0] == 'c').Select(entry => new CardInstanceId(long.Parse(entry[1..], System.Globalization.CultureInfo.InvariantCulture))).ToArray(),
            entries.Where(entry => entry[0] == 'p').Select(entry => new PlayerId(int.Parse(entry[1..], System.Globalization.CultureInfo.InvariantCulture))).ToArray());
    }

    // "up to N target ...": no more than N different legal objects (CR 601.2c, 115.3); none is a legal choice too.
    private ActionResult ValidateUpToTargets(MatchState state, UpToTargetsSpec spec, IReadOnlyList<CardInstanceId> cards,
        IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (stack.Count != 0 || players.Count != 0 || cards.Count > spec.Max || cards.Count < spec.Min || cards.Distinct().Count() != cards.Count)
            return ActionResult.Rejected($"Choose {(spec.Min == spec.Max ? "" : "up to ")}{spec.Max} different targets.");
        if (cards.Count > spec.Min && spec.AdditionalChoicesAllowed is not null && !spec.AdditionalChoicesAllowed(state, chooser))
            return ActionResult.Rejected("Additional targets are not allowed here.");
        return cards.All(id => state.Cards.TryGet(id) is not null && spec.Single.IsLegalTarget(state, id, chooser)
                && CanTargetByShroudAndHexproof(state, chooser, id, Teams))
            ? ActionResult.AcceptedResult : ActionResult.Rejected("A selected object is not a legal target.");
    }

    // The sets of zero to N legal targets, largest first (the usual choice), within the budget.
    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateUpToTargetOffers(MatchState state, UpToTargetsSpec spec, CardInstanceId source, int budget, IReadOnlyList<string>? announcedColors,
            PlayerId? chosenBy = null)
    {
        var chooser = chosenBy ?? state.PriorityPlayer;
        var candidates = spec.Single.GetLegalTargets(state, chooser)
            .Where(id => state.Cards.TryGet(id) is not null && CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
            .Distinct().ToArray();
        var emitted = 0;
        for (var size = Math.Min(spec.Max, candidates.Length); size >= spec.Min; size--)
        {
            if (size == 0)
            {
                if (emitted++ < budget) yield return (Array.Empty<CardInstanceId>(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
                yield break;
            }
            foreach (var chosen in DividedAmongCombinations(candidates.Length, size))
            {
                if (emitted++ >= budget) yield break;
                yield return (chosen.Select(index => candidates[index]).ToArray(), Array.Empty<StackItemId>(), Array.Empty<PlayerId>());
            }
        }
    }

    // A trigger with "up to N target ..." / "N target ...": one option per legal set, chosen as it is put on the stack (CR 603.3d).
    private DecisionOption[] UpToTargetTriggerOptions(MatchState state, TriggerEngine.Pending pending, UpToTargetsSpec spec) =>
        EnumerateUpToTargetOffers(state, spec, pending.Source, 512, null, pending.Controller)
            .Where(offer => !spec.ExcludesSource || !offer.Cards.Contains(pending.Source))
            .Select(offer => new DecisionOption("set:" + string.Join(",", offer.Cards.Select(id => id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))),
                offer.Cards.Count == 0 ? "Choose no targets" : string.Join(", ", offer.Cards.Select(id =>
                    state.Cards.Get(id).IsFaceDown ? "Face-down creature" : state.Cards.GetDefinition(id).Name))))
            .ToArray();

    private static CardInstanceId[] ParseTargetSet(string key) => key["set:".Length..].Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(entry => new CardInstanceId(long.Parse(entry, System.Globalization.CultureInfo.InvariantCulture))).ToArray();
}
