// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Alara Panorama cycle: colorless mana or a paid search for one of three basic land types.</summary>
internal static class PanoramaLandRecipe
{
    internal const string SearchSuffix = ":fetch";
    private const string ManaSuffix = ":tap_mana";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];
    private sealed record Program(string First, string Second, string Third)
    {
        public string Subject => $"basic {First}, {Second}, or {Third}";
        public bool AcceptsSubtype(CardDefinition definition) => MagicRules.HasPrintedBasicLandType(definition, First)
            || MagicRules.HasPrintedBasicLandType(definition, Second) || MagicRules.HasPrintedBasicLandType(definition, Third);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Bant Panorama"] = new("Forest", "Plains", "Island"),
        ["Esper Panorama"] = new("Plains", "Island", "Swamp"),
        ["Grixis Panorama"] = new("Island", "Swamp", "Mountain"),
        ["Jund Panorama"] = new("Swamp", "Mountain", "Forest"),
        ["Naya Panorama"] = new("Mountain", "Forest", "Plains"),
    };
    private static readonly IReadOnlyDictionary<string, Program> Subjects = Programs.Values.ToDictionary(p => p.Subject, StringComparer.Ordinal);
    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool IsSearchSubject(string subject) => Subjects.ContainsKey(subject);
    internal static bool AcceptsBasic(string subject, CardDefinition definition) => definition.HasType("Basic")
        && definition.HasType(MagicCardTypes.Land) && Subjects[subject].AcceptsSubtype(definition);

    private static string[]? ReadFields(string name, string text, Program program)
    {
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        foreach (var tap in TapSymbols)
            foreach (var source in new[] { name, "this land" })
            {
                var start = $"{{1}}, {tap}, Sacrifice {source}: Search your library for a {program.Subject} card";
                if (fields[1] == start + " and put it onto the battlefield tapped. Then shuffle your library."
                    || fields[1] == start + ", put it onto the battlefield tapped, then shuffle.") return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + SearchSuffix, "Fetch a basic land", [new ResourceCost("mana", 1), new TapCost(), new SacrificeCost(1)], [],
                [new EntryLibrarySearchEffect(program.Subject, optionalSearch: false, toBattlefield: true, tapOnArrival: true, forActivation: true)], fields[1]),
        ], [], []);
    }

    private static bool Matches(CardDefinition card, out Program program, out string[] fields)
    {
        fields = [];
        if (!Programs.TryGetValue(card.Name, out program!) || card.Types is not [MagicCardTypes.Land]
            || card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.Costs.Count != 0 || card.ManaColors.Count != 0
            || card.Keywords.Count != 0 || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 }
            || card.RulesText != card.OracleText || MagicCardPool.StaticEffectsOf(card).Count != 0
            || ReadFields(card.Name, card.OracleText, program) is not { } matched) return false;
        fields = matched; return true;
    }

    private static bool SupportsSearch(CardDefinition card, ICardAbility ability, Program program, string text) =>
        ability.Id == card.Id + SearchSuffix && ability.Text == text
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost, SacrificeCost { Count: 1 }],
            Effects: [EntryLibrarySearchEffect { Subject: var subject, OptionalSearch: false, ForSpell: false, ForActivation: true,
                ToBattlefield: true, TapOnArrival: true, MaximumCards: 1, SplitToHand: false, RevealSelected: true,
                ToLibraryTop: false, ExileTargetController: false }] } && subject == program.Subject;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card, out var program, out var fields)
        && SupportsSearch(card, ability, program, fields[1]);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var program, out var fields)
        && pool.GetTargetSpecs(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility search]
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && SupportsSearch(card, search, program, fields[1]);
}
