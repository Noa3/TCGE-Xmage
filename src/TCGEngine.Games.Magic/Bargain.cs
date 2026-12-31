// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Bargain (CR 702.166): "You may sacrifice an artifact, enchantment, or token as you cast this spell." A bargained cast carries the
/// kicker choice (so "If this spell was bargained, ..." and "When ~ enters, if it was bargained, ..." read and resolve through the
/// kicker readers, Kicker.Tag marking the permanent) plus magic.bargain, which prices no mana; the sacrificed permanent is the
/// cast's chosen cost card, paid with the casting costs.
/// </summary>
internal static partial class Bargain
{
    internal const string Choice = "magic.bargain";

    [GeneratedRegex(@"\ABargain(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Contains("Bargain", StringComparison.Ordinal) && definition.OracleText.Split('$').Any(IsLine);

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;
}

public sealed partial class MagicRules
{
    private static bool IsBargainVictim(MatchState state, PlayerId player, CardInstanceId source, CardInstanceId id) =>
        id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller == player
        && (card.IsToken || HasCurrentType(state, id, MagicCardTypes.Artifact) || HasCurrentType(state, id, MagicCardTypes.Enchantment));

    private static string? BargainError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen is [var victim] && IsBargainVictim(state, player, source, victim)
            ? null : "Bargain sacrifices one artifact, enchantment or token you control.";

    // A bargained variant beside every plain cast offer: one per permanent that can be sacrificed.
    private IEnumerable<LegalAction> WithBargainOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0, ChosenCostCards.Count: 0 } play || state.Cards.TryGet(play.Card) is null
                || !Bargain.Has(state.Cards.GetDefinition(play.Card))) continue;
            foreach (var victim in state.Battlefields.Where(card => IsBargainVictim(state, play.Player, play.Card, card.Id)).Select(card => card.Id).ToArray())
            {
                var bargained = play with { ChosenModes = [Kicker.Choice, Bargain.Choice], ChosenCostCards = [victim] };
                if (Validate(state, bargained).Accepted)
                    yield return offer with { Action = bargained, Label = offer.Label + $" (bargain: {state.Cards.GetDefinition(victim).Name})" };
            }
        }
    }

    private bool PayBargainSacrifice(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Bargain.IsChosen(entry.Resolution.ChosenModes)) return false;
        var victims = cards.Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }).ToArray();
        if (victims.Length > 0) Sacrifices.Together(runtime, victims);
        return true;
    }
}
