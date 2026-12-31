// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Riot (CR 702.136a: "enters with your choice of a +1/+1 counter or haste") and Unleash (CR 702.98a: "you may have it enter
/// with a +1/+1 counter on it; it can't block as long as it has a +1/+1 counter on it"). The controller answers as the
/// permanent arrives, the same timing as <see cref="AsEntersColorChoice"/>; haste is a lasting granted keyword on the object.
/// </summary>
public static partial class EntryCounterChoice
{
    internal const string Prefix = "magic.entry-counter-choice:";
    internal const string HasteKind = "magic.riot-haste";

    [GeneratedRegex(@"\A(?<kind>Riot|Unleash)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    public enum Kind { Riot, Unleash }

    internal static Kind? Read(string line) => Line().Match(line.Trim()) is { Success: true } match
        ? match.Groups["kind"].Value == "Riot" ? Kind.Riot : Kind.Unleash : null;

    internal static Kind? Of(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(Read).FirstOrDefault(kind => kind is not null);

    // "Nontoken creatures you control have riot." (Rhythm of the Wild), "Other Spiders you control have riot." (Spider-Punk).
    [GeneratedRegex(@"\A(?<other>Other )?(?<subject>[A-Za-z-]+(?: [A-Za-z-]+)?) you control have riot\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex GrantLine();

    private sealed record Grant(bool Other, PermanentSubject.Test Subject);

    private static Grant? ReadGrant(string line)
    {
        if (GrantLine().Match(line.Trim()) is not { Success: true } match) return null;
        // A sentence's first word is capitalised: "Nontoken creatures" is the adjective "nontoken", "Spiders" stays a type.
        var plural = match.Groups["subject"].Value;
        var first = plural.Split(' ')[0];
        if (!match.Groups["other"].Success && !CreatureTypes.Canonical.ContainsKey(CreatureTypes.Normalize(first.TrimEnd('s'))))
            plural = char.ToLowerInvariant(plural[0]) + plural[1..];
        if (ForEachCount.SingularSubject(plural) is not { } singular
            || PermanentSubject.Read(singular) is not { } subject
            || !PermanentSubject.IsCreatureSubject(singular)) return null;
        return new(match.Groups["other"].Success, subject);
    }

    /// <summary>A static ability granting riot to creatures its controller controls (read by <see cref="Offer"/>).</summary>
    internal static bool IsGrantLine(string line) => ReadGrant(line) is not null;

    /// <summary>
    /// The instances of riot a creature that has just entered has from the face-up permanents its controller controls. Riot is a
    /// replacement effect on how the creature enters (CR 702.136a), so the grants that apply are those of the permanents
    /// already on the battlefield as it enters (CR 614.12); each instance works separately (CR 702.136b).
    /// </summary>
    private static int GrantedRiots(MatchState state, CardInstance card) =>
        state.Battlefields.Where(source => !source.IsFaceDown && source.Controller == card.Controller)
            .Sum(source => state.Cards.GetDefinition(source.Id).OracleText.Split('$').Select(ReadGrant)
                .Count(grant => grant is not null && (!grant.Other || source.Id != card.Id) && grant.Subject(state, card, card.Controller)));

    /// <summary>Unleash: a creature with a +1/+1 counter on it can't block.</summary>
    public static bool ForbidsBlocking(MatchState state, CardInstance card) => !card.IsFaceDown
        && card.CounterTotal(MagicCounters.PlusOnePlusOne) > 0 && Of(state.Cards.GetDefinition(card.Id)) == Kind.Unleash;

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static DecisionOption[] Options(CardInstanceId card, Kind kind) => kind == Kind.Riot
        ? [new DecisionOption("counter", "a +1/+1 counter", card), new DecisionOption("haste", "haste", card)]
        : [new DecisionOption("counter", "enter with a +1/+1 counter", card), new DecisionOption("none", "no counter", card)];

    private static string Prompt(string name, Kind kind) => kind == Kind.Riot
        ? $"{name} is entering: choose a +1/+1 counter or haste." : $"{name} is entering: unleash it with a +1/+1 counter?";

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        var printed = Of(definition);
        var granted = MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature) ? GrantedRiots(state, card) : 0;
        if (printed is null && granted == 0) return;
        card.TurnBound.RemoveAll(effect => effect.Kind == HasteKind);
        if (printed is { } kind)
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
                Prompt(definition.Name, kind), Options(id, kind), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
        for (var instance = 0; instance < granted; instance++)
            runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
                Prompt(definition.Name, Kind.Riot), Options(id, Kind.Riot), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out Kind kind)
    {
        kind = default;
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player) return null;
        // The choice was fixed as the creature entered (CR 614.12); a granting permanent that has left since does not undo it.
        kind = request.Options is [_, { Id: "haste" }] ? Kind.Riot : Kind.Unleash;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out var kind) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name, kind)
            || !request.Options.SequenceEqual(Options(card.Id, kind)))
            return DecisionValidation.Fail("That entry choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request, out _)!;
        switch (answer.SelectedOptionIds[0])
        {
            case "counter": runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, 1); break;
            case "haste": card.TurnBound.Add(new TurnBoundEffect(HasteKind, MagicKeywords.Haste, null)); break;
        }
        runtime.Log($"{request.Player} chooses {answer.SelectedOptionIds[0]} for {state.Cards.GetDefinition(card.Id).Name}.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
