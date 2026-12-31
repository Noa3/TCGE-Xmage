// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AlphaWallRemovalRecipe
{
    internal const string TeamName = "Dwarven Demolition Team";
    private const string TunnelName = "Tunnel";
    private const string ActivationSuffix = ":destroy-wall";
    private const string SpellSuffix = ":spell";
    private const string TeamText = "{tap}: Destroy target Wall.";
    private const string TunnelText = "Destroy target Wall. It can't be regenerated.";

    // Wall is a subtype, not the defender keyword or a requirement that the permanent be a creature.
    private static readonly TargetSpec Wall = new("target Wall", (state, id) =>
        state.Cards.TryGet(id)?.Zone.Kind == ZoneKind.Battlefield && MagicRules.HasCurrentSubtype(state, id, "Wall"));

    private sealed record Printing(string Id, string Slot, string Cost, int Generic, string[] Types, string Text, bool IsTeam = false)
    {
        internal MagicMana.ManaCost Mana => new(Generic, [MagicColors.Red]);
        internal bool IsPrice(MagicMana.ManaCost cost) => cost.Value == Generic && cost.Colors is [MagicColors.Red];
    }
    // Match these legacy slots, not the physical collector numbers.
    private static readonly IReadOnlyDictionary<string, Printing> TeamPrintings =
        BuildPrintings(TeamName, ("Limited Edition Alpha", "143"), ("Limited Edition Beta", "144"),
            ("Unlimited Edition", "143"), ("Eighth Edition", "184"));
    private static readonly IReadOnlyDictionary<string, Printing> TunnelPrintings =
        BuildPrintings(TunnelName, ("Limited Edition Alpha", "179"), ("Limited Edition Beta", "180"),
            ("Unlimited Edition", "179"), ("Revised Edition", "180"), ("Fourth Edition", "245"));

    private static IReadOnlyDictionary<string, Printing> BuildPrintings(string name, params (string Edition, string Slot)[] slots) =>
        slots.ToDictionary(slot => slot.Edition, slot =>
        {
            var id = XmageCard.Slug(name) + "|" + XmageCard.Slug(slot.Edition);
            return name == TeamName ? new Printing(id, slot.Slot, "{2}{R}", 2, [MagicCardTypes.Creature, "Dwarf"], TeamText, IsTeam: true)
                : new Printing(id, slot.Slot, "{R}", 0, [MagicCardTypes.Instant], TunnelText);
        }, StringComparer.Ordinal);

    private static Printing? ForEdition(string name, string? edition) => edition is null ? null : name switch
    {
        TeamName => TeamPrintings.GetValueOrDefault(edition),
        TunnelName => TunnelPrintings.GetValueOrDefault(edition),
        _ => null,
    };

    internal static bool IsCandidate(string name, string? set) => ForEdition(name, set) is not null;

    private static Printing? Match(string id, string name, string? set, string? slot, string? rarity, string? cost,
        int generic, IReadOnlyList<string> types, string text)
    {
        return ForEdition(name, set) is { } p && id == p.Id && slot == p.Slot && rarity == "U"
            && cost == p.Cost && generic == p.Generic && text == p.Text
            && types.SequenceEqual(p.Types, StringComparer.Ordinal) ? p : null;
    }

    internal static bool Matches(XmageCard card) => Match(card.Id, card.Name, card.SetName, card.CollectorNumber,
        card.Rarity, card.ManaCost, card.ManaValue, card.Types, card.OracleText) is { } p
        && card.ManaColors is ["R"] && card.Loyalty is null && card.Rules is [var line] && line == p.Text
        && (p.IsTeam ? (card.Power, card.Toughness) == ("1", "1") : (card.Power, card.Toughness) == ("", ""));

    private static Printing? Match(CardDefinition card) => Match(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.ManaValue, card.Types, card.OracleText) is { } p
        && card.RulesText == p.Text && card.ManaColors is ["Red"] && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0
        && (p.IsTeam ? card.Stats is { Power: 1, Toughness: 1 } && PrintedOne(card, "printedPower") && PrintedOne(card, "printedToughness")
            : card.Stats is { Power: 0, Toughness: 0 } && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness"))
        && card.Costs is [MagicManaCost price] && p.IsPrice(price.Cost) ? p : null;

    private static bool PrintedOne(CardDefinition card, string field) => card.Extra.TryGetValue(field, out var value)
        && value.ValueKind == JsonValueKind.String && value.GetString() == "1";

    internal static OracleInterpreter.Result Read(XmageCard card) => !Matches(card) ? new([], [card.OracleText], [])
        : card.Name == TeamName ? new([new ActivatedAbility(card.Id + ActivationSuffix, "Destroy target Wall", [new TapCost()],
            [Wall], [new DestroyEffect()], TeamText)], [], []) : new([], [], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Match(card) is { } p
        ? new(p.Id + SpellSuffix, "Cast " + card.Name, [new MagicManaCost(p.Mana)], p.IsTeam ? [] : [Wall],
            p.IsTeam ? [] : [new DestroyEffect(noRegeneration: true)], p.Text) : null;

    internal static string? TeamActivationSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: TeamText, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [TapCost], Targets: [var target], Effects: [DestroyEffect { NoRegeneration: false }],
    } && ReferenceEquals(target, Wall) ? PrintingSource(id, ActivationSuffix, TeamPrintings) : null;

    internal static bool IsTeamActivation(ICardAbility? ability) => TeamActivationSource(ability) is not null;
    internal static bool SupportsTeamActivation(CardDefinition card, ICardAbility? ability) => TeamActivationSource(ability) == card.Id;

    internal static string? TunnelSpellSource(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: var id, Text: TunnelText, Targets: [var target], Effects: [DestroyEffect { NoRegeneration: true }],
    } && ReferenceEquals(target, Wall) ? PrintingSource(id, SpellSuffix, TunnelPrintings) : null;

    private static string? PrintingSource(string id, string suffix, IReadOnlyDictionary<string, Printing> printings)
    {
        if (!id.EndsWith(suffix, StringComparison.Ordinal)) return null;
        var source = id[..^suffix.Length];
        return printings.Values.Any(printing => printing.Id == source) ? source : null;
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } p
        && pool.CostsEntryOf(card.Id) is [MagicManaCost price] && p.IsPrice(price.Cost) && p.IsPrice(pool.GetManaCost(card))
        && (card.Abilities.Count == 0 || p.IsTeam && card.Abilities is [var attached] && SupportsTeamActivation(card, attached))
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cast] } spell && spell.Id == p.Id + SpellSuffix && spell.Text == p.Text && p.IsPrice(cast.Cost)
        && (p.IsTeam ? pool.GetAbilities(card) is [var ability] && SupportsTeamActivation(card, ability)
                && spell.Effects.Count == 0 && spell.Targets.Count == 0 && pool.GetTargetSpecs(card).Count == 0
            : pool.GetAbilities(card).Count == 0 && TunnelSpellSource(spell) == p.Id
                && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Wall));
}
