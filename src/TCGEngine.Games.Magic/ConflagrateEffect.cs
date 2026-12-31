// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast Conflagrate, discard X cards. Conflagrate
/// deals X damage divided as you choose among any number of target creatures
/// and/or players. Flashback {R}{R}, Discard X cards." (Conflagrate): the
/// discard count is the announced X, paid through the chosen cost cards with
/// the own-choice marker (the jump-start/retrace pattern generalized to a
/// variable count), for both the main cast and the flashback cast. The
/// damage itself rides the DividedX process.
/// </summary>
internal static class ConflagrateRecipe
{
    internal const string Choice = "magic.conflagrate";
    internal const string Text =
        "Conflagrate deals X damage divided as you choose among any number of target creatures and/or players.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Text)
        && Flashback.DiscardsX(definition)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>The discard-X additional cost: exactly the announced X distinct other hand cards.</summary>
    internal static string? DiscardError(MatchState state, PlayerId player, CardInstanceId source,
        IReadOnlyList<string>? modes, IReadOnlyList<CardInstanceId> chosen)
    {
        if (!XValue.TryRead(modes, out var x))
            return "Conflagrate requires announcing X before paying its discard cost.";
        if (chosen.Count != x || chosen.Distinct().Count() != chosen.Count || chosen.Contains(source))
            return "Discard exactly X distinct other cards as Conflagrate's additional cost.";
        foreach (var id in chosen)
        {
            var card = state.Cards.TryGet(id);
            if (card is null || card.Zone != ZoneId.Of(ZoneKind.Hand, player) || card.Controller != player)
                return "Every card discarded for Conflagrate must be in your hand.";
        }
        return null;
    }

    /// <summary>Every combination of <paramref name="count"/> distinct cards from <paramref name="items"/>, in order.</summary>
    internal static IEnumerable<CardInstanceId[]> Combinations(CardInstanceId[] items, int count)
    {
        if (count <= 0) { yield return []; yield break; }
        for (var i = 0; i <= items.Length - count; i++)
            foreach (var rest in Combinations(items[(i + 1)..], count - 1))
                yield return [items[i], .. rest];
    }
}
