// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete Mercadian Masques creatures with two public, temporary self-stat activations.</summary>
internal static class FlailingCreatureRecipe
{
    private const string Set = "Mercadian Masques";
    private const string Up = ":flailing-up";
    private const string Down = ":flailing-down";
    private const string Duration = "until end of turn";
    private static readonly MagicManaCost ActivationPrice = new(new(1, []));
    private sealed record Printing(string Number, string Subtype, string Cost, int Generic, int Size, string[] Keywords);
    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Dictionary<string, Printing>(StringComparer.Ordinal)
    {
        ["Flailing Manticore"] = new("187", "Manticore", "{3}{R}", 3, 3, [MagicKeywords.Flying, MagicKeywords.FirstStrike]),
        ["Flailing Ogre"] = new("188", "Ogre", "{2}{R}", 2, 3, []),
        ["Flailing Soldier"] = new("189", "Human Soldier", "{R}", 0, 2, []),
    };

    internal static bool Knows(string name) => Printings.ContainsKey(name);

    private static string Text(string name, bool grows) =>
        $"{{1}}: {name} gets {(grows ? "+1/+1" : "-1/-1")} {Duration}. Any player may activate this ability.";

    private static Printing? Match(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string oracle) =>
        Printings.TryGetValue(name, out var printing) && set == Set && number == printing.Number && cost == printing.Cost
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(Set)
        && types.SequenceEqual([MagicCardTypes.Creature, printing.Subtype])
        && oracle == (printing.Keywords.Length == 0 ? "" : "Flying, first strike$") + Text(name, true) + "$" + Text(name, false)
        ? printing : null;

    private static Printing? Match(CardDefinition card) =>
        Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) is { } printing
        && card.OracleText == card.RulesText && card.Stats.Power == printing.Size && card.Stats.Toughness == printing.Size
        && card.Stats.Extra.Count == 0 && card.ManaValue == printing.Generic && card.Keywords.SequenceEqual(printing.Keywords)
        && card.ManaColors is ["Red" or "R"] ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is not { } printing
            || card.Loyalty is not null || card.Power != printing.Size.ToString(CultureInfo.InvariantCulture) || card.Toughness != card.Power)
            return new([], [card.OracleText], []);
        ActivatedAbility ReadActivation(bool grows) => new(card.Id + (grows ? Up : Down),
            $"{card.Name} {(grows ? "+1/+1" : "-1/-1")}", [ActivationPrice], [],
            [new ModifySourceStatsEffect(grows ? 1 : -1, grows ? 1 : -1)], Text(card.Name, grows));
        return new([ReadActivation(true), ReadActivation(false)], [], Array.AsReadOnly(printing.Keywords));
    }

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }],
        Effects: [ModifySourceStatsEffect { Power: 1 or -1, DurationText: Duration } change],
    } && change.Power == change.Toughness && (change.Power == 1 ? Up : Down) is { } suffix
        && ability.Id.EndsWith(suffix, StringComparison.Ordinal) ? ability.Id[..^suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => ActivationSource(ability) == card.Id
        && Match(card) is not null && ability.Effects is [ModifySourceStatsEffect change] && ability.Text == Text(card.Name, change.Power > 0);

    private static bool MatchesCost(MagicMana.ManaCost cost, Printing printing) => cost.Value == printing.Generic && cost.Colors is [MagicColors.Red];

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } printing
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new(printing.Generic, [MagicColors.Red]))],
            [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && MatchesCost(pool.GetManaCost(card), printing)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, printing)
        && pool.GetAbilities(card) is [ActivatedAbility up, ActivatedAbility down]
        && up.Id == card.Id + Up && down.Id == card.Id + Down && Supports(card, up) && Supports(card, down);
}
