// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If you would create a Fish token, create a 3/3 blue Shark creature token instead." (Fisher's
/// Talent levels 2-3): a token-creation replacement read from the definition wherever a
/// CreateTokenEffect creates, chained until no replacement applies (Fish -&gt; Shark -&gt; Octopus).
/// </summary>
internal static partial class TokenReplacement
{
    [GeneratedRegex(@"\AIf you would create an? (?<from>[A-Za-z]+) token, create (?:a|an) (?<stats>\d+/\d+)(?: (?<colors>[a-z ]+?))? (?<to>[A-Za-z]+) creature token instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    /// <summary>The definition id actually created for this many tokens, after every applicable replacement.</summary>
    internal static string For(MatchState state, string definitionId, PlayerId controller)
    {
        var current = definitionId;
        for (var step = 0; step < 4; step++)
        {
            if (!state.Cards.TryGetDefinition(current, out var currentDefinition)) return current;
            string? next = null;
            foreach (var permanent in state.Battlefields)
            {
                if (permanent.IsFaceDown || permanent.Controller != controller) continue;
                var source = state.Cards.GetDefinition(permanent.Id);
                foreach (var line in source.OracleText.Split('$'))
                {
                    if (Line().Match(line.Trim()) is not { Success: true } match) continue;
                    var from = match.Groups["from"].Value;
                    if (currentDefinition.Name != from && currentDefinition.Name != from + " Token") continue;
                    if (permanent.CounterTotal(LevelUp.Counter) < ClassEnchantment.RequiredCounters(source, line.Trim())) continue;
                    var replacement = TokenDefinitionReader.Read(
                        $"create a {match.Groups["stats"].Value}{(match.Groups["colors"].Success ? " " + match.Groups["colors"].Value.Trim() : "")} {match.Groups["to"].Value} creature token");
                    if (replacement is not null) next = replacement.DefinitionId;
                    break;
                }
                if (next is not null) break;
            }
            if (next is null || next == current) return current;
            current = next;
        }
        return current;
    }

    /// <summary>The Fish token this replacement chain can create, and every replacement target it names.</summary>
    internal static IEnumerable<TokenDefinitionSpec> TokensOf(CardDefinition definition)
    {
        if (definition.OracleText.Contains("Create a 1/1 blue Fish creature token if you revealed it this way.", StringComparison.Ordinal)
            && TokenDefinitionReader.Read("create a 1/1 blue Fish creature token") is { } fish)
            yield return fish;
        foreach (var line in definition.OracleText.Split('$'))
        {
            if (Line().Match(line.Trim()) is not { Success: true } match) continue;
            if (TokenDefinitionReader.Read(
                    $"create a {match.Groups["stats"].Value}{(match.Groups["colors"].Success ? " " + match.Groups["colors"].Value.Trim() : "")} {match.Groups["to"].Value} creature token") is { } replacement)
                yield return replacement;
        }
    }
}

/// <summary>
/// "At the beginning of your upkeep, look at the top card of your library. You may reveal it if it's
/// a land card. Create a 1/1 blue Fish creature token if you revealed it this way. Then draw a card."
/// (Fisher's Talent): the reveal is the controller's choice on resolution; the draw always follows.
/// The Fish token goes through TokenReplacement like every created Fish token.
/// </summary>
internal sealed class FisherUpkeepEffect : ResolutionChoiceEffect
{
    private static readonly Lazy<string?> FishDefinitionId =
        new(() => TokenDefinitionReader.Read("create a 1/1 blue Fish creature token")?.DefinitionId);

    public override string Id => "fisher-upkeep";

    public override string Describe() => "look at the top card of your library; you may reveal it if it's a land; create a Fish token if you did, then draw a card";

    internal override string Prompt(MatchState state, PlayerId controller)
    {
        var top = TopCard(state, controller);
        return top is { } id
            ? $"Top card: {state.Cards.GetDefinition(id).Name}. Reveal it if it's a land card?"
            : "Your library is empty.";
    }

    internal override bool AutoSingle => true;

    private static CardInstanceId? TopCard(MatchState state, PlayerId player) =>
        state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order.FirstOrDefault() is { } top && top.IsValid ? top : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (TopCard(state, controller) is not { } top) return [new DecisionOption(DecisionOptions.Decline, "Draw a card")];
        var definition = state.Cards.GetDefinition(top);
        return definition.HasType(MagicCardTypes.Land)
            ? [new DecisionOption("reveal", $"Reveal {definition.Name} and create a Fish token", top),
                new DecisionOption(DecisionOptions.Decline, "Don't reveal it")]
            : [new DecisionOption(DecisionOptions.Decline, "Don't reveal it")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not ["reveal"] || FishDefinitionId.Value is not { } fish) return;
        if (TopCard(state, controller) is not { } top) return;
        runtime.Log($"{controller} reveals {state.Cards.GetDefinition(top).Name}.");
        runtime.CreateToken(TokenReplacement.For(state, fish, controller), controller, ZoneId.Battlefield);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new DrawCardsEffect(1)];
}
