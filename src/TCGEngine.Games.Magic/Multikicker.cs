// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Multikicker {mana} (CR 702.33c): an optional additional cost paid any number of times while casting. Each count is its own cast
/// offer (<c>ChosenModes</c> holds <see cref="Choice"/>), the cost grows by the kicker cost per kick, and the spell and the permanent
/// it becomes carry the count as a card tag until it leaves the battlefield. "for each time it was kicked" counts read the tag
/// (ForEachCount), and "~ enters the battlefield with a +1/+1 counter on it for each time it was kicked" is an entry replacement.
/// </summary>
internal static partial class Multikicker
{
    internal const string ChoicePrefix = "magic.multikicked:";
    internal const string TagPrefix = "magic.multikicked:";
    internal const int MaxOffered = 8;

    // Squad (CR 702.157a) is the same "pay any number of times" additional cost; its entry trigger copies the creature.
    [GeneratedRegex(@"\A(?<word>Multikicker|Squad|Replicate) (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsReplicateLine(string line) => Line().Match(line.Trim()) is { Success: true } match && match.Groups["word"].Value == "Replicate";

    internal static bool IsSquadLine(string line) => Line().Match(line.Trim()) is { Success: true } match && match.Groups["word"].Value == "Squad";

    internal static TriggeredAbility SquadAbility(string cardId, string text) =>
        new($"{cardId}:squad", "Squad", TriggerType.OnEnterBattlefield, [], [], [new SquadCopiesEffect()], text, []);

    internal static bool SupportsSquad(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Squad", Trigger: TriggerType.OnEnterBattlefield, Effects: [SquadCopiesEffect], Targets.Count: 0, Conditions.Count: 0 }
        && definition.HasType(MagicCardTypes.Creature) && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsSquadLine(field));

    [GeneratedRegex(@"\A(?<who>.+?) enters(?: the battlefield)? (?:with|wth) an? (?<kind>\+1/\+1|charge|[a-z]+) counter on it for each time it was kicked\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex EntryLine();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static string Choice(int times) => ChoicePrefix + times.ToString(CultureInfo.InvariantCulture);

    internal static bool IsChoice(string choice) => choice.StartsWith(ChoicePrefix, StringComparison.Ordinal);

    internal static int TimesIn(IReadOnlyList<string>? choices) => choices?.FirstOrDefault(IsChoice) is { } choice
        && int.TryParse(choice[ChoicePrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var times) && times is > 0 and <= 99 ? times : 0;

    internal static int TimesOf(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[TagPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var times) ? times : 0;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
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
            return new MagicMana.ManaCost(generic, colors);
        }
        return null;
    }

    private static bool IsSelf(string who, string name) => who == name
        || who.Equals("this creature", StringComparison.OrdinalIgnoreCase)
        || who.Equals("this artifact", StringComparison.OrdinalIgnoreCase)
        || who.Equals("this permanent", StringComparison.OrdinalIgnoreCase)
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    /// <summary>The counter kind "~ enters the battlefield with a &lt;kind&gt; counter on it for each time it was kicked" names, or null.</summary>
    internal static string? EntryCounterKind(string name, string line) =>
        EntryLine().Match(line.Trim()) is { Success: true } match && IsSelf(match.Groups["who"].Value, name)
            ? match.Groups["kind"].Value is "+1/+1" ? MagicCounters.PlusOnePlusOne : match.Groups["kind"].Value : null;

    internal static string? EntryCounterKindOf(CardDefinition definition) => CostOf(definition) is null ? null
        : definition.OracleText.Split('$').Select(line => EntryCounterKind(definition.Name, line)).FirstOrDefault(kind => kind is not null);
}

/// <summary>"When this creature enters, create that many tokens that are copies of it." (Squad: one per squad payment.)</summary>
internal sealed class SquadCopiesEffect : EffectComponent
{
    public override string Id => "squad-copies";
    public override string Describe() => "create a token copy of this creature for each time its squad cost was paid";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { IsToken: false } source) return;
        for (var i = Multikicker.TimesOf(source); i > 0; i--)
            ctx.Runtime.CreateToken(source.DefinitionId, ctx.Controller, ZoneId.Battlefield);
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> WithMultikickerOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            // An announced-X offer (modes are only x: picks) can also be kicked per count.
            if (offer.Action is not PlayCardAction play || state.Cards.TryGet(play.Card) is null
                || !play.ChosenModes.All(choice => choice.StartsWith("x:", StringComparison.Ordinal))) continue;
            var definition = state.Cards.GetDefinition(play.Card);
            if (IsLand(definition) || Multikicker.CostOf(definition) is null) continue;
            for (var times = 1; times <= Multikicker.MaxOffered; times++)
            {
                var kicked = play with { ChosenModes = [.. play.ChosenModes, Multikicker.Choice(times)] };
                if (!Validate(state, kicked).Accepted) break;
                yield return offer with { Action = kicked, Label = offer.Label + $" (kicked {times}x)" };
            }
        }
    }

    private static void RecordMultikicked(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is not { Zone.Kind: ZoneKind.Stack } spell
            || state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is not { } entry) return;
        spell.Tags.RemoveWhere(tag => tag.StartsWith(Multikicker.TagPrefix, StringComparison.Ordinal));
        if (Multikicker.TimesIn(entry.Resolution.ChosenModes) is > 0 and var times)
            spell.Tags.Add(Multikicker.TagPrefix + times.ToString(CultureInfo.InvariantCulture));
    }
}
