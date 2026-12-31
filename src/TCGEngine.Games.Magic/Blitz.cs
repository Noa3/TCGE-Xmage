// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Blitz {cost} (CR 702.152): "If you cast this spell for its blitz cost, it gains haste and 'When this creature dies, draw a card.'
/// Sacrifice it at the beginning of the next end step." The blitzed cast is the choice magic.blitz; the permanent is tagged, gains
/// haste as it enters (as a dashed one does) and is sacrificed as the end step begins. Dying while blitzed leaves a look-back mark
/// on the card in the graveyard (Blitz.DiedTag) that the granted death trigger (BlitzedDeathCondition) reads.
/// </summary>
internal static partial class Blitz
{
    internal const string Choice = "magic.blitz";
    internal const string Tag = "magic.blitzed";
    internal const string DiedTag = "magic.blitzed-died";

    [GeneratedRegex(@"\ABlitz (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Blitz ", StringComparison.Ordinal) || !definition.HasType(MagicCardTypes.Creature)) return null;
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

    /// <summary>The granted "When this creature dies, draw a card.", conditioned on the blitz look-back mark.</summary>
    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        IsLine(line) && card.Types.Contains(MagicCardTypes.Creature)
        && ExactTriggerFallback.Read(card, $"When {card.Name} dies, draw a card.", index) is TriggeredAbility { Targets.Count: 0 } shape
            ? new TriggeredAbility(shape.Id, "Blitz", shape.Trigger, shape.Costs, [], shape.Effects, line.Trim(),
                [.. shape.Conditions, new BlitzedDeathCondition()], shape.NeedsOnBattlefield, shape.Step)
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Name: "Blitz", Targets.Count: 0, Costs.Count: 0, Effects: [DrawCardsEffect { Who: null }] }
        && ability.Conditions.Count(condition => condition is BlitzedDeathCondition) == 1
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));
}

/// <summary>The dead creature was blitzed (the look-back mark on its graveyard card).</summary>
internal sealed class BlitzedDeathCondition : ICondition
{
    // Death triggers are collected as the card arrives, before the zone hook turns the blitz tag into the look-back mark.
    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Graveyard } card
        && (card.Tags.Contains(Blitz.DiedTag) || card.Tags.Contains(Blitz.Tag));
    public string Describe() => "it was blitzed";
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetBlitzActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Blitz.CostOf(definition) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Blitz.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Play {definition.Name} (blitzed)", definition.Name);
        }
    }

    private static void RecordBlitzed(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } entry
            && Blitz.IsChosen(entry.Resolution.ChosenModes))
            spell.Tags.Add(Blitz.Tag);
    }

    // Haste as it enters; dying while blitzed leaves the look-back mark; any other move ends both.
    private static void TrackBlitzed(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (state.Cards.TryGet(id) is not { } card) return;
        if (to.Kind != ZoneKind.Graveyard) card.Tags.Remove(Blitz.DiedTag);
        if (!card.Tags.Contains(Blitz.Tag)) return;
        if (to.Kind == ZoneKind.Battlefield)
            card.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
        else if (to.Kind != ZoneKind.Stack)
        {
            card.Tags.Remove(Blitz.Tag);
            if (from.Kind == ZoneKind.Battlefield && to.Kind == ZoneKind.Graveyard) card.Tags.Add(Blitz.DiedTag);
        }
    }

    // CR 702.152a: sacrificed at the beginning of the next end step.
    private static void SacrificeBlitzed(MatchState state, IEffectRuntime runtime)
    {
        var blitzed = state.Battlefields.Where(card => card.Tags.Contains(Blitz.Tag)).Select(card => card.Id).ToArray();
        if (blitzed.Length > 0) Sacrifices.Together(runtime, blitzed);
    }
}
