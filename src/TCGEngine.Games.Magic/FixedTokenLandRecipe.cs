// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Untapped colorless lands that can separately pay to create one fixed creature token.</summary>
internal static class FixedTokenLandRecipe
{
    private const string Keep = "Kher Keep";
    private const string City = "Vitu-Ghazi, the City-Tree";
    private const string Factory = "Urza's Factory";
    private const string Suffix = ":create_token";
    private const string Kobold = "a 0/1 red Kobold creature token";
    private const string KoboldsOfKherKeep = "Kobolds of Kher Keep";
    private const string Saproling = "a 1/1 green Saproling creature token";
    private const string AssemblyWorker = "a 2/2 colorless Assembly-Worker artifact creature token";

    private sealed record Program(string PriceText, MagicMana.ManaCost Price, string TokenText, TokenDefinitionSpec Token);
    private static readonly Program KeepProgram = new("{1}{R}", new(1, [MagicColors.Red]),
        Kobold + " named " + KoboldsOfKherKeep,
        ReadToken(Kobold) with { PrintedName = KoboldsOfKherKeep, UseDefaultCreatureName = false });
    private static readonly Program CityProgram = new("{2}{G}{W}", new(2, [MagicColors.Green, MagicColors.White]), Saproling, ReadToken(Saproling));
    private static readonly Program FactoryProgram = new("{7}", new(7, []), AssemblyWorker, ReadToken(AssemblyWorker));

    internal static TokenDefinitionSpec KherKeepToken => KeepProgram.Token;

    private static TokenDefinitionSpec ReadToken(string noun) => TokenDefinitionReader.Read($"Create {noun}.")
        ?? throw new InvalidOperationException("The fixed land token could not be read.");

    private static Program? ForName(string name) => name switch
    {
        Keep => KeepProgram, City => CityProgram, Factory => FactoryProgram, _ => null,
    };
    internal static bool Knows(string name) => ForName(name) is not null;

    private static bool MatchesTypes(string name, IReadOnlyList<string> types) => name switch
    {
        Keep => types is ["Legendary", MagicCardTypes.Land],
        City => types is [MagicCardTypes.Land],
        // The shared land subtype query already recognizes both historical spellings of Urza's.
        Factory => types is [MagicCardTypes.Land, "Urza's" or "Urza s" or "Urza’s"],
        _ => false,
    };

    private static string[]? Fields(string oracle, Program program)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not ["{T}: Add {C}." or "{tap}: Add {C}.", var activation]) return null;
        foreach (var tap in new[] { "{T}", "{tap}" })
        {
            var header = $"{program.PriceText}, {tap}: ";
            if (activation == header + $"Create {program.TokenText}."
                || activation == header + $"Put {program.TokenText} onto the battlefield.") return fields;
        }
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (ForName(card.Name) is not { } program || !MatchesTypes(card.Name, card.Types)
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || Fields(card.OracleText, program) is not { } fields) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, "Create token", [new MagicManaCost(program.Price), new TapCost()], [],
                [new CreateTokenEffect(program.Token.DefinitionId)], fields[1]),
        ], [], []);
    }

    private static string[]? Fields(CardDefinition card, Program program) => MatchesTypes(card.Name, card.Types)
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        ? Fields(card.OracleText, program) : null;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => ForName(card.Name) is { } program
        && Fields(card, program) is not null ? program.Token : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ForName(card.Name) is { } program
        && Fields(card, program) is { } fields && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility create]
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && mana.Id == card.Id + ":tap_mana" && mana.Text == fields[0]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && create.Id == card.Id + Suffix && create.Text == fields[1]
        && create is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost cost, TapCost],
            Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token] }
        && cost.Cost.Value == program.Price.Value && cost.Cost.Colors.SequenceEqual(program.Price.Colors)
        && token.TokenDefinitionId == program.Token.DefinitionId && pool.RuntimeTokenDefinitionOf(program.Token.DefinitionId) is not null;
}
