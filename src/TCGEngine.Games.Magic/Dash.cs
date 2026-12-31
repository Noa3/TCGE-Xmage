// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Dash (CR 702.109): "You may cast this spell by paying [cost] rather than its mana cost. If you do, it gains haste, and it's
/// returned from the battlefield to its owner's hand at the beginning of the next end step." The dashed cast is the choice
/// <c>ChosenModes = ["magic.dashed"]</c>; the cast card is tagged, gains haste as it enters, and is returned as the end step
/// begins (applied directly, like Unearth's exile).
/// </summary>
internal static partial class Dash
{
    internal const string Choice = "magic.dashed";
    internal const string Tag = "magic.dashed";

    [GeneratedRegex(@"\ADash (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsDashed(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Dash ", StringComparison.Ordinal) || !definition.HasType(MagicCardTypes.Creature)) return null;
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
                return new MagicMana.ManaCost(generic, colors);
            }
        return null;
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetDashActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Dash.CostOf(definition) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Dash.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Play {definition.Name} (dashed)", definition.Name);
        }
    }

    private static void RecordDashed(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } entry
            && Dash.IsDashed(entry.Resolution.ChosenModes))
            spell.Tags.Add(Dash.Tag);
    }

    // The dashed permanent gains haste as it enters; the tag goes with any other move.
    private static void TrackDashed(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (state.Cards.TryGet(id) is not { } card || !card.Tags.Contains(Dash.Tag)) return;
        if (to.Kind == ZoneKind.Battlefield)
            card.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
        else if (to.Kind != ZoneKind.Stack)
            card.Tags.Remove(Dash.Tag);
    }

    // CR 702.109a: returned to its owner's hand at the beginning of the next end step.
    private static void ReturnDashed(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(Dash.Tag)).ToArray())
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Hand, card.Owner));
    }
}
