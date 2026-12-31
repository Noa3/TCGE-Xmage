// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As Primal Clay enters the battlefield, it becomes your choice of a 3/3 artifact
/// creature, a 2/2 artifact creature with flying, or a 1/6 Wall artifact creature
/// with defender in addition to its other types." (Primal Clay): an entry
/// replacement choice (CR 614.12) asked as the permanent arrives, stamped as a
/// lasting <see cref="SelfAnimation.Animation"/> plus its keyword grants.
/// </summary>
internal static partial class PrimalClayForms
{
    internal const string Prefix = "magic.primal-clay-form:";

    internal sealed record Form(string Id, string Label, SelfAnimation.Animation Animation);

    internal static readonly Form[] Forms =
    [
        new("3/3", "a 3/3 artifact creature",
            new SelfAnimation.Animation(3, 3, [], [], Artifact: true, []) { Lasting = true }),
        new("2/2 flying", "a 2/2 artifact creature with flying",
            new SelfAnimation.Animation(2, 2, [], [], Artifact: true, [MagicKeywords.Flying]) { Lasting = true }),
        new("1/6 wall defender", "a 1/6 Wall artifact creature with defender",
            new SelfAnimation.Animation(1, 6, [], ["Wall"], Artifact: true, [MagicKeywords.Defender]) { Lasting = true }),
    ];

    [GeneratedRegex(@"\AAs (?<who>.+?) enters the battlefield, it becomes your choice of a 3/3 artifact creature, a 2/2 artifact creature with flying, or a 1/6 Wall artifact creature with defender in addition to its other types\.(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static bool Read(string name, IReadOnlyList<string> types, string line) =>
        Clause().Match(line.Trim()) is { Success: true } match && match.Groups["who"].Value == name;

    internal static bool Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => Read(definition.Name, definition.Types, line));

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && Read(card.Name, card.Types, field);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Matches(definition) && pool.GetAbilities(definition).Count == 0;

    internal static bool IsQuestion(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Prompt(string name) => $"{name} is entering: choose its form.";

    private static DecisionOption[] Options(CardInstanceId card) =>
        Forms.Select(form => new DecisionOption(form.Id, form.Label, card)).ToArray();

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (!Of(definition)) return;
        // A new object: a form chosen for an earlier visit does not carry over (CR 400.7).
        card.TurnBound.RemoveAll(effect => SelfAnimation.IsKind(effect.Kind));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name), Options(id), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request)
    {
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player || SelfAnimation.Of(state, card) is not null
            || !Of(state.Cards.GetDefinition(id))) return null;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name)
            || !request.Options.SequenceEqual(Options(card.Id)))
            return DecisionValidation.Fail("That Primal Clay form choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request)!;
        var form = Forms.First(candidate => candidate.Id == answer.SelectedOptionIds[0]);
        card.TurnBound.Add(new TurnBoundEffect(form.Animation.Kind, null, null));
        foreach (var keyword in form.Animation.Keywords)
            card.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(keyword), keyword, null));
        runtime.Log($"{request.Player} chooses {form.Label} for {state.Cards.GetDefinition(card.Id).Name}.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
