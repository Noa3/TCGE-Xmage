// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Search your library for up to three creature cards and put them into your graveyard. Then shuffle your library."
/// (Buried Alive, both wordings): the controller looks through their library and chooses up to N cards of the stated kind
/// (CR 701.23a, b: a search for cards with a stated quality may find fewer, or none); they go to the graveyard together, then
/// the library is shuffled whether or not anything was found. The cards are judged by their printed characteristics, as in
/// the library (CR 109.3).
/// </summary>
internal sealed partial class LibraryToGraveyardSearchEffect(int maximum, string kind, Func<CardDefinition, bool> matches) : ResolutionChoiceEffect
{
    [GeneratedRegex(@"\ASearch your library for up to (?<n>two|three|four|five) (?<kind>[a-z][a-z ]*?) cards(?: and put them into your graveyard\. Then shuffle(?: your library)?|, put them into your graveyard, then shuffle)\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static LibraryToGraveyardSearchEffect? Read(string text) =>
        Sentence().Match(text.Trim()) is { Success: true } match
        && TopCardsPickEffect.KindMatcher(match.Groups["kind"].Value) is { } matcher
            ? new(match.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, _ => 5 }, match.Groups["kind"].Value, matcher)
            : null;

    internal int Maximum { get; } = maximum;
    internal string Kind_ { get; } = kind;

    public override string Id => $"library-to-graveyard-search:{Maximum}:{Kind_}";
    public override string Describe() => $"search your library for up to {Number(Maximum)} {Kind_} cards and put them into your graveyard, then shuffle";

    private static string Number(int n) => n switch { 2 => "two", 3 => "three", 4 => "four", _ => "five" };

    /// <summary>The prompt the bot recognises as a search whose cards it wants (ChoicePolicy takes as many as offered).</summary>
    internal static string PromptFor(int maximum, string kind) => $"Choose up to {Number(maximum)} {kind} cards from your library to put into your graveyard.";

    internal override string Prompt(MatchState state, PlayerId controller) => PromptFor(Maximum, Kind_);
    internal override bool LooksAtLibrary => true;
    internal override int MinSelections(int options) => 0;
    internal override int MaxSelections(int options) => Math.Min(Maximum, options);

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Zone(ZoneId.Of(ZoneKind.Library, controller)).Order
            .Where(id => matches(state.Cards.GetDefinition(id)))
            .Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id))];

    private IEnumerable<CardInstanceId> Chosen(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Distinct(StringComparer.Ordinal).Take(Maximum).Select(CardOf)
            .Where(id => state.Cards.TryGet(id) is { } card && card.Zone == ZoneId.Of(ZoneKind.Library, controller)
                && matches(state.Cards.GetDefinition(id)));

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var chosen = Chosen(state, controller, selected).ToArray();
        foreach (var id in chosen)
            runtime.MoveCard(id, ZoneId.Of(ZoneKind.Graveyard, controller));
        runtime.Log(chosen.Length == 0
            ? $"{controller} puts no card from their library into their graveyard."
            : $"{controller} puts {string.Join(", ", chosen.Select(id => state.Cards.GetDefinition(id).Name))} from their library into their graveyard.");
        runtime.Shuffle(ZoneId.Of(ZoneKind.Library, controller));
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        Chosen(state, controller, selected).Select(id => (id, ZoneKind.Graveyard));

    internal override void NoOptions(EffectContext context)
    {
        context.Log($"{context.Controller} finds no {Kind_} card in their library.");
        context.Runtime.Shuffle(ZoneId.Of(ZoneKind.Library, context.Controller));
    }
}
