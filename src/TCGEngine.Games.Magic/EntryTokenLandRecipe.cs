// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole lands with a tap-mana ability and a fixed token on qualifying entry.</summary>
internal static class EntryTokenLandRecipe
{
    private const string Garden = "Khalni Garden";
    private const string Cabin = "Gingerbread Cabin";
    private const string Mine = "Dwarven Mine";
    internal const string TriggerSuffix = ":entry_plant_token";
    internal const string UntappedTriggerSuffix = ":entry_untapped_token";
    private const string CreatePlant = "create a 0/1 green Plant creature token.";
    private const string PutPlant = "put a 0/1 green Plant creature token onto the battlefield.";
    private const string CreateFood = "create a Food token.";
    private const string CreateDwarf = "create a 1/1 red Dwarf creature token.";
    private static readonly TokenDefinitionSpec Plant = TokenDefinitionReader.Read(CreatePlant)!;
    private static readonly TokenDefinitionSpec Dwarf = TokenDefinitionReader.Read(CreateDwarf)!;
    private sealed record Program(TokenDefinitionSpec Token, MagicColors Color, string Mana, string Trigger, string? RequiredLandType = null)
    {
        public string Suffix => RequiredLandType is null ? TriggerSuffix : UntappedTriggerSuffix;
    }

    internal static bool Knows(string name) => name is Garden or Cabin or Mine;

    private static Program? ReadProgram(string name, string id, string set, string number, IReadOnlyList<string> types, string oracle)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (fields.Length != 3) return null;
        if (name == Garden)
            return types is [MagicCardTypes.Land] && LandEntryRules.IsTappedClause(Garden, types, fields[0])
                && (fields[1] == $"When {Garden} enters the battlefield, {PutPlant}"
                    || fields[1] == $"When {Garden} enters the battlefield, {CreatePlant}" || fields[1] == $"When this land enters, {CreatePlant}")
                && fields[2] is "{T}: Add {G}." or "{tap}: Add {G}."
                ? new(Plant, MagicColors.Green, fields[2], fields[1]) : null;

        var (type, color, token, create) = (name, set, number) switch
        {
            (Cabin, "Throne of Eldraine", "245") or (Cabin, "Commander 2021", "290") =>
                (MagicBasicLands.Forest, MagicColors.Green, FoodTokenRecipe.Token, CreateFood),
            (Mine, "Throne of Eldraine", "243") => (MagicBasicLands.Mountain, MagicColors.Red, Dwarf, CreateDwarf),
            _ => default,
        };
        var symbol = $"{{{color.Letter()}}}";
        if (token is null || types is not [MagicCardTypes.Land, var subtype] || subtype != type
            || id != XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            || fields[0] != $"({{T}}: Add {symbol}.)"
            || fields[1] != $"{name} enters the battlefield tapped unless you control three or more other {type}s."
            || fields[2] != $"When {name} enters the battlefield untapped, {create}") return null;
        // The printed parenthetical is a reminder of the intrinsic mana ability (CR 305.6).
        return new(token, color, $"{{T}}: Add {symbol}.", fields[2], type);
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadProgram(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.OracleText) is not { } program)
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(program.Color)], program.Mana, isManaAbility: true),
            new TriggeredAbility(card.Id + program.Suffix, "Create a " + program.Token.Name + " token", TriggerType.OnEnterBattlefield,
                [], [], [new CreateTokenEffect(program.Token.DefinitionId)], program.Trigger),
        ], [], []);
    }

    private static Program? ReadProgram(CardDefinition card) => card.PrintedManaCost == string.Empty && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.OracleText == card.RulesText
        ? ReadProgram(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.OracleText) : null;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Knows(card.Name) ? ReadProgram(card)?.Token : null;

    internal static bool EntersTapped(MatchState state, CardInstance entering, CardDefinition card) => card.Name is Cabin or Mine
        && ReadProgram(card)?.RequiredLandType is { } type
        // The shared entry hook runs before the source (and any other member of the entry group) is moved.
        && MagicRules.CountCurrentLands(state, entering.Controller, type) < 3;

    internal static bool FiresOnEntry(CardDefinition card, TriggeredAbility trigger, bool enteredTapped) =>
        ReadProgram(card) is { } program && Supports(card, trigger, program) && (program.RequiredLandType is null || !enteredTapped);

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => Knows(card.Name)
        && ReadProgram(card) is { } program && Supports(card, trigger, program);

    private static bool Supports(CardDefinition card, TriggeredAbility trigger, Program program) =>
        trigger.Id == card.Id + program.Suffix && trigger.Text == program.Trigger && trigger.Trigger == TriggerType.OnEnterBattlefield
        && trigger.NeedsOnBattlefield && trigger.Step.Length == 0 && trigger.Conditions.Count == 0
        && trigger.Costs.Count == 0 && trigger.Targets.Count == 0
        && trigger.Effects is [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false,
            CounterType: null, CounterAmount: null } token] && token.TokenDefinitionId == program.Token.DefinitionId;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ReadProgram(card) is { } program
        && pool.GetAbilities(card) is [ActivatedAbility mana, TriggeredAbility trigger] && Supports(card, trigger, program)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && mana.Id == card.Id + ":tap_mana" && mana.Text == program.Mana
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Amount: 1 } effect] } && effect.Color == program.Color;

    internal static bool IsIndependentUntappedTrigger(CardDefinition card, TriggeredAbility trigger) =>
        card.Name is Cabin or Mine && Supports(card, trigger);
}
