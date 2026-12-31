// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Escape (CR 702.138): "Escape—{cost}, Exile N other cards from your graveyard." The card may be cast from its owner's
/// graveyard for that alternative cost; a permanent that escaped may enter with counters ("~ escapes with two +1/+1 counters on
/// it.", CR 702.138c). An escaped instant or sorcery goes to the graveyard as usual.
/// </summary>
internal static partial class Escape
{
    internal const string Choice = "magic.escape";
    internal const string Tag = "magic.escaped";

    [GeneratedRegex(@"\AEscape ?(?:\u2014|--|-|\uFFFD)\s*(?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+), [Ee]xile (?<n>a|one|two|three|four|five|six|seven|eight|nine|ten|\d{1,2}) other cards? from your graveyard\.?(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\A(?<who>.+?) escapes with (?<n>a|one|two|three|four|five|six|\d) \+1/\+1 counters? on (?:it|him|her)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EscapesWith();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    private static int Number(string word) => word switch
    {
        "a" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "six" => 6, "seven" => 7, "eight" => 8, "nine" => 9,
        "ten" => 10, var digits => int.Parse(digits, CultureInfo.InvariantCulture),
    };

    /// <summary>The escape mana cost and the number of other graveyard cards it exiles, or null.</summary>
    internal static (MagicMana.ManaCost Mana, int Exile)? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Escape", StringComparison.Ordinal)) return null;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match)
            {
                var generic = 0;
                var colors = new List<MagicColors>();
                foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
                {
                    var text = symbol.Groups[1].Value;
                    if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                    else colors.Add(text[0] switch
                    {
                        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                    });
                }
                return (new MagicMana.ManaCost(generic, colors), Number(match.Groups["n"].Value));
            }
        return null;
    }

    /// <summary>"~ escapes with N +1/+1 counters on it." (the card's own name, short name or "This creature").</summary>
    internal static bool IsEscapesWithLine(string name, string line) =>
        EscapesWith().Match(line.Trim()) is { Success: true } match && IsSelf(match.Groups["who"].Value, name);

    internal static int EntryCountersOf(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(field => EscapesWith().Match(field.Trim()))
            .FirstOrDefault(match => match.Success && IsSelf(match.Groups["who"].Value, definition.Name)) is { } found
            ? Number(found.Groups["n"].Value) : 0;

    private static bool IsSelf(string who, string name) =>
        who == name || who is "This creature" or "It" || name.Contains(',') && who == name[..name.IndexOf(',')];

    /// <summary>The cards an escape cast exiles: the chosen ones when valid, else the first N others in graveyard order.</summary>
    internal static IReadOnlyList<CardInstanceId>? Exiled(MatchState state, PlayerId player, CardInstanceId card, int count,
        IReadOnlyList<CardInstanceId> chosen)
    {
        var graveyard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Where(id => id != card).ToArray();
        if (chosen.Count == 0) return graveyard.Length >= count ? graveyard.Take(count).ToArray() : null;
        return chosen.Count == count && chosen.Distinct().Count() == count && chosen.All(graveyard.Contains) ? chosen : null;
    }
}

/// <summary>"When ~ enters, sacrifice it unless it escaped." (the escape titans): the entry trigger sacrifices a source not tagged.</summary>
internal static partial class EscapedEntry
{
    [GeneratedRegex(@"\AWhen (?<who>.+?) enters(?: the battlefield)?, sacrifice it unless it escaped\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    private static bool Matches(string name, string line) => Line().Match(line.Trim()) is { Success: true } match
        && (match.Groups["who"].Value == name || match.Groups["who"].Value == "this creature"
            || name.Contains(',') && match.Groups["who"].Value == name[..name.IndexOf(',')]);

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        Matches(card.Name, line) && card.OracleText.Split('$').Any(Escape.IsLine)
        && ExactTriggerFallback.Read(card, $"When {card.Name} enters the battlefield, draw a card.", index)
            is TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0 } shape
            ? new TriggeredAbility(shape.Id, "Sacrifice unless escaped", shape.Trigger, shape.Costs, [], [new SacrificeUnlessEscapedEffect()],
                line.Trim(), shape.Conditions, shape.NeedsOnBattlefield, shape.Step)
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Targets.Count: 0, Costs.Count: 0, Effects: [SacrificeUnlessEscapedEffect] }
        && Matches(definition.Name, ability.Text) && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);
}

internal sealed class SacrificeUnlessEscapedEffect : EffectComponent
{
    public override string Id => "sacrifice-unless-escaped";
    public override string Describe() => "sacrifice it unless it escaped";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source || source.Tags.Contains(Escape.Tag)) return;
        Sacrifices.Together(ctx.Runtime, [source.Id]);
    }
}

public sealed partial class MagicRules
{
    private bool IsEscapeCast(CardInstance card, CardDefinition definition, PlayerId player, IReadOnlyList<string> choices) =>
        Escape.IsChosen(choices) && card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player
        && Escape.CostOf(definition) is not null;

    // Graveyard casts for the escape cost: one offer per target combination, exiling the first other cards.
    private IEnumerable<LegalAction> GetEscapeActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            if (Escape.CostOf(def) is not { } escape || state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.Count - 1 < escape.Exile
                || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [Escape.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Escape {def.Name}", def.Name);
            }
        }
    }

    // The escape cost's exile happens with the other casting costs (CR 601.2h); the cast is marked for "escapes with".
    private bool PayEscapeExile(MatchState state, CardInstanceId source, IReadOnlyList<CardInstanceId> cards, IEffectRuntime runtime)
    {
        if (state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == source) is not { } entry
            || !Escape.IsChosen(entry.Resolution.ChosenModes) || Escape.CostOf(state.Cards.GetDefinition(source)) is not { } escape) return false;
        if (Escape.Exiled(state, entry.Controller, source, escape.Exile, cards) is { } exiled)
            foreach (var id in exiled) runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, state.Cards.Get(id).Owner));
        state.Cards.Get(source).Tags.Add(Escape.Tag);
        return true;
    }

    // The tag rides from the stack onto the battlefield and ends with any other move.
    private static void TrackEscaped(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (state.Cards.TryGet(id) is { } card && card.Tags.Contains(Escape.Tag) && to.Kind is not (ZoneKind.Stack or ZoneKind.Battlefield))
            card.Tags.Remove(Escape.Tag);
    }
}
