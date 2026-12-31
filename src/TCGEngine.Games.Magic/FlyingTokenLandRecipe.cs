// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Colorless lands with a separate paid activation that creates ordinary flying artifact tokens.</summary>
internal static class FlyingTokenLandRecipe
{
    private const string Suffix = ":create_flying_artifacts";
    private const int Price = 5;
    private const string Gargoyle = "a 3/4 colorless Gargoyle artifact creature token with flying";
    private const string Thopters = "two 1/1 colorless Thopter artifact creature tokens with flying";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];
    private sealed record Program(string TokenText, int Count, TokenDefinitionSpec Token);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Gargoyle Castle"] = new(Gargoyle, 1, ReadToken(Gargoyle)),
        ["Foundry of the Consuls"] = new(Thopters, 2, ReadToken(Thopters)),
    };

    private static TokenDefinitionSpec ReadToken(string text) => TokenDefinitionReader.Read($"Create {text}.")
        ?? throw new InvalidOperationException("The fixed flying artifact token could not be read.");
    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static string[]? ReadFields(string name, string oracle, Program program)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 2 || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        foreach (var tap in TapSymbols)
            foreach (var subject in new[] { name, "this land" })
            {
                var header = $"{{5}}, {tap}, Sacrifice {subject}: ";
                if (fields[1] == header + $"Create {program.TokenText}."
                    || fields[1] == header + $"Put {program.TokenText} onto the battlefield.") return fields;
            }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, program.Count == 1 ? "Create a Gargoyle token" : "Create two Thopter tokens",
                [new MagicManaCost(new MagicMana.ManaCost(Price, [])), new TapCost(), new SacrificeCost(1)], [],
                [new BattlefieldTokenGroupEffect(program.Token.DefinitionId, program.Count)], fields[1]),
        ], [], []);
    }

    private static string[]? ReadFields(CardDefinition card, Program program) => card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        ? ReadFields(card.Name, card.OracleText, program) : null;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && ReadFields(card, program) is not null ? program.Token : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && ReadFields(card, program) is { } fields && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility create]
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && create.Id == card.Id + Suffix && create.Text == fields[1]
        && create is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }], Effects: [BattlefieldTokenGroupEffect { Tapped: false } group] }
        && cost.Cost.Value == Price && cost.Cost.Colors.Count == 0 && group.Count == program.Count
        && group.TokenDefinitionId == program.Token.DefinitionId && pool.RuntimeTokenDefinitionOf(program.Token.DefinitionId) is not null;
}
