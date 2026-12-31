// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Morph (CR 702.37): the card may be cast face down as a 2/2 creature with no text, name, subtypes or mana cost for {3}
/// (<c>ChosenModes = ["magic.face-down"]</c>), and its controller may turn the face-down permanent face up for its morph cost
/// at any time they have priority - a special action that does not use the stack (CR 702.37e, 116.2b).
/// </summary>
internal static partial class Morph
{
    internal const string Choice = "magic.face-down";
    internal const string SelectedKey = "magic.face-down.selected";
    private const string UnmorphSuffix = ":unmorph";

    // Disguise (CR 702.168): cast face down for {3} like a morph, turned face up for its disguise cost; face down it has ward {2}.
    [GeneratedRegex(@"\A(?:(?<mega>Mega)?[Mm]orph|(?<disguise>Disguise)) (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s+(?:<i>)?\(?You may cast this card face down.*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>Megamorph (CR 702.37b): turned face up for its megamorph cost, it gets a +1/+1 counter.</summary>
    internal static bool IsMegamorph(CardDefinition definition) =>
        definition.OracleText.Contains("Megamorph ", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(field => Line().Match(field.Trim()) is { Success: true } match && match.Groups["mega"].Success);

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        // Morph works on any permanent card (Whetwheel the Artifact, Zoetic Cavern the Land),
        // not only creatures: the face-down cast is a 2/2 creature either way (CR 702.37a).
        if (!definition.OracleText.Contains("orph ", StringComparison.Ordinal) && !definition.OracleText.Contains("Disguise ", StringComparison.Ordinal)) return null;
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

    /// <summary>The characteristics of the card cast face down (CR 708.2a), on the same id.</summary>
    internal static CardDefinition FaceDown(CardDefinition card) => new()
    {
        Id = card.Id, Name = "Face-down creature", OracleText = string.Empty, RulesText = string.Empty, Types = [MagicCardTypes.Creature],
        Stats = new CardStats(2, 2), ManaValue = 0, ManaColors = Array.AsReadOnly(Array.Empty<string>()), PrintedManaCost = null,
        SetCode = card.SetCode, CollectorNumber = card.CollectorNumber, Rarity = card.Rarity, RulesVersion = card.RulesVersion,
        Extra = new ReadOnlyDictionary<string, JsonElement>(new Dictionary<string, JsonElement>
        {
            [SelectedKey] = JsonSerializer.SerializeToElement(true),
        }),
    };

    internal static bool IsDisguise(CardDefinition definition) =>
        definition.OracleText.Contains("Disguise ", StringComparison.Ordinal)
        && definition.OracleText.Split('$').Any(field => Line().Match(field.Trim()) is { Success: true } match && match.Groups["disguise"].Success);

    private const string DisguiseWardSuffix = ":disguise-ward";

    /// <summary>The ward {2} a face-down disguised permanent has (CR 702.168a), as a trigger of that permanent.</summary>
    internal static TriggeredAbility DisguiseWard(string definitionId) =>
        new(definitionId + DisguiseWardSuffix, "Ward", TriggerType.OnBecameTarget, [], [], [OptionalPaymentEffect.Ward("{2}")], "Ward {2}",
            [new WardTargetCondition()], needsOnBattlefield: true, step: "");

    internal static TriggeredAbility? ParseDisguiseWard(MagicCardPool pool, string id, string text) =>
        id.EndsWith(DisguiseWardSuffix, StringComparison.Ordinal) && text == "Ward {2}"
        && pool.Find(id[..^DisguiseWardSuffix.Length]) is { } definition && IsDisguise(definition) ? DisguiseWard(definition.Id) : null;

    internal static bool IsUnmorphId(string abilityId) => abilityId.EndsWith(UnmorphSuffix, StringComparison.Ordinal);

    internal static ActivatedAbility? UnmorphOf(CardDefinition card) =>
        CostOf(card) is { } cost
            ? new ActivatedAbility(card.Id + UnmorphSuffix, "Turn face up", [new MagicManaCost(cost)], [], [new TurnFaceUpEffect()],
                $"{(IsMegamorph(card) ? "Megamorph" : IsDisguise(card) ? "Disguise" : "Morph")} {cost.Describe()}")
            : null;

    internal static bool IsUnmorph(ICardAbility ability) => ability is ActivatedAbility activated && IsUnmorphId(activated.Id)
        && activated.Effects is [TurnFaceUpEffect];
}

/// <summary>Turns the face-down source face up (CR 702.37e).</summary>
internal sealed class TurnFaceUpEffect : EffectComponent
{
    public override string Id => "turn-face-up";
    public override string Describe() => "turn this permanent face up";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield, IsFaceDown: true } card) return;
        card.IsFaceDown = false;
        context.Log($"{context.State.Cards.GetDefinition(card.Id).Name} is turned face up.");
        if (Morph.IsMegamorph(context.State.Cards.GetDefinition(card.Id)))
            context.Runtime.AddCounter(card.Id, MagicCounters.PlusOnePlusOne, 1);
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetMorphActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Morph.CostOf(definition) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Morph.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Cast {definition.Name} face down (morph)", definition.Name);
        }
    }

    private IEnumerable<LegalAction> GetUnmorphActions(MatchState state, PlayerId player)
    {
        foreach (var card in state.Battlefields.Where(card => card.IsFaceDown && card.Controller == player).ToArray())
        {
            var definition = state.Cards.GetDefinition(card.Id);
            if (Morph.UnmorphOf(definition) is { } unmorph)
            {
                var action = new ActivateAbilityAction { Player = player, Card = card.Id, AbilityId = unmorph.Id };
                if (Validate(state, action).Accepted)
                    yield return new LegalAction(action, $"Turn {definition.Name} face up", definition.Name);
            }
            // A manifested creature may also be turned face up for its printed mana cost (CR 701.62b); a morph-cast
            // permanent (never manifested) may not, so the persistent manifest mark gates this offer.
            if (card.Tags.Contains(Manifests.PermanentTag) && ManifestTurnUp.AbilityOf(definition) is { } turned)
            {
                var action = new ActivateAbilityAction { Player = player, Card = card.Id, AbilityId = turned.Id };
                if (Validate(state, action).Accepted)
                    yield return new LegalAction(action, $"Turn {definition.Name} face up (manifest)", definition.Name);
            }
        }
    }

    private ActionResult ValidateUnmorph(MatchState state, ActivateAbilityAction action, CardInstance card)
    {
        var def = state.Cards.GetDefinition(card.Id);
        if (Morph.UnmorphOf(def) is not { } unmorph || unmorph.Id != action.AbilityId)
            return ActionResult.Rejected("This face-down permanent cannot be turned face up this way.");
        if (card.Controller != action.Player)
            return ActionResult.Rejected("Only its controller can turn a face-down permanent face up.");
        if (action.ChosenModes is not { Count: 0 } || action.ChosenCostCards is not { Count: 0 }
            || action.Targets is not { Count: 0 } || action.StackTargets is not { Count: 0 } || action.PlayerTargets is not { Count: 0 })
            return ActionResult.Rejected("Turning a permanent face up has no targets or choices.");
        return ValidateActivationCostsAndTargets(state, action, card, def, unmorph);
    }

    // A face-down spell that leaves the stack for anywhere but the battlefield is revealed.
    private static void RevealFaceDownSpell(MatchState state, CardInstanceId id, ZoneId from, ZoneId to)
    {
        if (from.Kind == ZoneKind.Stack && to.Kind != ZoneKind.Battlefield && state.Cards.TryGet(id) is { IsFaceDown: true } card)
            card.IsFaceDown = false;
    }
}
