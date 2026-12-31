// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class GaeasLiegeRecipe
{
    internal const string Name = "Gaea's Liege";
    private const string ActivationSuffix = ":forest";
    private const string Activation = "{tap}: Target land becomes a Forest until Gaea's Liege leaves the battlefield.";
    private const string Stats = "As long as Gaea's Liege isn't attacking, its power and toughness are each equal to the number of Forests you control. "
        + "As long as Gaea's Liege is attacking, its power and toughness are each equal to the number of Forests defending player controls.";
    private const string Text = Stats + "$" + Activation;
    private static readonly MagicMana.ManaCost Price = new(3, [MagicColors.Green, MagicColors.Green, MagicColors.Green]);

    private static readonly IReadOnlyDictionary<string, (string Slot, string Rarity)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("105", "R"), ["Limited Edition Beta"] = ("105", "R"), ["Unlimited Edition"] = ("105", "R"),
            ["Revised Edition"] = ("105", "R"), ["Fourth Edition"] = ("131", "R"), ["Time Spiral Timeshifted"] = ("78", "Special"),
        };
    private static readonly HashSet<string> PrintingIds = Printings.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "gaea-s-liege|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string? set) => name == Name && set is not null && Printings.ContainsKey(set);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);

    private static bool Matches(string id, string name, string? set, string? slot, string? rarity, string? cost,
        IReadOnlyList<string> types, string text) => name == Name && set is not null && Printings.TryGetValue(set, out var printing)
        && (slot, rarity) == printing && (id, cost, text) == (IdForEdition(set), "{3}{G}{G}{G}", Text)
        && types is [MagicCardTypes.Creature, "Avatar"];

    private static bool Star(CardDefinition card, string key) => card.Extra.TryGetValue(key, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == "*";

    internal static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Text
        && card.ManaValue == 3 && card.ManaColors is ["Green", "Green", "Green"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && Star(card, "printedPower") && Star(card, "printedToughness");

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "*" && card.Toughness == "*" && card.Loyalty is null
        && card.ManaValue == 3 && card.ManaColors is ["G", "G", "G"] && card.Rules is [Stats, Activation];

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([new ActivatedAbility(card.Id + ActivationSuffix, Name, [new TapCost()], [new BattlefieldLandTargetSpec()],
            [new MakeForestEffect()], Activation)], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], Text) : null;

    internal static string? ActivationSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: Activation, IsManaAbility: false, CanActivateOnSelf: true,
        Activation.Count: 0, Costs: [TapCost], Targets: [BattlefieldLandTargetSpec], Effects: [MakeForestEffect],
    } && id.EndsWith(ActivationSuffix, StringComparison.Ordinal) && IsPrintingId(id[..^ActivationSuffix.Length])
        ? id[..^ActivationSuffix.Length] : null;

    internal static bool IsActivation(ICardAbility? ability) => ActivationSource(ability) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost printed] && IsPrice(printed.Cost)
        && pool.CostsEntryOf(card.Id) is [MagicManaCost registered] && IsPrice(registered.Cost)
        && pool.AbilitiesEntryOf(card.Id) is [var ability] && ActivationSource(ability) == card.Id
        && (card.Abilities.Count == 0 || card.Abilities is [var attached] && ActivationSource(attached) == card.Id)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var cost }] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && IsPrice(cost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost.Value == 3 && cost.Colors.SequenceEqual(Price.Colors);

    // Bound by the rules module at resolution, after ordinary target legality and incarnation checks.
    internal sealed class MakeForestEffect(Action<EffectContext>? apply = null) : EffectComponent
    {
        public override string Id => "gaea-liege-make-forest";
        public override string Describe() => "target land becomes a Forest until this creature leaves the battlefield";
        public override void Resolve(EffectContext context) =>
            (apply ?? throw new InvalidOperationException("Missing Gaea's Liege source binding."))(context);
    }
}
