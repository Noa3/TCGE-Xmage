// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As this land enters, you may pay N life. If you don't, it enters tapped." (shock lands and their relatives, CR 614.12).
/// </summary>
/// <remarks>
/// The choice belongs to every way the permanent can enter, not only to playing it: a fetched Watery Grave asks too. The
/// engine moves cards without a mid-move question, so the permanent enters untapped and its controller answers before
/// anything else can happen (pending decisions block every other action and hold waiting triggers back). Declining taps it
/// without a tap event, as if it had entered tapped. A permanent that enters tapped anyway asks nothing, and a controller
/// who cannot pay (CR 119.4) leaves it tapped.
/// </remarks>
internal static partial class AsEntersLifePayment
{
    internal const string Prefix = "magic.as-enters-life:";
    internal const string PayOption = "pay-life";

    [GeneratedRegex(@"\AAs (?<who>.+?) enters(?: the battlefield)?, you may pay (?<n>\d+) life\. If you don't, (?<it>.+?) enters(?: the battlefield)? tapped\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    /// <summary>The life to pay when this sentence is the printed clause for this card, otherwise null.</summary>
    internal static int? Read(string name, IReadOnlyList<string> types, string line)
    {
        if (Clause().Match(line.Trim()) is not { Success: true } match
            || !int.TryParse(match.Groups["n"].Value, out var life) || life <= 0) return null;
        var land = types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase);
        bool Names(string who) => who == name || land && who == "this land";
        var it = match.Groups["it"].Value;
        return Names(match.Groups["who"].Value) && (it == "it" || Names(it)) ? life : null;
    }

    internal static int? LifeOf(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(line => Read(definition.Name, definition.Types, line)).FirstOrDefault(life => life is not null);

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value;

    private static string Prompt(string name, int life) =>
        FormattableString.Invariant($"{name} is entering: pay {life} life, or it enters tapped.");

    private static DecisionOption[] Options(CardInstanceId card, int life) =>
    [
        new(PayOption, FormattableString.Invariant($"Pay {life} life"), card),
        new(DecisionOptions.Decline, "It enters tapped", card),
    ];

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false, IsTapped: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (LifeOf(definition) is not { } life) return;
        if (!state.TryGetPlayer(card.Controller, out var player) || player.HasLost || player.Life < life)
        {
            card.IsTapped = true;
            runtime.Log($"{definition.Name} enters tapped: {card.Controller} cannot pay {life} life.");
            return;
        }
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name, life), Options(id, life), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out int life)
    {
        life = 0;
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..]
            || request.AbilityId != KeyFor(id) || state.Cards.TryGet(id) is not { IsFaceDown: false, IsTapped: false } card
            || card.Zone.Kind != ZoneKind.Battlefield || card.Controller != request.Player
            || LifeOf(state.Cards.GetDefinition(id)) is not { } printed) return null;
        life = printed;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out var life) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name, life)
            || !request.Options.SequenceEqual(Options(card.Id, life)))
            return DecisionValidation.Fail("That entry life payment is no longer available.");
        if (answer.SelectedOptionIds is [PayOption]
            && (!state.TryGetPlayer(request.Player, out var payer) || payer.HasLost || payer.Life < life))
            return DecisionValidation.Fail(FormattableString.Invariant($"You cannot pay {life} life."));
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request, out var life)!;
        if (answer.SelectedOptionIds is [PayOption])
        {
            runtime.LoseLife(request.Player, life);
            runtime.Log($"{request.Player} pays {life} life; {state.Cards.GetDefinition(card.Id).Name} stays untapped.");
        }
        else
        {
            card.IsTapped = true;
            runtime.Log($"{state.Cards.GetDefinition(card.Id).Name} enters tapped.");
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
