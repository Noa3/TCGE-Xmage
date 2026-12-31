// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As this land enters, you may reveal a Forest or Plains card from your hand. If you don't, it enters tapped." and the
/// creature-type form ("... reveal a Treefolk card from your hand ...", CR 614.12).
/// </summary>
/// <remarks>
/// Same timing as <see cref="AsEntersLifePayment"/>: the permanent enters untapped and its controller answers before
/// anything else can happen. Each eligible card in hand is one option, so the revealed card is a real card that is still in
/// that hand; declining (or holding no eligible card) taps it without a tap event, as if it had entered tapped.
/// </remarks>
internal static partial class AsEntersReveal
{
    internal const string Prefix = "magic.as-enters-reveal:";

    private static readonly string[] BasicTypes =
        [MagicBasicLands.Plains, MagicBasicLands.Island, MagicBasicLands.Swamp, MagicBasicLands.Mountain, MagicBasicLands.Forest];

    [GeneratedRegex(@"\AAs (?<who>.+?) enters(?: the battlefield)?, you may reveal an? (?<a>[A-Z][a-z]+)(?: or (?<b>[A-Z][a-z]+))? card from your hand\. If you don't,? (?<it>.+?) enters(?: the battlefield)? tapped\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    // "... enters tapped unless you revealed a Dragon card this way or you control a Dragon."
    // (Temple of the Dragon Queen): the same reveal, untapped also when the kind is already controlled.
    [GeneratedRegex(@"\AAs (?<who>.+?) enters(?: the battlefield)?, you may reveal an? (?<a>[A-Z][a-z]+) card from your hand\. (?<it>.+?) enters(?: the battlefield)? tapped unless you revealed an? (?<b>[A-Z][a-z]+) card this way or you control an? (?<c>[A-Z][a-z]+)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex ControlClause();

    /// <summary>The revealable subtypes when this sentence is the printed clause for this card, otherwise null.</summary>
    internal static string[]? Read(string name, IReadOnlyList<string> types, string line)
    {
        var clause = line.Trim();
        var land = types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase);
        bool Names(string who) => who == name || land && (who == "this land" || who == "This land");
        if (ControlClause().Match(clause) is { Success: true } control)
        {
            if (!Names(control.Groups["who"].Value) || !Names(control.Groups["it"].Value)) return null;
            var kind = control.Groups["a"].Value;
            if (control.Groups["b"].Value != kind || control.Groups["c"].Value != kind
                || !CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(kind))) return null;
            return [kind];
        }
        if (Clause().Match(clause) is not { Success: true } match) return null;
        var it = match.Groups["it"].Value;
        if (!Names(match.Groups["who"].Value) || it != "it" && !Names(it)) return null;
        string[] kinds = match.Groups["b"].Success ? [match.Groups["a"].Value, match.Groups["b"].Value] : [match.Groups["a"].Value];
        // Either two basic land types, or one creature type.
        if (kinds.Length == 2 ? !kinds.All(kind => BasicTypes.Contains(kind, StringComparer.Ordinal)) || kinds[0] == kinds[1]
            : !CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(kinds[0]))) return null;
        return kinds;
    }

    /// <summary>The kind already-controlled clause ("... or you control a Dragon") when this card prints it, otherwise null.</summary>
    internal static string? ControlKindOf(CardDefinition definition)
    {
        foreach (var line in definition.OracleText.Split('$'))
        {
            var match = ControlClause().Match(line.Trim());
            if (match.Success && match.Groups["a"].Value == match.Groups["b"].Value
                && match.Groups["b"].Value == match.Groups["c"].Value)
                return match.Groups["a"].Value;
        }
        return null;
    }

    internal static string[]? KindsOf(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(line => Read(definition.Name, definition.Types, line)).FirstOrDefault(kinds => kinds is not null);

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static bool Matches(CardDefinition card, string kind) => BasicTypes.Contains(kind, StringComparer.Ordinal)
        ? MagicRules.HasLandSubtype(card, kind)
        : CountSubtypePermanents.HasSubtype(card, kind);

    private static CardInstanceId[] Eligible(MatchState state, PlayerId player, string[] kinds) =>
        state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order
            .Where(id => state.Cards.TryGet(id) is { } card && kinds.Any(kind => Matches(state.Cards.GetDefinition(card.Id), kind)))
            .ToArray();

    private static string Prompt(string name, string[] kinds) =>
        $"{name} is entering: reveal a {string.Join(" or ", kinds)} card from your hand, or it enters tapped.";

    private static DecisionOption[] Options(MatchState state, CardInstanceId[] eligible) =>
    [
        .. eligible.Select(id => new DecisionOption("reveal:" + id.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "Reveal " + state.Cards.GetDefinition(id).Name, id)),
        new(DecisionOptions.Decline, "It enters tapped", null),
    ];

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false, IsTapped: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (KindsOf(definition) is not { } kinds) return;
        // "... unless you revealed ... or you control a Dragon": already controlling the kind is enough.
        if (ControlKindOf(definition) is { } controlKind
            && state.Battlefields.Any(other => other.Controller == card.Controller && other.Id != id
                && Matches(state.Cards.GetDefinition(other.Id), controlKind)))
        {
            runtime.Log($"{definition.Name} enters untapped: {card.Controller} controls a {controlKind}.");
            return;
        }
        var eligible = state.TryGetPlayer(card.Controller, out var player) && !player.HasLost ? Eligible(state, card.Controller, kinds) : [];
        if (eligible.Length == 0)
        {
            card.IsTapped = true;
            runtime.Log($"{definition.Name} enters tapped: {card.Controller} has no {string.Join(" or ", kinds)} card to reveal.");
            return;
        }
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name, kinds), Options(state, eligible), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out string[] kinds)
    {
        kinds = [];
        if (!IsQuestion(request)
            || !long.TryParse(request.AbilityId![Prefix.Length..], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var value)
            || state.Cards.TryGet(new CardInstanceId(value)) is not { IsFaceDown: false, IsTapped: false } card
            || card.Zone.Kind != ZoneKind.Battlefield || card.Controller != request.Player
            || KindsOf(state.Cards.GetDefinition(card.Id)) is not { } printed) return null;
        kinds = printed;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out var kinds) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name, kinds)
            || !request.Options.SequenceEqual(Options(state, Eligible(state, request.Player, kinds))))
            return DecisionValidation.Fail("That entry reveal is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request, out _)!;
        var name = state.Cards.GetDefinition(card.Id).Name;
        if (answer.SelectedOptionIds is [var chosen] && chosen != DecisionOptions.Decline
            && request.Options.FirstOrDefault(option => option.Id == chosen) is { Card: { } revealed })
        {
            runtime.Log($"{request.Player} reveals {state.Cards.GetDefinition(revealed).Name}; {name} stays untapped.");
        }
        else
        {
            card.IsTapped = true;
            runtime.Log($"{name} enters tapped.");
        }
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
