// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Warp {cost} (CR 702.185): a permanent card may be cast from its owner's hand for its warp cost instead of its mana cost. If the
/// warp cost was paid, the permanent is exiled at the beginning of the next end step, and its owner may cast the card from exile
/// after that turn has ended for as long as it stays exiled (for its mana cost, with normal timing). The warped cast is the choice
/// magic.warp; the permanent is tagged until the end step (Warp.Tag) and the exiled card carries the turn it was exiled on.
/// </summary>
internal static partial class Warp
{
    internal const string Choice = "magic.warp";
    internal const string Tag = "magic.warped";
    internal const string ExiledPrefix = "magic.warp-exiled:";

    [GeneratedRegex(@"\AWarp (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Warp ", StringComparison.Ordinal) || !MagicCardTypes.IsPermanent(definition.Types)
            || definition.HasType(MagicCardTypes.Land) || definition.Types.Contains("Aura")) return null;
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

    private static int? ExiledOn(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(ExiledPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[ExiledPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) ? turn : null;

    /// <summary>A card warp exiled on an earlier turn, castable by its owner from exile.</summary>
    internal static bool Allows(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone == ZoneId.Of(ZoneKind.Exile, player) && card.Owner == player && ExiledOn(card) is { } turn && turn < state.TurnNumber;

    internal static IEnumerable<CardInstanceId> Playable(MatchState state, PlayerId player) =>
        state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player)).Where(card => Allows(state, card, player)).Select(card => card.Id).ToArray();

    internal static void Forget(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(ExiledPrefix, StringComparison.Ordinal));
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetWarpActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Warp.CostOf(definition) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Warp.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Play {definition.Name} (warped)", definition.Name);
        }
    }

    private void RecordWarped(MatchState state, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is { Zone.Kind: ZoneKind.Stack } spell
            && state.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == card) is { } entry
            && Warp.IsChosen(entry.Resolution.ChosenModes))
        {
            spell.Tags.Add(Warp.Tag);
            _warpedCastThisTurn = true;
        }
    }

    // The warp tag rides from the stack onto the battlefield; the exile permission ends when the card leaves exile.
    private static void TrackWarped(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (state.Cards.TryGet(id) is not { } card) return;
        if (card.Tags.Contains(Warp.Tag) && to.Kind is not (ZoneKind.Stack or ZoneKind.Battlefield)) card.Tags.Remove(Warp.Tag);
        if (to.Kind != ZoneKind.Exile) Warp.Forget(card);
    }

    // CR 702.185a: exiled at the beginning of the next end step; castable from exile after this turn.
    private static void ExileWarped(MatchState state, IEffectRuntime runtime)
    {
        foreach (var card in state.Battlefields.Where(card => card.Tags.Contains(Warp.Tag)).ToArray())
        {
            card.Tags.Remove(Warp.Tag);
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Exile, card.Owner));
            if (state.Cards.TryGet(card.Id) is { Zone.Kind: ZoneKind.Exile } exiled && !exiled.IsToken)
                exiled.Tags.Add(Warp.ExiledPrefix + state.TurnNumber.ToString(CultureInfo.InvariantCulture));
        }
    }
}
