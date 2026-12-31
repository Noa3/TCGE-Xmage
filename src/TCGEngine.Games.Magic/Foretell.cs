// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Foretell {cost} (CR 702.143): during your turn you may pay {2} and exile this card from your hand face down; on a later turn
/// you may cast it from exile for its foretell cost. Foretelling is modelled as a hand ability timed to your turn (as Plot's and
/// Suspend's special actions are); the foretold card lies face down in exile with the turn it was foretold (Foretell.TagPrefix),
/// and MagicRules offers the cast (GetForetellActions, choice magic.foretell) with the card's usual timing.
/// </summary>
internal static partial class Foretell
{
    internal const string Choice = "magic.foretell";
    internal const string TagPrefix = "magic.foretold:";

    [GeneratedRegex(@"\AForetell (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains("Foretell ", StringComparison.Ordinal)) return null;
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

    internal static ActivatedAbility Ability(XmageCard card, string text) =>
        new($"{card.Id}:foretell", "Foretell", [new MagicManaCost(new MagicMana.ManaCost(2, []))], [], [new ForetellEffect()], text,
            activation: [FromHandCondition.Instance, YourTurnCondition.Instance]);

    internal static bool Supports(CardDefinition definition, ICardAbility ability) =>
        ability is ActivatedAbility { Effects: [ForetellEffect], Targets.Count: 0 } && CostOf(definition) is not null
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));

    internal static int? ForetoldOn(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[TagPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var turn) ? turn : null;

    /// <summary>Castable: foretold on an earlier turn and still in its owner's exile.</summary>
    internal static bool CanCast(MatchState state, CardInstance card, PlayerId player) =>
        card.Zone == ZoneId.Of(ZoneKind.Exile, player) && card.Owner == player && ForetoldOn(card) is { } turn && turn < state.TurnNumber;

    internal static void Forget(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
}

/// <summary>It is the controller's turn.</summary>
internal sealed class YourTurnCondition : ICondition
{
    internal static readonly YourTurnCondition Instance = new();
    public bool IsMet(EffectContext context) => context.State.IsActivePlayer(context.Controller);
    public string Describe() => "it is your turn";
}

internal sealed class ForetellEffect : EffectComponent
{
    public override string Id => "foretell";
    public override string Describe() => "exile this card from your hand face down; it becomes foretold";

    public override void Resolve(EffectContext context)
    {
        var id = context.Resolution.Source;
        if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Hand } card || card.Owner != context.Controller) return;
        context.Runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        var exiled = context.State.Cards.Get(id);
        exiled.IsFaceDown = true;
        exiled.Tags.Add(Foretell.TagPrefix + context.State.TurnNumber.ToString(CultureInfo.InvariantCulture));
        context.Log("A card is foretold.");
    }
}

public sealed partial class MagicRules
{
    // Casts of foretold cards for their foretell cost: one offer per target combination.
    private IEnumerable<LegalAction> GetForetellActions(MatchState state, PlayerId player)
    {
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, player)).Where(card => Foretell.CanCast(state, card, player)).ToArray())
        {
            var def = state.Cards.GetDefinition(card.Id);
            if (RequiresX(def) || Foretell.CostOf(def) is null) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, card.Id))
            {
                var cast = new PlayCardAction { Player = player, Card = card.Id, Targets = target.Cards, StackTargets = target.Stack,
                    PlayerTargets = target.Players, ChosenModes = [Foretell.Choice] };
                if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast foretold {def.Name}", def.Name);
            }
        }
    }

    // A foretold card that leaves exile is a new object and is no longer foretold.
    private static void TrackForetold(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (to.Kind != ZoneKind.Exile && state.Cards.TryGet(id) is { } card && Foretell.ForetoldOn(card) is not null) Foretell.Forget(card);
    }
}
