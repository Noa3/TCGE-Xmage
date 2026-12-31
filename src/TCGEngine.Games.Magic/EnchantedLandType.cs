// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Enchanted land is a Swamp." / "Enchanted land is a Mountain, Forest, and Plains." (Evil Presence, Lush Growth)
/// and "Enchanted land is the chosen type." (Phantasmal Terrain, with its AsEntersBasicLandTypeChoice):
/// the attached land gains the named basic land type(s) in addition to its other types (CR 613.1 layer 4).
/// MagicRules consults <see cref="LandTypeNames"/> when it projects a land's current types.
/// </summary>
internal static partial class EnchantedLandType
{
    internal static readonly string[] BasicTypes = ["Plains", "Island", "Swamp", "Mountain", "Forest"];

    [GeneratedRegex(@"\AEnchanted land is a (?<list>.+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamedField();

    internal const string ChosenField = "Enchanted land is the chosen type.";

    /// <summary>The basic types this definition names for its host, or null when it names none.
    /// An empty list means the chosen type (read from the Aura's own entry choice).</summary>
    internal static IReadOnlyList<string>? TypesOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$').Select(f => f.Trim()))
        {
            if (field == ChosenField) return [];
            if (NamedField().Match(field) is not { Success: true } match) continue;
            var names = match.Groups["list"].Value
                .Split([", ", " and "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(token => token.StartsWith("a ", StringComparison.Ordinal) ? token[2..] : token).ToArray();
            return names.Length > 0 && names.All(name => BasicTypes.Contains(name, StringComparer.Ordinal)) ? names : null;
        }
        return null;
    }

    internal static bool IsField(string field)
    {
        var trimmed = field.Trim();
        return trimmed == ChosenField
            || NamedField().Match(trimmed) is { Success: true } match
            && match.Groups["list"].Value.Split([", ", " and "], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(token => token.StartsWith("a ", StringComparison.Ordinal) ? token[2..] : token)
                .All(name => BasicTypes.Contains(name, StringComparer.Ordinal));
    }

    /// <summary>The basic land type names an attached Aura grants this land right now.</summary>
    internal static IEnumerable<string> LandTypeNames(MatchState state, CardInstance land)
    {
        foreach (var aura in state.Battlefields.Where(aura => !aura.IsFaceDown && aura.Id != land.Id && aura.AttachedTo == land.Id))
        {
            if (TypesOf(state.Cards.GetDefinition(aura.Id)) is not { } names) continue;
            if (names.Count > 0) { foreach (var name in names) yield return name; continue; }
            if (AsEntersBasicLandTypeChoice.ChosenBasicType(state, aura.Id) is { } chosen) yield return chosen;
        }
    }
}

/// <summary>
/// "As ~ enters the battlefield, choose a basic land type." (Phantasmal Terrain): a fact of the Aura
/// permanent, a TurnBound entry "magic.chosen-land-type" whose keyword is the type, read by
/// <see cref="EnchantedLandType"/>. Same timing as <see cref="AsEntersColorChoice"/>.
/// </summary>
internal static partial class AsEntersBasicLandTypeChoice
{
    internal const string Prefix = "magic.as-enters-land-type:";
    internal const string Marker = "magic.chosen-land-type";

    [GeneratedRegex(@"\AAs (?<who>.+?) enters(?: the battlefield)?, choose a basic land type\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static bool Read(string name, IReadOnlyList<string> types, string line)
    {
        _ = types;
        return Clause().Match(line.Trim()) is { Success: true } match
            && (match.Groups["who"].Value == name || match.Groups["who"].Value == "this Aura");
    }

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => Read(definition.Name, definition.Types, line));

    /// <summary>The basic land type chosen for this permanent as it entered, if any.</summary>
    internal static string? ChosenBasicType(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.TurnBound.FirstOrDefault(effect => effect.Kind == Marker).Keyword is { } keyword
        && EnchantedLandType.BasicTypes.Contains(keyword, StringComparer.Ordinal) ? keyword : null;

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static string Prompt(string name) => $"{name} is entering: choose a basic land type.";

    private static DecisionOption[] Options(CardInstanceId card) => EnchantedLandType.BasicTypes
        .Select(type => new DecisionOption(type, type, card)).ToArray();

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (!Of(definition)) return;
        // A new object: a type chosen for an earlier visit does not carry over (CR 400.7).
        card.TurnBound.RemoveAll(effect => effect.Kind == Marker);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name), Options(id), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out bool printed)
    {
        printed = false;
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player || card.HasTurnBound(Marker)
            || !Of(state.Cards.GetDefinition(id))) return null;
        printed = true;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out _) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name)
            || !request.Options.SequenceEqual(Options(card.Id)))
            return DecisionValidation.Fail("That basic land type choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request, out _)!;
        var type = answer.SelectedOptionIds[0];
        card.TurnBound.Add(new TurnBoundEffect(Marker, type, null));
        runtime.Log($"{request.Player} chooses {type} for {state.Cards.GetDefinition(card.Id).Name}.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
