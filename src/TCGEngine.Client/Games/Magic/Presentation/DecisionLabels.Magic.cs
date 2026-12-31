// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

/// <summary>
/// Magic's decision questions: localizes bounded questions without changing server identifiers or unrelated prose.
/// A Scry 1 decision offers two positions for one card; a Scry 2 decision offers six positions for two
/// cards, or the same two positions when the library holds a single card. The same shapes also arrive
/// after the draw already happened ("Scry 2 after drawing: ", Serum Visions); those reuse the existing
/// position labels and a dedicated prompt that never promises another draw. Read the Bones asks its
/// Scry 2 before two further draws and a two-life loss ("Scry 2 before drawing two and losing two
/// life: "); it reuses the same strict signatures under a prompt that names both upcoming draws and
/// the life loss. A Surveil 1 decision arrives as "Surveil 1: " followed by the raw private top-card
/// name, offering keep-on-top versus putting that same card into the graveyard before one draw;
/// its prompt names the whole sequence instead of reusing any bottom wording. These questions carry
/// the private card names verbatim as one argument. The mill-two question instead orders two cards
/// already public in the graveyard before drawing, and uses no names or format arguments. A bounded
/// look/pick/bottom question forwards its supplied private names and numbered placements, never
/// fetching additional card metadata or treating putting a card into hand as drawing.
/// </summary>
public static partial class DecisionLabels
{
    private const string ScryPrefix = "Scry 1: ";
    private const string ScryAfterPlacementPrefix = "Scry 1 after library placement: ";
    private const string ScryAfterReturnPrefix = "Scry 1 after return: ";
    private const string ScryAfterFirstStrikePrefix = "Scry 1 after first strike: ";
    private const string ScryAfterStatReductionPrefix = "Scry 1 after stat reduction: ";
    private const string ScryAfterDestructionPrefix = "Scry 1 after destruction: ";
    private const string ScryTwoPrefix = "Scry 2: ";
    private const string ScryTwoAfterDrawPrefix = "Scry 2 after drawing: ";
    private const string ScryTwoBeforeDrawLifePrefix = "Scry 2 before drawing two and losing two life: ";
    private const string SurveilOnePrefix = "Surveil 1: ";
    private const string EntrySurveilOnePrefix = "Surveil 1 for this triggered ability: ";
    private const string ActivatedSurveilOnePrefix = "Surveil 1 for this activated ability: ";
    private const string ExplorePrefix = "Explore: ";
    private const string SelfMillTwoPrompt = "Mill 2: choose graveyard order before drawing.";
    private const string LookTwoPrefix = "Look 2: ";
    private const string LookThreePrefix = "Look 3: ";
    private const string LookFourPrefix = "Look 4: ";

    private static bool TryCanonicalOpeningCount(string value, out int count) =>
        int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out count)
        && count >= 0 && value == count.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool TryOpeningDeclaration(DecisionView decision, out int cards, out int paid)
    {
        cards = paid = 0;
        const string prefix = "Opening hand: keep or mulligan? ";
        const string suffix = " counted mulligan(s).";
        if (!IsChooseOneSingleSelection(decision)
            || decision.Options is not [
                { Id: "keep", Label: "Keep opening hand", Card: null, Enabled: true, Amount: 0, Group: null },
                { Id: "redraw", Label: "Mulligan", Card: null, Amount: 0, Group: null }]
            || decision.Prompt.Length <= prefix.Length + suffix.Length
            || !decision.Prompt.StartsWith(prefix, StringComparison.Ordinal)
            || !decision.Prompt.EndsWith(suffix, StringComparison.Ordinal)) return false;
        var counts = decision.Prompt[prefix.Length..^suffix.Length].Split(" cards; ", StringSplitOptions.None);
        return counts.Length == 2 && TryCanonicalOpeningCount(counts[0], out cards) && TryCanonicalOpeningCount(counts[1], out paid);
    }

    private static bool TryOpeningBottom(DecisionView decision, out int remaining)
    {
        remaining = 0;
        const string prefix = "Mulligan: choose the next card for the library bottom (";
        const string suffix = " remaining).";
        if (decision.Kind != DecisionKind.ChooseCard || decision.RequiresOrdering
            || decision.MinSelections != 1 || decision.MaxSelections != 1 || decision.Options.Count == 0
            || !decision.Prompt.StartsWith(prefix, StringComparison.Ordinal)
            || !decision.Prompt.EndsWith(suffix, StringComparison.Ordinal)
            || !TryCanonicalOpeningCount(decision.Prompt[prefix.Length..^suffix.Length], out remaining)
            || remaining == 0 || remaining > decision.Options.Count) return false;
        return decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count
            && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
                && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
                && option.Id == card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static bool TryDividedDamage(DecisionView decision, out int count)
    {
        count = 0;
        if (decision.Kind != DecisionKind.AssignDamage || decision.RequiresOrdering
            || decision.MinSelections != 1 || decision.MaxSelections != 1
            || decision.Prompt != "Announce the division of 2 damage before payment"
            || decision.Options is not [{ Enabled: true, Card: null, Amount: 2, Group: null } option]
            || option.Id is null) return false;

        var bindings = option.Id.Split(';');
        if (bindings.Length is not (1 or 2)) return false;
        var share = 2 / bindings.Length;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var sawPlayer = false;
        foreach (var binding in bindings)
        {
            var parts = binding.Split('=');
            if (parts.Length != 2 || parts[1] != share.ToString(System.Globalization.CultureInfo.InvariantCulture)) return false;
            var target = parts[0].Split(':');
            if (target.Length != 2 || !long.TryParse(target[1], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var id)
                || target[1] != id.ToString(System.Globalization.CultureInfo.InvariantCulture)) return false;
            if (target[0] == "card")
            {
                if (id <= 0 || sawPlayer) return false;
            }
            else if (target[0] == "player")
            {
                if (id < 0 || id > int.MaxValue) return false;
                sawPlayer = true;
            }
            else return false;
            if (!seen.Add(parts[0])) return false;
        }
        if (option.Label != FormattableString.Invariant($"Announce {share} damage to each of {bindings.Length} selected target(s)")) return false;
        count = bindings.Length;
        return true;
    }

    private static bool IsLegendRule(DecisionView decision) =>
        decision.Kind == DecisionKind.ChooseCard && !decision.RequiresOrdering
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && decision.Options.Count >= 2
        && decision.Prompt == "Choose the legendary permanent to keep. Put the others with the same name into their owners' graveyards."
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id == FormattableString.Invariant($"magic.legend.keep:{card.Value}"));

    private static bool IsEntryRummage(DecisionView decision) =>
        decision.Kind == DecisionKind.ChooseCard && !decision.RequiresOrdering
        && decision.MinSelections == 0 && decision.MaxSelections == 1 && decision.Options.Count > 0
        && decision.Prompt == "You may discard a card. If you do, draw a card."
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id == card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static bool IsExactDiscard(DecisionView decision, string prefix) =>
        decision.Kind == DecisionKind.ChooseCard && !decision.RequiresOrdering
        && decision.MinSelections > 0 && decision.MinSelections == decision.MaxSelections
        && decision.MinSelections <= decision.Options.Count
        && decision.Prompt == prefix
            + decision.MinSelections.ToString(System.Globalization.CultureInfo.InvariantCulture) + " cards."
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id == card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static bool IsLegacySelfDiscard(DecisionView decision)
    {
        const string prefix = "discard "; const string suffix = " cards";
        var printed = 0;
        if (decision.Prompt == "discard a card") printed = 1;
        else if (decision.Prompt.Length > prefix.Length + suffix.Length
            && decision.Prompt.StartsWith(prefix, StringComparison.Ordinal) && decision.Prompt.EndsWith(suffix, StringComparison.Ordinal))
        {
            var digits = decision.Prompt[prefix.Length..^suffix.Length];
            if (!int.TryParse(digits, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out printed)
                || printed < 2 || digits != printed.ToString(System.Globalization.CultureInfo.InvariantCulture)) return false;
        }
        // Legacy self-discard keeps the printed count in its prompt even when the hand is shorter.
        // Reuse the strict physical-option checks without changing the received question or labels.
        return printed > 0 && decision.MinSelections == Math.Min(printed, decision.Options.Count)
            && IsExactDiscard(decision with { Prompt = FormattableString.Invariant($"Discard exactly {decision.MinSelections} cards.") }, "Discard exactly ");
    }

    private static bool IsSbaGraveyardOrder(DecisionView decision) =>
        decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
        && decision.MinSelections >= 2 && decision.MinSelections == decision.MaxSelections
        && decision.Options.Count == decision.MinSelections
        && decision.Prompt == FormattableString.Invariant($"Order these {decision.MinSelections} cards in your graveyard, top first.")
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id == FormattableString.Invariant($"graveyard-order:{card.Value}"));

    private static bool IsTargetPlayerMill(DecisionView decision) =>
        decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
        && decision.MinSelections >= 2 && decision.MinSelections == decision.MaxSelections
        && decision.Options.Count == decision.MinSelections
        && decision.Prompt == FormattableString.Invariant($"Mill: order {decision.MinSelections} cards in your graveyard, top first.")
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id == FormattableString.Invariant($"mill-order:{card.Value}"));

    private static bool IsEntryTriggerOrder(DecisionView decision) =>
        decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
        && decision.Prompt == "Order your entry triggers from bottom to top of the stack (last resolves first)."
        && decision.Options.Count >= 2 && decision.MinSelections == decision.Options.Count
        && decision.MaxSelections == decision.Options.Count
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id.StartsWith($"OnEnterBattlefield:{card}:", StringComparison.Ordinal));

    private static bool IsBeginningStepTriggerOrder(DecisionView decision) =>
        decision.Kind == DecisionKind.OrderCards && decision.RequiresOrdering
        && decision.Prompt == "Order your triggers from bottom to top of the stack (last resolves first)."
        && decision.Options.Count >= 2 && decision.MinSelections == decision.Options.Count
        && decision.MaxSelections == decision.Options.Count
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.Any(option => option.Id.StartsWith("OnTurnStart:", StringComparison.Ordinal)
            || option.Id.StartsWith("OnTurnEnd:", StringComparison.Ordinal))
        && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && !string.IsNullOrWhiteSpace(option.Label)
            && option.Id.Split(':') is [var trigger, var source, var sequence]
            && trigger is "OnEnterBattlefield" or "OnTurnStart" or "OnTurnEnd"
            && source == card.ToString()
            && long.TryParse(sequence, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture,
                out var ordinal) && ordinal >= 0
            && sequence == ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static bool IsCommanderReturn(DecisionView decision) => decision.Kind == DecisionKind.YesNo
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Prompt == "Put your commander into the command zone? (CR 903.9a)"
        && decision.Options is [
            { Id: "magic.commander.return", Label: "Return to command zone", Card: { IsValid: true } first, Enabled: true, Amount: 0, Group: null },
            { Id: DecisionOptions.Decline, Label: "Keep in the current zone", Card: { } second, Enabled: true, Amount: 0, Group: null }]
        && first == second;

    private static bool IsCommanderHandReplacement(DecisionView decision) => decision.Kind == DecisionKind.YesNo
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Prompt is ("Put your commander into the command zone instead of your hand? (CR 903.9b)"
            or "Put your chosen commander into the command zone instead of your hand? (CR 903.9b)")
        && decision.Options is [
            { Id: "magic.commander.replace-hand", Label: "Put into command zone instead", Card: { IsValid: true } first, Enabled: true, Amount: 0, Group: null },
            { Id: DecisionOptions.Decline, Label: "Put into owner's hand", Card: { } second, Enabled: true, Amount: 0, Group: null }]
        && first == second;

    private static bool IsCommandBeaconSelection(DecisionView decision) => decision.Kind == DecisionKind.ChooseCard
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Prompt == "Choose one of your commanders in the command zone."
        && decision.Options.Count >= 2
        && decision.Options.All(option => option is { Card.IsValid: true, Enabled: true, Amount: 0, Group: null })
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count;

    private static bool IsCommanderLibraryReplacement(DecisionView decision) => decision.Kind == DecisionKind.YesNo
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Prompt == "Put your commander into the command zone instead of your library? (CR 903.9b)"
        && decision.Options is [
            { Id: "magic.commander.replace-library", Label: "Put into command zone instead", Card: { IsValid: true } first, Enabled: true, Amount: 0, Group: null },
            { Id: DecisionOptions.Decline, Label: "Put on top of owner's library", Card: { } second, Enabled: true, Amount: 0, Group: null }]
        && first == second;

    private static bool IsChooseOneSingleSelection(DecisionView decision) => decision.Kind == DecisionKind.ChooseOne
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering;

    private static bool IsUnityLibraryLook(DecisionView decision)
    {
        if (!IsChooseOneSingleSelection(decision)
            || decision.Prompt != "You may reveal a creature card from these cards and put it into your hand. Put the rest on the bottom in a random order."
            || decision.Options.Count is < 2 or > 6
            || decision.Options[^1] is not { Id: DecisionOptions.Decline, Label: "Take no card", Card: null, Enabled: true, Amount: 0, Group: null })
            return false;
        var cards = new HashSet<CardInstanceId>();
        for (var index = 0; index < decision.Options.Count - 1; index++)
        {
            var option = decision.Options[index];
            if (option.Id != FormattableString.Invariant($"unity:{index + 1}") || string.IsNullOrWhiteSpace(option.Label)
                || option is not { Card: { IsValid: true } card, Amount: 0, Group: null } || !cards.Add(card)) return false;
        }
        return true;
    }

    private static bool IsScryOne(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryPrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryAfterPlacement(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryAfterPlacementPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryAfterPlacementPrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryAfterReturn(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryAfterReturnPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryAfterReturnPrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryAfterFirstStrike(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryAfterFirstStrikePrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryAfterFirstStrikePrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryAfterStatReduction(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryAfterStatReductionPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryAfterStatReductionPrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryAfterDestruction(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryAfterDestructionPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryAfterDestructionPrefix.Length
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryTwo(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryTwoPrefix, StringComparison.Ordinal) && decision.Prompt.Length > ScryTwoPrefix.Length;

    private static bool IsDrawScryTwo(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryTwoAfterDrawPrefix, StringComparison.Ordinal)
        && decision.Prompt.Length > ScryTwoAfterDrawPrefix.Length;

    private static bool HasScryTwoTwoCardPositions(DecisionView decision) => decision.Options is [{ Id: "keep-12", Label: "Keep 1, then 2 on top", Enabled: true, Card: { } keep12 },
            { Id: "keep-21", Label: "Keep 2, then 1 on top", Enabled: true, Card: { } keep21 },
            { Id: "split-12", Label: "Keep 1 on top; put 2 on bottom", Enabled: true, Card: { } split12 },
            { Id: "split-21", Label: "Keep 2 on top; put 1 on bottom", Enabled: true, Card: { } split21 },
            { Id: "bottom-12", Label: "Put 1, then 2 on bottom", Enabled: true, Card: { } bottom12 },
            { Id: "bottom-21", Label: "Put 2, then 1 on bottom", Enabled: true, Card: { } bottom21 }]
        && keep12 != keep21 && keep12 == split12 && keep21 == split21 && keep12 == bottom12 && keep21 == bottom21;

    private static bool HasScryOneFallbackPositions(DecisionView decision) => decision.Options
        is [{ Id: "top", Label: "Keep on top", Enabled: true, Card: { } top },
            { Id: "bottom", Label: "Put on bottom", Enabled: true, Card: { } bottom }] && top == bottom;

    private static bool IsScryTwoTwoCards(DecisionView decision) => IsScryTwo(decision)
        && HasScryTwoTwoCardPositions(decision);

    private static bool IsScryTwoSingleCard(DecisionView decision) => IsScryTwo(decision)
        && HasScryOneFallbackPositions(decision);

    private static bool IsDrawScryTwoTwoCards(DecisionView decision) => IsDrawScryTwo(decision)
        && HasScryTwoTwoCardPositions(decision);

    private static bool IsDrawScryTwoSingleCard(DecisionView decision) => IsDrawScryTwo(decision)
        && HasScryOneFallbackPositions(decision);

    private static bool IsScryTwoBeforeDrawLife(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ScryTwoBeforeDrawLifePrefix, StringComparison.Ordinal)
        && decision.Prompt.Length > ScryTwoBeforeDrawLifePrefix.Length;

    private static bool IsScryTwoBeforeDrawLifeTwoCards(DecisionView decision) => IsScryTwoBeforeDrawLife(decision)
        && HasScryTwoTwoCardPositions(decision);

    private static bool IsScryTwoBeforeDrawLifeSingleCard(DecisionView decision) => IsScryTwoBeforeDrawLife(decision)
        && HasScryOneFallbackPositions(decision);

    private static bool HasSurveilOnePositions(DecisionView decision) => decision.Options
        is [{ Id: "top", Label: "Keep on top", Enabled: true, Card: { } top },
            { Id: "graveyard", Label: "Put into graveyard", Enabled: true, Card: { } graveyard }]
        && top == graveyard;

    private static bool IsSurveilOne(DecisionView decision, string prefix = SurveilOnePrefix) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(prefix, StringComparison.Ordinal) && decision.Prompt.Length > prefix.Length
        && HasSurveilOnePositions(decision);

    private static bool IsExplore(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt.StartsWith(ExplorePrefix, StringComparison.Ordinal) && decision.Prompt.Length > ExplorePrefix.Length
        && HasSurveilOnePositions(decision);

    private static bool IsSelfMillTwo(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt == SelfMillTwoPrompt
        && decision.Options is [{ Id: "first-top", Label: "Put card 1 above card 2", Enabled: true, Card: { } first },
            { Id: "second-top", Label: "Put card 2 above card 1", Enabled: true, Card: { } second }]
        && first != second;

    private static IEnumerable<int[]> LibraryPositionPermutations(int[] positions)
    {
        if (positions.Length == 0) { yield return []; yield break; }
        foreach (var first in positions)
            foreach (var rest in LibraryPositionPermutations(positions.Where(position => position != first).ToArray()))
                yield return new[] { first }.Concat(rest).ToArray();
    }

    static partial void GameLibraryPick(DecisionView decision, ref bool pick) => pick |= TryLibraryPick(decision, out _, out _);

    private static bool TryLibraryPick(DecisionView decision, out string key, out int prefixLength)
    {
        key = string.Empty;
        prefixLength = 0;
        if (!IsChooseOneSingleSelection(decision)) return false;
        var printed = decision.Prompt.StartsWith(LookTwoPrefix, StringComparison.Ordinal) ? 2
            : decision.Prompt.StartsWith(LookThreePrefix, StringComparison.Ordinal) ? 3
            : decision.Prompt.StartsWith(LookFourPrefix, StringComparison.Ordinal) ? 4 : 0;
        var prefix = printed switch { 2 => LookTwoPrefix, 3 => LookThreePrefix, _ => LookFourPrefix };
        var count = decision.Options.Count switch { 2 => 2, 6 => 3, 24 => 4, _ => 0 };
        if (printed == 0 || count == 0 || count > printed || decision.Prompt.Length <= prefix.Length) return false;
        var graveyard = decision.Options[0].Id is { } firstId && firstId.StartsWith("hand-1-graveyard-", StringComparison.Ordinal);
        if (graveyard && (printed != 3 || !HasIndexedLibraryNames(decision.Prompt.AsSpan(prefix.Length), count))) return false;
        var destination = graveyard ? "graveyard" : "bottom";
        var placement = graveyard ? "into graveyard" : "on bottom";
        // Validate the complete bounded signature only, not card rules or hidden characteristics.
        var positions = new Dictionary<int, CardInstanceId>();
        var index = 0;
        foreach (var order in LibraryPositionPermutations(Enumerable.Range(1, count).ToArray()))
        {
            var option = decision.Options[index++];
            if (!option.Enabled || option.Card is not { } card
                || (graveyard && (!card.IsValid || option.Amount != 0 || option.Group is not null))
                || option.Id != $"hand-{order[0]}-{destination}-{string.Concat(order.Skip(1))}"
                || option.Label != $"Take card {order[0]}; put {string.Join(", ", order.Skip(1))} {placement} (top to bottom)") return false;
            if (positions.TryGetValue(order[0], out var previous) && previous != card) return false;
            positions[order[0]] = card;
        }
        if (positions.Values.Distinct().Count() != count) return false;
        key = graveyard ? "match.decision.library_pick_graveyard" : "match.decision.library_pick_bottom";
        prefixLength = prefix.Length;
        return true;
    }

    private static bool HasIndexedLibraryNames(ReadOnlySpan<char> names, int count)
    {
        const string first = "1 — ";
        if (!names.StartsWith(first, StringComparison.Ordinal)) return false;
        names = names[first.Length..];
        // Check the position delimiters but never interpret or reformat the private card names.
        for (var position = 2; position <= count; position++)
        {
            var marker = $"; {position} — ";
            var index = names.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0 || names[..index].Trim().IsEmpty) return false;
            names = names[(index + marker.Length)..];
        }
        return !names.Trim().IsEmpty && !names.Contains($"; {count + 1} — ", StringComparison.Ordinal);
    }

    // Return, reanimation and library-top triggers share this targeting question on the wire.
    private static bool IsEntryReturnTarget(DecisionView decision) => decision.Kind == DecisionKind.ChooseTarget
        && decision.Prompt == "Choose a card in your graveyard for this triggered ability."
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.Count > 0 && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && option.Id == "target:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count;

    private static bool IsOptionalEntryReturn(DecisionView decision) => decision.Kind == DecisionKind.ChooseOne
        && decision.Prompt == "Return the targeted card to your hand?"
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.SequenceEqual(new[] { new DecisionOption("yes", "Return it."), new DecisionOption("no", "Leave it in the graveyard.") });

    private static bool IsSingleCardEntryTarget(DecisionView decision) => decision.Kind == DecisionKind.ChooseTarget
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.Count > 0 && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && option.Id == "target:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count;

    private static bool IsOptionalEntryDestruction(DecisionView decision) => decision.Kind == DecisionKind.ChooseOne
        && decision.Prompt == "Destroy the targeted permanent?"
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.SequenceEqual(new[] { new DecisionOption("yes", "Destroy it."), new DecisionOption("no", "Leave it on the battlefield.") });


    private static bool IsEntryPlayerTarget(DecisionView decision) => decision.Kind == DecisionKind.ChooseTarget
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.Count > 0 && decision.Options.All(option => option.Enabled && option.Card is null
            && option.Amount == 0 && option.Group is null && option.Id is { } id && id.StartsWith("player:", StringComparison.Ordinal)
            && int.TryParse(option.Id.AsSpan("player:".Length), System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var seat)
            && option.Id == "player:" + seat.ToString(System.Globalization.CultureInfo.InvariantCulture))
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count;

    private static bool IsEntryLandReturn(DecisionView decision) => decision.Kind == DecisionKind.ChooseCard
        && decision.Prompt == "Choose a land you control to return to its owner's hand."
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.Count > 0 && decision.Options.All(option => option.Enabled && option.Amount == 0 && option.Group is null
            && option.Card is { IsValid: true } card && option.Id == "land:" + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count;

    private static bool IsOptionalEntryBounce(DecisionView decision) => decision.Kind == DecisionKind.ChooseOne
        && decision.Prompt == "Return the targeted permanent to its owner's hand?"
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Options.SequenceEqual(new[] { new DecisionOption("yes", "Return it."), new DecisionOption("no", "Leave it on the battlefield.") });

    private static string? EntryLandPaymentSymbol(string id) => id switch
    {
        "pay:mana:White=1" => "{W}", "pay:mana:Blue=1" => "{U}", "pay:mana:Black=1" => "{B}",
        "pay:mana:Red=1" => "{R}", "pay:mana:Green=1" => "{G}", "pay:mana:Colorless=1" => "{C}",
        _ => null,
    };

    private static bool IsEntryLandPayment(DecisionView decision) => decision.Kind == DecisionKind.PayMana
        && decision.Prompt == "Pay {1}, or sacrifice this land." && !decision.RequiresOrdering
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && decision.Options is { Count: >= 1 and <= 7 }
        && decision.Options.All(option => option is { Enabled: true, Card: null, Group: null, Amount: 0 }
            && (option.Id == DecisionOptions.Decline ? option.Label == "Sacrifice this land instead" : EntryLandPaymentSymbol(option.Id) is not null))
        && decision.Options[^1].Id == DecisionOptions.Decline
        && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count;

    private static bool IsSpellbombDrawPayment(DecisionView decision) => decision.Kind == DecisionKind.PayMana
        && decision.Prompt == "You may pay {B} to draw a card." && !decision.RequiresOrdering
        && decision.MinSelections == 1 && decision.MaxSelections == 1
        && decision.Options is { Count: 1 or 2 }
        && decision.Options[^1] is { Id: DecisionOptions.Decline, Label: "Do not pay; do not draw",
            Enabled: true, Card: null, Group: null, Amount: 0 }
        && (decision.Options.Count == 1 || decision.Options[0] is { Id: "pay:", Label: "Zahlen",
            Enabled: true, Card: null, Group: null, Amount: 0 });

    private static bool IsRelicGraveyardChoice(DecisionView decision) => decision.Kind == DecisionKind.ChooseCard
        && decision.Prompt == "Choose a card in your graveyard to exile." && !decision.RequiresOrdering
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && decision.Options.Count > 0
        && decision.Options.All(option => option is { Enabled: true, Group: null, Amount: 0, Card: { IsValid: true } card }
            && !string.IsNullOrWhiteSpace(option.Label) && option.Id == FormattableString.Invariant($"relic-exile:{card.Value}"))
        && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count;

    private static bool IsEntryDamageTarget(DecisionView decision, string prompt) => decision.Kind == DecisionKind.ChooseTarget
        && decision.MinSelections == 1 && decision.MaxSelections == 1 && !decision.RequiresOrdering
        && decision.Prompt == prompt
        && decision.Options.Count > 0 && decision.Options.Select(option => option.Id).Distinct(StringComparer.Ordinal).Count() == decision.Options.Count
        && decision.Options.All(option => option is { Id: { } id, Enabled: true, Amount: 0, Group: null }
            && (option.Card is { IsValid: true } card ? id == FormattableString.Invariant($"target:{card.Value}")
                : option.Card is null && id.StartsWith("player:", StringComparison.Ordinal) && TryCanonicalOpeningCount(id[7..], out _)));

    private static bool IsGraveyardTopResolution(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt == "Put the targeted card on top of your library?"
        && decision.Options.All(option => option is { Card: null, Enabled: true, Amount: 0, Group: null })
        && (decision.Options is [{ Id: "yes", Label: "Put it on top of your library." }, { Id: "no", Label: "Leave it in the graveyard." }]
            or [{ Id: "yes", Label: "Put it on top of your library." }, { Id: "no", Label: "Leave it in the graveyard." },
                { Id: "command-zone", Label: "Put into command zone instead" }]);

    private static bool IsOptionalCreatureTap(DecisionView decision) => IsChooseOneSingleSelection(decision)
        && decision.Prompt == "Tap the targeted creature?"
        && decision.Options is [
            { Id: "yes", Label: "Tap it.", Card: null, Enabled: true, Amount: 0, Group: null },
            { Id: "no", Label: "Do not tap it.", Card: null, Enabled: true, Amount: 0, Group: null }];

    static partial void GamePrompt(DecisionView decision, Func<string, object[], string> text, ref string? label) =>
        label ??= MagicPrompt(decision, text);

    static partial void GameOption(DecisionView decision, DecisionOption option, Func<string, object[], string> text, ref string? label) =>
        label ??= MagicOption(decision, option, text);

    private static string? MagicPrompt(DecisionView decision, Func<string, object[], string> text)
    {
        if (IsChooseOneSingleSelection(decision) && decision.Prompt == "Choose the defending player for this combat.")
            return text("match.decision.choose_combat_defender.prompt", []);
        if (IsUnityLibraryLook(decision)) return text("match.decision.unity_library.prompt", []);
        if (IsEntryLandPayment(decision)) return text("match.decision.entry_land_payment.prompt", ["{1}"]);
        if (IsSpellbombDrawPayment(decision)) return text("match.decision.spellbomb_draw_payment.prompt", ["{B}"]);
        if (IsRelicGraveyardChoice(decision)) return text("match.decision.relic_graveyard_exile.prompt", []);
        if (HandLibraryTopPromptKey(decision) is { } handLibraryTopKey) return text(handLibraryTopKey, []);
        if (IsArtifactGraveyardSearchOrder(decision)) return text("match.decision.entry_search.order.artifacts_graveyard", []);
        if (TryEntryLibrarySearch(decision, out var searchSubject, out var selecting))
            return text("match.decision.entry_search." + (selecting ? "select." : "may.") + searchSubject, []);
        if (TryEntryScry(decision, out var scryCount, out var scryCards)) return text("match.decision.entry_scry.prompt", [scryCount, scryCards]);
        if (TryEntryScry(decision, out _, out var activatedScryCard, activated: true))
            return text("match.decision.scry_one_after_move.prompt", [activatedScryCard["1 — ".Length..]]);
        if (IsEntryReturnTarget(decision)) return text("match.decision.entry_return.target_prompt", []);
        if (IsOptionalEntryReturn(decision)) return text("match.decision.entry_return.optional_prompt", []);
        if (IsOptionalEntryDestruction(decision)) return text("match.decision.entry_destruction.optional_prompt", []);
        if (IsSingleCardEntryTarget(decision))
        {
            if (decision.Prompt == "Choose a permanent for this triggered ability.")
                return text("match.decision.entry_destruction.target_prompt", []);
            if (decision.Prompt == "Choose a permanent to return to its owner's hand for this triggered ability.")
                return text("match.decision.entry_bounce.target_prompt", []);
            if (decision.Prompt == "Choose a creature as the target of this triggered ability.")
                return text("match.decision.entry_combat_land.target_prompt", []);
            if (decision.Prompt == "Choose a card in a graveyard to exile for this triggered ability.")
                return text("match.decision.entry_graveyard_card_exile.target_prompt", []);
        }
        if (IsEntryPlayerTarget(decision))
        {
            if (decision.Prompt == "Choose a player to lose 1 life for this triggered ability.")
                return text("match.decision.entry_player_life.target_prompt", []);
            if (decision.Prompt == "Choose a player whose graveyard this triggered ability will exile.")
                return text("match.decision.entry_graveyard_exile.target_prompt", []);
            if (decision.Prompt == "Choose an opponent to take 1 damage from this triggered ability.")
                return text("match.decision.entry_opponent_damage.target_prompt", []);
            if (decision.Prompt == "Choose a player to lose life for this triggered ability.")
                return text("match.decision.entry_life_loss_target.prompt", []);
            if (decision.Prompt == "Choose an opponent to discard a card for this triggered ability.")
                return text("match.decision.entry_opponent_discard_target.prompt", []);
            if (decision.Prompt == "Choose a player to mill cards for this triggered ability.")
                return text("match.decision.entry_player_mill_target.prompt", []);
        }
        if (IsEntryLandReturn(decision)) return text("match.decision.entry_bounce.land_return_prompt", []);
        if (IsOptionalEntryBounce(decision)) return text("match.decision.entry_bounce.optional_prompt", []);
        if (IsEntryDamageTarget(decision, "Choose a target for this triggered ability to deal 2 damage to."))
            return text("match.decision.raid_damage_target.prompt", []);
        if (IsEntryDamageTarget(decision, "Choose a target for this triggered ability to deal 1 damage to."))
            return text("match.decision.entry_one_damage_target.prompt", []);
        if (IsGraveyardTopResolution(decision)) return text("match.decision.entry_graveyard_library_top.prompt", []);
        if (IsOptionalCreatureTap(decision)) return text("match.decision.optional_creature_tap.prompt", []);
        if (TryDividedDamage(decision, out _)) return text("match.decision.divided_damage.prompt", []);
        if (TryOpeningDeclaration(decision, out var cards, out var paid))
            return text("match.decision.opening.prompt", [cards, paid]);
        if (TryOpeningBottom(decision, out var remaining))
            return text("match.decision.opening.bottom_prompt", [remaining]);
        if (IsLegendRule(decision)) return text("match.decision.legend.prompt", []);
        if (IsExactDiscard(decision, "Cleanup: discard exactly ")) return text("match.decision.cleanup_discard.prompt", [decision.MinSelections]);
        if (IsExactDiscard(decision, "Discard exactly ") || IsLegacySelfDiscard(decision)) return text("match.decision.spell_discard.prompt", [decision.MinSelections]);
        if (IsEntryRummage(decision)) return text("match.decision.entry_rummage.prompt", []);
        if (IsTargetPlayerMill(decision)) return text("match.decision.target_player_mill.prompt", [decision.MinSelections]);
        if (IsSbaGraveyardOrder(decision)) return text("match.decision.sba_graveyard_order.prompt", [decision.MinSelections]);
        if (IsEntryTriggerOrder(decision)) return text("match.decision.entry_trigger_order.prompt", []);
        if (IsBeginningStepTriggerOrder(decision)) return text("match.decision.trigger_order.prompt", []);
        if (IsCommanderReturn(decision)) return text("match.decision.commander_return.prompt", []);
        if (IsCommandBeaconSelection(decision)) return text("match.decision.command_beacon.select", []);
        if (IsCommanderHandReplacement(decision)) return text("match.decision.commander_hand_replacement.prompt", []);
        if (IsCommanderLibraryReplacement(decision)) return text("match.decision.commander_library_replacement.prompt", []);
        if (decision.Kind == DecisionKind.ChooseCard && decision.MinSelections == 0 && decision.MaxSelections == 1
            && !decision.RequiresOrdering
            && decision.Options.Count > 0 && decision.Options.All(option => option.Enabled && option.Card is { IsValid: true } card
                && option.Id == card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture))
            && decision.Options.Select(option => option.Card).Distinct().Count() == decision.Options.Count)
        {
            if (decision.Prompt == "You may put a land card from your hand onto the battlefield.")
                return text("match.decision.optional_land.prompt", []);
            if (decision.Prompt == "You may put a basic land card from your hand onto the battlefield tapped.")
                return text("match.decision.optional_basic_land_tapped.prompt", []);
        }
        if (TryLibraryPick(decision, out var libraryKey, out var libraryPrefixLength))
            return text(libraryKey + ".prompt", [decision.Prompt[libraryPrefixLength..]]);
        if (IsSelfMillTwo(decision)) return text("match.decision.self_mill_two.prompt", []);
        if (IsScryOne(decision)) return text("match.decision.scry_one.prompt", [decision.Prompt[ScryPrefix.Length..]]);
        if (IsScryAfterPlacement(decision)) return text("match.decision.scry_one_after_move.prompt", [decision.Prompt[ScryAfterPlacementPrefix.Length..]]);
        if (IsScryAfterReturn(decision)) return text("match.decision.scry_one_after_move.prompt", [decision.Prompt[ScryAfterReturnPrefix.Length..]]);
        if (IsScryAfterFirstStrike(decision)) return text("match.decision.scry_one_after_move.prompt", [decision.Prompt[ScryAfterFirstStrikePrefix.Length..]]);
        if (IsScryAfterStatReduction(decision)) return text("match.decision.scry_one_after_move.prompt", [decision.Prompt[ScryAfterStatReductionPrefix.Length..]]);
        if (IsScryAfterDestruction(decision)) return text("match.decision.scry_one_after_move.prompt", [decision.Prompt[ScryAfterDestructionPrefix.Length..]]);
        if (IsSurveilOne(decision)) return text("match.decision.surveil_one.prompt", [decision.Prompt[SurveilOnePrefix.Length..]]);
        if (IsSurveilOne(decision, EntrySurveilOnePrefix)) return text("match.decision.entry_surveil_one.prompt", [decision.Prompt[EntrySurveilOnePrefix.Length..]]);
        if (IsSurveilOne(decision, ActivatedSurveilOnePrefix)) return text("match.decision.entry_surveil_one.prompt", [decision.Prompt[ActivatedSurveilOnePrefix.Length..]]);
        if (IsExplore(decision)) return text("match.decision.explore.prompt", [decision.Prompt[ExplorePrefix.Length..]]);
        if (IsScryTwoTwoCards(decision) || IsScryTwoSingleCard(decision))
            return text("match.decision.scry_two.prompt", [decision.Prompt[ScryTwoPrefix.Length..]]);
        if (IsDrawScryTwoTwoCards(decision) || IsDrawScryTwoSingleCard(decision))
            return text("match.decision.draw_scry_two.prompt", [decision.Prompt[ScryTwoAfterDrawPrefix.Length..]]);
        if (IsScryTwoBeforeDrawLifeTwoCards(decision) || IsScryTwoBeforeDrawLifeSingleCard(decision))
            return text("match.decision.scry_two_draw_life.prompt", [decision.Prompt[ScryTwoBeforeDrawLifePrefix.Length..]]);
        return null;
    }

    private static string? MagicOption(DecisionView decision, DecisionOption option, Func<string, object[], string> text)
    {
        if (option.Id == DecisionOptions.Decline && IsUnityLibraryLook(decision) && decision.Options.Contains(option))
            return text("match.decision.unity_library.decline", []);
        if (IsEntryLandPayment(decision) && decision.Options.Contains(option))
            return option.Id == DecisionOptions.Decline ? text("match.decision.entry_land_payment.decline", [])
                : text("match.decision.entry_land_payment.pay", [EntryLandPaymentSymbol(option.Id)!]);
        if (IsSpellbombDrawPayment(decision) && decision.Options.Contains(option))
            return option.Id == DecisionOptions.Decline ? text("match.decision.spellbomb_draw_payment.decline", [])
                : text("match.decision.spellbomb_draw_payment.pay", ["{B}"]);
        if (TryEntryLibrarySearch(decision, out _, out var selecting) && !selecting && decision.Options.Contains(option))
            return text("match.decision.entry_search." + option.Id, []);
        if ((TryEntryScry(decision, out _, out _) || TryEntryScry(decision, out _, out _, activated: true))
            && decision.Options.Contains(option)) return EntryScryOption(option, text);
        if (IsOptionalEntryReturn(decision) && decision.Options.Contains(option))
            return text("match.decision.entry_return." + option.Id, []);
        if (IsOptionalEntryDestruction(decision) && decision.Options.Contains(option))
            return text("match.decision.entry_destruction." + option.Id, []);
        if (IsOptionalEntryBounce(decision) && decision.Options.Contains(option))
            return text("match.decision.entry_bounce." + option.Id, []);
        if (IsGraveyardTopResolution(decision) && decision.Options.Contains(option))
            return text("match.decision.entry_graveyard_library_top." + option.Id, []);
        if (IsOptionalCreatureTap(decision) && decision.Options.Contains(option))
            return text("match.decision.optional_creature_tap." + option.Id, []);
        if (TryDividedDamage(decision, out var count) && decision.Options.Contains(option))
            return text("match.decision.divided_damage.option", [2 / count, count]);
        if (TryOpeningDeclaration(decision, out _, out _) && decision.Options.Contains(option))
            return text("match.decision.opening." + option.Id, []);
        if (IsLegendRule(decision) && decision.Options.Contains(option))
            return text("match.decision.legend.keep", [option.Label]);
        if (IsCommanderReturn(decision) && decision.Options.Contains(option))
            return text("match.decision.commander_return." + (option.Id == "magic.commander.return" ? "return" : "keep"), []);
        if (IsCommanderHandReplacement(decision) && decision.Options.Contains(option))
            return text("match.decision.commander_hand_replacement." + (option.Id == "magic.commander.replace-hand" ? "replace" : "hand"), []);
        if (IsCommanderLibraryReplacement(decision) && decision.Options.Contains(option))
            return text("match.decision.commander_library_replacement." + (option.Id == "magic.commander.replace-library" ? "replace" : "library"), []);
        if (TryLibraryPick(decision, out var libraryKey, out _) && decision.Options.Contains(option))
            return text(libraryKey + ".option", [option.Id["hand-".Length] - '0',
                string.Join(", ", option.Id[(option.Id.LastIndexOf('-') + 1)..].Select(position => position - '0'))]);
        if (IsSelfMillTwo(decision) && decision.Options.Contains(option))
            return text("match.decision.self_mill_two." + (option.Id == "first-top" ? "first" : "second"), []);
        if ((IsScryOne(decision) || IsScryAfterPlacement(decision) || IsScryAfterReturn(decision) || IsScryAfterFirstStrike(decision)
            || IsScryAfterStatReduction(decision) || IsScryAfterDestruction(decision)) && decision.Options.Contains(option))
            return text("match.decision.scry_one." + option.Id, []);
        if ((IsSurveilOne(decision) || IsSurveilOne(decision, EntrySurveilOnePrefix)
            || IsSurveilOne(decision, ActivatedSurveilOnePrefix) || IsExplore(decision)) && decision.Options.Contains(option))
            return text("match.decision.surveil_one." + option.Id, []);
        if ((IsScryTwoTwoCards(decision) || IsDrawScryTwoTwoCards(decision) || IsScryTwoBeforeDrawLifeTwoCards(decision)) && decision.Options.Contains(option))
            return text("match.decision.scry_two." + option.Id, []);
        if ((IsScryTwoSingleCard(decision) || IsDrawScryTwoSingleCard(decision) || IsScryTwoBeforeDrawLifeSingleCard(decision)) && decision.Options.Contains(option))
            return text("match.decision.scry_one." + option.Id, []);
        return null;
    }
}
