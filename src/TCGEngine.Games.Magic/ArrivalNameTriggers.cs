// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Whenever a nontoken creature enters the battlefield under your control, if it doesn't have the same name as another creature
/// you control or a creature card in your graveyard, draw a card." (Guardian Project): an intervening "if" about the arriving
/// object (CR 603.4), checked as it enters (EntryWatchCondition.UniqueName) and again on resolution (UniqueArrivalNameGate).
/// The pending trigger carries the arriving object with its version (TriggerObject, CR 400.7); on resolution its name is the
/// one it has on the battlefield, or its last known name once it left (CR 603.10, 608.2h). A face-down creature has no name and
/// shares none (CR 708.2, 201.2); a creature that left and returned is a new object, so it is "another creature".
/// </summary>
internal static partial class ArrivalNameTriggers
{
    internal const string FaceDownDeparturePrefix = "magic.left-battlefield-face-down:";

    [GeneratedRegex(@"\Aif (?:it|that creature) (?:doesn't|does not) have the same name as another creature you control or a creature card in your graveyard, (?<rest>.+)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex UniqueNameBody();

    internal static TriggeredAbility? Read(XmageCard card, string text, string id)
    {
        if (EntryWatcher.Head(text, card.Name) is not { } head || head.Condition.UniqueName
            || UniqueNameBody().Match(text[head.Header.Length..].Trim()) is not { Success: true } match) return null;
        var rest = match.Groups["rest"].Value;
        if (Regex.IsMatch(rest, @"\b(?:it|its|that creature)\b") || ExactTriggerBody.Read(rest, card.Name) is not { Count: > 0 } effects
            || effects.Any(effect => ExactTriggerBody.IsQuestion(effect) || effect is InterveningIfGate or OptionalTriggerEffect)) return null;
        return new TriggeredAbility(id, head.Header.TrimEnd(' ', ','), TriggerType.OnEnterBattlefield, [], [],
            [new UniqueArrivalNameGate(), .. effects], text, [head.Condition with { UniqueName = true }]);
    }

    internal static bool Uses(ICardAbility ability) => ability is TriggeredAbility { Effects: [UniqueArrivalNameGate, ..] };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, NeedsOnBattlefield: true,
            Conditions: [EntryWatchCondition { UniqueName: true } carried], Effects: [UniqueArrivalNameGate, ..] }
        && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text)
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, ability.Id)
            is { Conditions: [EntryWatchCondition expected] } again
        && expected == carried && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);

    /// <summary>The name a permanent has: none while face down (CR 708.2).</summary>
    internal static string? NameOnBattlefield(MatchState state, CardInstance card) =>
        card.IsFaceDown ? null : state.Cards.GetDefinition(card.Id).Name;

    /// <summary>
    /// Whether <paramref name="name"/> is not shared by a creature <paramref name="controller"/> controls other than
    /// <paramref name="itself"/> (the arriving object while it is still that object) nor by a creature card in their graveyard.
    /// No name is shared by nothing (CR 201.2).
    /// </summary>
    internal static bool IsUnique(MatchState state, string? name, PlayerId controller, CardInstanceId? itself)
    {
        if (name is null) return true;
        foreach (var other in state.Battlefields)
            if (other.Id != itself && other.Controller == controller && !other.IsFaceDown
                && MagicRules.HasCurrentType(state, other.Id, MagicCardTypes.Creature)
                && string.Equals(state.Cards.GetDefinition(other.Id).Name, name, StringComparison.Ordinal)) return false;
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order)
            if (state.Cards.GetDefinition(id) is { } definition && definition.Types.Contains(MagicCardTypes.Creature)
                && string.Equals(definition.Name, name, StringComparison.Ordinal)) return false;
        return true;
    }
}

/// <summary>The resolution-time half of Guardian Project's intervening "if" (CR 603.4); MagicRules.UniqueArrivalNameHolds decides.</summary>
internal sealed class UniqueArrivalNameGate : EffectComponent
{
    public override string Id => "intervening-if:unique-arrival-name";
    public override string Describe() => "if it doesn't have the same name as another creature you control or a creature card in your graveyard";
    public override void Resolve(EffectContext context) { }
}

public sealed partial class MagicRules
{
    /// <summary>
    /// Guardian Project's condition on resolution: the arriving object (TriggerObject) by its current name while it is still that
    /// object on the battlefield, otherwise by its last known name - none if it left face down (CR 603.10, 608.2h, 400.7).
    /// </summary>
    private bool UniqueArrivalNameHolds(MatchState state, AbilityResolution resolution)
    {
        if (resolution.TriggerObject is not { } arrival || state.Cards.TryGet(arrival.Card) is not { } card) return false;
        var same = card.Zone.Kind == ZoneKind.Battlefield && IncarnationOf(arrival.Card) == arrival.Version;
        var name = same ? ArrivalNameTriggers.NameOnBattlefield(state, card)
            : card.Tags.Contains(ArrivalNameTriggers.FaceDownDeparturePrefix + arrival.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))
                ? null : state.Cards.GetDefinition(arrival.Card).Name;
        return ArrivalNameTriggers.IsUnique(state, name, resolution.Controller, same ? arrival.Card : null);
    }

    /// <summary>A face-down permanent's last known information has no name (CR 708.2): remembered per version as it leaves.</summary>
    private void RecordFaceDownDeparture(CardInstance departed)
    {
        if (departed.IsFaceDown)
            departed.Tags.Add(ArrivalNameTriggers.FaceDownDeparturePrefix + IncarnationOf(departed.Id).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}
