// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "You may have ~ enter the battlefield as a copy of any creature on the battlefield." (Clone, Sculpting Steel, CR 707.2,
/// 614.1c). As the permanent spell resolves, its controller chooses a permanent the printed subject describes (or declines);
/// the spell then enters showing the chosen permanent's definition (its copiable values), so the copied entry abilities
/// trigger as it arrives. Leaving the battlefield ends the copy effect: the card shows its own definition again.
/// </summary>
/// <remarks>
/// Only a cast permanent spell is asked (same timing as <see cref="ChosenTypeEntry"/>); a copy card put onto the battlefield
/// another way enters as itself. Face-down permanents are not offered (their copiable values are not modelled).
/// </remarks>
internal static partial class AsEntersCopy
{
    private const string Prefix = "magic.as-enters-copy:";
    private const string ChoiceTag = "magic.as-enters-copy.choice:";
    internal const string OriginalMarker = "magic.copy-of-original";
    internal const string Decline = "magic.as-enters-copy.decline";

    [GeneratedRegex(@"\AYou may have (?<who>.+?) enter(?: the battlefield)? as a copy of (?:any|an?) (?<subject>[A-Za-z ,'-]+?) (?<where>on the battlefield|you control)(?:, except it's an? (?<type>[A-Za-z]+) in addition to its other types)?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal sealed record Program(string Subject, bool YouControl, PermanentSubject.Test Test, string? ExtraType = null);

    internal static Program? Read(string name, IReadOnlyList<string> types, string line)
    {
        if (Clause().Match(line.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        if (who != name && who != "~" && !(name.Contains(',') && who == name[..name.IndexOf(',')])
            && who is not ("this creature" or "this artifact" or "this enchantment")) return null;
        // A land is played, not cast: it never reaches the resolution that asks the question.
        if (types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase)) return null;
        var subject = match.Groups["subject"].Value;
        if (PermanentSubject.Read(subject) is not { } test) return null;
        // "except it's an enchantment in addition to its other types" (Copy Artifact): the copy
        // keeps the named type, layer 4 on top of the copied copiable values.
        string? extraType = null;
        if (match.Groups["type"].Success)
        {
            extraType = new[] { MagicCardTypes.Artifact, MagicCardTypes.Enchantment, MagicCardTypes.Creature }
                .FirstOrDefault(type => type.Equals(match.Groups["type"].Value, StringComparison.OrdinalIgnoreCase));
            if (extraType is null) return null;
        }
        return new Program(subject, match.Groups["where"].Value == "you control", test, extraType);
    }

    internal static Program? Of(string name, IReadOnlyList<string> types, string oracleText) =>
        oracleText.Split('$').Select(line => Read(name, types, line)).FirstOrDefault(program => program is not null);

    internal static Program? Of(CardDefinition definition) => Of(definition.Name, definition.Types, definition.OracleText);

    internal static bool IsChoice(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(StackEntry entry) => Prefix + entry.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture);

    private static string Prompt(string name) => $"{name} is entering: choose a permanent to copy.";

    private static IEnumerable<CardInstance> Candidates(MatchState state, PlayerId controller, Program program) =>
        state.Battlefields.Where(permanent => !permanent.IsFaceDown && (!program.YouControl || permanent.Controller == controller)
            && program.Test(state, permanent, controller)).OrderBy(permanent => permanent.Id.Value);

    private static DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId card, Program program) =>
        [.. Candidates(state, controller, program).Select(permanent =>
                new DecisionOption(permanent.Id.Value.ToString(CultureInfo.InvariantCulture), state.Cards.GetDefinition(permanent.Id).Name, permanent.Id)),
            new DecisionOption(Decline, "Do not copy anything", card)];

    internal static StackEntry? EntryFor(MatchState state, DecisionRequest request) =>
        IsChoice(request) && state.Stack.LastOrDefault() is { Kind: StackItemKind.Spell, Countered: false } entry
        && entry.Controller == request.Player && entry.SourceCard == entry.Resolution.Source && request.AbilityId == KeyFor(entry)
        && state.Cards.TryGet(entry.SourceCard) is { IsFaceDown: false, Zone.Kind: ZoneKind.Stack } card && card.Controller == request.Player
        && Of(state.Cards.GetDefinition(card.Id)) is not null ? entry : null;

    /// <summary>Asks the copy question as a copy card's permanent spell resolves; false when there is nothing to ask.</summary>
    internal static bool Offer(MatchState state, StackEntry entry, IEffectRuntime runtime)
    {
        if (entry.Kind != StackItemKind.Spell || state.Cards.TryGet(entry.SourceCard) is not { IsFaceDown: false } card
            || card.Zone.Kind != ZoneKind.Stack || Of(state.Cards.GetDefinition(card.Id)) is not { } program
            || !Candidates(state, entry.Controller, program).Any()) return false;
        state.PushStack(entry);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), entry.Controller, DecisionKind.ChooseOne,
            Prompt(state.Cards.GetDefinition(card.Id).Name), Options(state, entry.Controller, card.Id, program),
            minSelections: 1, maxSelections: 1, abilityId: KeyFor(entry)));
        return true;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        return EntryFor(state, request) is { } entry && Of(state.Cards.GetDefinition(entry.SourceCard)) is { } program
            && request.Kind == DecisionKind.ChooseOne && request.Prompt == Prompt(state.Cards.GetDefinition(entry.SourceCard).Name)
            && request.MinSelections == 1 && request.MaxSelections == 1 && !request.RequiresOrdering
            && request.MoveToZone is null && !request.TapOnArrival
            && request.Options.SequenceEqual(Options(state, entry.Controller, entry.SourceCard, program))
            ? DecisionValidation.Ok : DecisionValidation.Fail("That copy choice is no longer available.");
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = state.Cards.Get(EntryFor(state, request)!.SourceCard);
        card.Tags.RemoveWhere(tag => tag.StartsWith(ChoiceTag, StringComparison.Ordinal));
        card.Tags.Add(ChoiceTag + answer.SelectedOptionIds[0]);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }

    /// <summary>Turns the resolving card into a copy of the chosen permanent before it moves (called by MagicRules).</summary>
    internal static void BecomeCopy(MatchState state, CardInstance card, IEffectRuntime runtime)
    {
        var chosen = card.Tags.FirstOrDefault(tag => tag.StartsWith(ChoiceTag, StringComparison.Ordinal));
        if (chosen is null) return;
        card.Tags.Remove(chosen);
        var id = chosen[ChoiceTag.Length..];
        if (id == Decline || !long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            || state.Cards.TryGet(new CardInstanceId(value)) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: false } copied) return;
        var original = card.DefinitionId;
        var program = Of(state.Cards.GetDefinition(card.Id));
        card.TurnBound.RemoveAll(effect => effect.Kind == OriginalMarker);
        card.TurnBound.Add(new TurnBoundEffect(OriginalMarker, original, null));
        card.ShowFace(copied.DefinitionId);
        // "except it's an enchantment in addition to its other types" (Copy Artifact).
        if (program?.ExtraType is { } extraType) card.Tags.Add(AddedCharacteristics.TypePrefix + extraType);
        runtime.Log($"{state.Cards.GetDefinition(copied.Id).Name} is copied as it enters.");
    }

    /// <summary>CR 707: the copy effect ends as the permanent leaves the battlefield; the card is itself again.</summary>
    internal static void EndCopy(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (from.Kind != ZoneKind.Battlefield || to.Kind == ZoneKind.Battlefield || state.Cards.TryGet(id) is not { } card
            || card.TurnBound.FirstOrDefault(effect => effect.Kind == OriginalMarker) is not { Keyword: { } original }) return;
        card.TurnBound.RemoveAll(effect => effect.Kind == OriginalMarker);
        card.ShowFace(original);
    }
}
