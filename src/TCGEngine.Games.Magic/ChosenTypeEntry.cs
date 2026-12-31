// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete bounded entry-choice/reduction/upkeep program, including its legacy entry spelling.</summary>
internal static class ChosenTypeEntry
{
    private const string Prefix = "magic.chosen-type-entry:";
    private const string Reduction = "Creature spells you cast of the chosen type cost {1} less to cast.";
    private const string LegacyReduction = "Creature spells you cast of the chosen type cost 1 less.";
    private const string Upkeep = "At the beginning of your upkeep, ";
    internal const string Prompt = "Choose a creature type.";

    internal static bool HasProgram(string name, IReadOnlyList<string> types, string text)
    {
        var lines = text.Split('$').Select(line => line.Trim()).ToArray();
        return types.SequenceEqual(new[] { MagicCardTypes.Artifact }) && lines.Length == 3
            && (lines[0] == $"When {name} enters the battlefield, choose a creature type."
                || lines[0] == $"As {name} enters the battlefield, choose a creature type."
                || lines[0] == "As this artifact enters, choose a creature type.")
            && (lines[1] == Reduction || lines[1] == LegacyReduction) && lines[2].StartsWith(Upkeep, StringComparison.Ordinal)
            && ChosenTypeTopCardEffect.Reads(lines[2][Upkeep.Length..]);
    }

    internal static bool HasProgram(CardDefinition definition) => HasProgram(definition.Name, definition.Types, definition.OracleText);
    internal static bool IsMetadata(XmageCard card, string line) => HasProgram(card.Name, card.Types, card.OracleText)
        && (line == card.OracleText.Split('$')[0].Trim() || line == Reduction || line == LegacyReduction);
    internal static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    private static string KeyFor(StackEntry entry) => Prefix + entry.Resolution.Id.Value;
    internal static DecisionOption[] Options(CardInstanceId card) => CreatureTypes.All.Select(type => new DecisionOption(type, type, card)).ToArray();

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request) =>
        IsChoice(request) && state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && entry.Controller == request.Player && entry.Resolution.Controller == request.Player
        && entry.SourceCard == entry.Resolution.Source && entry.Resolution.Ability.Effects is [CompositeEffect { Effects: [] }]
        && request.AbilityId == KeyFor(entry) && state.Cards.TryGet(entry.SourceCard) is { IsFaceDown: false } card
        && card.Zone.Kind == ZoneKind.Stack && card.Controller == request.Player
        && HasProgram(state.Cards.GetDefinition(card.Id)) ? entry : null;

    internal static bool Offer(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (entry.Kind != StackItemKind.Spell || state.Cards.TryGet(entry.SourceCard) is not { IsFaceDown: false } card
            || card.Zone.Kind != ZoneKind.Stack || !HasProgram(state.Cards.GetDefinition(card.Id))) return false;
        state.PushStack(entry);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), entry.Controller, DecisionKind.ChooseOne,
            Prompt, Options(card.Id), minSelections: 1, maxSelections: 1, abilityId: KeyFor(entry)));
        return true;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        return EntryFor(state, request) is { } entry && request.Kind == DecisionKind.ChooseOne && request.Prompt == Prompt
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival && request.Options.SequenceEqual(Options(entry.SourceCard))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That creature-type entry choice is no longer available.");
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        CreatureTypeChoice.Choose(state, EntryFor(state, request)!.SourceCard, answer.SelectedOptionIds[0]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}
