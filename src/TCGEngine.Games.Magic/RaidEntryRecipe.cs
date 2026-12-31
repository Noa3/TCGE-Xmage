// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete self-entry programs gated by declaring an attack this turn.</summary>
internal static class RaidEntryRecipe
{
    internal const string Suffix = ":raid-entry";
    private const string AttackLifeSuffix = ":attack-count-life";
    private enum Payoff { Warrior, Reanimate, Draw, HumanSoldier, Clue, MarduMana, Damage, EntryCounter, Bird, Bounce }
    private static readonly DamageTargetSpec AnyTarget = new();
    private static readonly EntryPermanentTargetSpec CreatureTarget = new("creature");
    private const string RigHauler = "Deadeye Rig-Hauler";
    private sealed record Program(string Name, string Set, string Number, int GenericMana, MagicColors[] Colors,
        string Subtypes, int Power, int Toughness, Payoff Effect, string EntryText, string? PrintedKeyword = null,
        string? AttackText = null)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string Cost => (GenericMana == 0 ? "" : FormattableString.Invariant($"{{{GenericMana}}}"))
            + string.Concat(Colors.Select(color => $"{{{color.Letter()}}}"));
        internal string Text => (PrintedKeyword is null ? "" : PrintedKeyword + "$") + EntryText
            + (AttackText is null ? "" : "$" + AttackText);
        internal string[] Keywords => PrintedKeyword switch
        {
            "Flying" => [MagicKeywords.Flying],
            "First strike" => [MagicKeywords.FirstStrike],
            _ => [],
        };
        internal bool Matches(string name, string id, string set, string number, string? cost,
            IReadOnlyList<string> types, string text) => Name == name && Id == id && Set == set && Number == number
                && Cost == cost && types.SequenceEqual([MagicCardTypes.Creature, Subtypes]) && Text == text;
    }

    private static string Legacy(string name, string effect) =>
        $"Raid - When {name} enters the battlefield, if you attacked with a creature this turn, {effect}";
    private static string Modern(string subject, string effect) =>
        $"Raid -- When {subject} enters, if you attacked this turn, {effect}";
    private static string DamageText(string subject) => $"{subject} deals 2 damage to any target.";
    private const string CounterClause = " with a +1/+1 counter on it if you attacked";
    private const string RocAttack = "Whenever Wingmate Roc attacks, you gain 1 life for each attacking creature.";
    private const string RocBird = "create a 3/4 white Bird creature token with flying.";

    private static readonly Program[] Printings =
    [
        new("Mardu Hordechief", "Khans of Tarkir", "17", 2, [MagicColors.White], "Human Warrior", 2, 3, Payoff.Warrior,
            Legacy("Mardu Hordechief", "put a 1/1 white Warrior creature token onto the battlefield.")),
        new("Timely Hordemate", "Khans of Tarkir", "27", 3, [MagicColors.White], "Human Warrior", 3, 2, Payoff.Reanimate,
            Legacy("Timely Hordemate", SmallCreatureReanimationRecipe.Instruction(false))),
        new("Storm Fleet Spy", "Ixalan", "84", 2, [MagicColors.Blue], "Human Pirate", 2, 2, Payoff.Draw,
            Legacy("Storm Fleet Spy", "draw a card.")),
        new("Storm Fleet Spy", "Foundations", "515", 2, [MagicColors.Blue], "Human Pirate", 2, 2, Payoff.Draw,
            Modern("Storm Fleet Spy", "draw a card.")),
        new("Mardu Warshrieker", "Khans of Tarkir", "117", 3, [MagicColors.Red], "Orc Shaman", 3, 3, Payoff.MarduMana,
            Legacy("Mardu Warshrieker", "add {R}{W}{B}.")),
        new("Nightsquad Commando", "Ikoria: Lair of Behemoths", "98", 2, [MagicColors.Black], "Human Soldier", 2, 3, Payoff.HumanSoldier,
            "When Nightsquad Commando enters the battlefield, if you attacked this turn, create a 1/1 white Human Soldier creature token."),
        new("Skyship Buccaneer", "Foundations", "50", 3, [MagicColors.Blue, MagicColors.Blue], "Human Pirate", 4, 3, Payoff.Draw,
            Modern("this creature", "draw a card."), "Flying"),
        new("Fire Nation Raider", "Avatar: The Last Airbender", "135", 3, [MagicColors.Red], "Human Soldier", 4, 2, Payoff.Clue,
            Modern("this creature", "create a Clue token.")),
        new("Mardu Heart-Piercer", "Duel Decks: Speed vs. Cunning", "13", 3, [MagicColors.Red], "Human Archer", 2, 3, Payoff.Damage,
            Legacy("Mardu Heart-Piercer", DamageText("Mardu Heart-Piercer"))),
        new("Mardu Heart-Piercer", "Khans of Tarkir", "116", 3, [MagicColors.Red], "Human Archer", 2, 3, Payoff.Damage,
            Legacy("Mardu Heart-Piercer", DamageText("Mardu Heart-Piercer"))),
        new("Mardu Heart-Piercer", "Jumpstart 2022", "572", 3, [MagicColors.Red], "Human Archer", 2, 3, Payoff.Damage,
            "Raid -- When Mardu Heart-Piercer enters the battlefield, if you attacked this turn, " + DamageText("Mardu Heart-Piercer")),
        new("Storm Fleet Pyromancer", "Ixalan", "163", 4, [MagicColors.Red], "Human Pirate Wizard", 3, 2, Payoff.Damage,
            "Raid/ -- When Storm Fleet Pyromancer enters the battlefield, if you attacked with a creature this turn, " + DamageText("Storm Fleet Pyromancer")),
        new("Storm Fleet Pyromancer", "Jumpstart 2022", "608", 4, [MagicColors.Red], "Human Pirate Wizard", 3, 2, Payoff.Damage,
            "Raid -- When Storm Fleet Pyromancer enters the battlefield, if you attacked this turn, " + DamageText("Storm Fleet Pyromancer")),
        new("Gorehorn Raider", "Foundations", "89", 4, [MagicColors.Red], "Minotaur Pirate", 4, 4, Payoff.Damage,
            Modern("this creature", DamageText("this creature"))),
        new("Storm Fleet Aerialist", "Ixalan", "83", 1, [MagicColors.Blue], "Human Pirate", 1, 2, Payoff.EntryCounter,
            "Raid - Storm Fleet Aerialist enters the battlefield" + CounterClause + " with a creature this turn.", "Flying"),
        new("Rigging Runner", "Ixalan", "157", 0, [MagicColors.Red], "Goblin Pirate", 1, 1, Payoff.EntryCounter,
            "Raid/ — Rigging runner enters the battlefield" + CounterClause + " with a creature this turn.", "First strike"),
        new("Rigging Runner", "Jumpstart 2022", "81", 0, [MagicColors.Red], "Goblin Pirate", 1, 1, Payoff.EntryCounter,
            "Raid -- Rigging Runner enters the battlefield" + CounterClause + " this turn.", "First strike"),
        new("Swaggering Corsair", "Rivals of Ixalan", "119", 2, [MagicColors.Red], "Human Pirate", 2, 2, Payoff.EntryCounter,
            "Raid &mdash; Swaggering Corsair enters the battlefield" + CounterClause + " with a creature this turn."),
        new("Swaggering Corsair", "Jumpstart 2022", "611", 2, [MagicColors.Red], "Human Pirate", 2, 2, Payoff.EntryCounter,
            "Raid -- Swaggering Corsair enters the battlefield" + CounterClause + " this turn."),
        new("Goblin Boarders", "Foundations", "87", 2, [MagicColors.Red], "Goblin Pirate", 3, 2, Payoff.EntryCounter,
            "Raid -- This creature enters" + CounterClause + " this turn."),
        new("Wingmate Roc", "Khans of Tarkir", "31", 3, [MagicColors.White, MagicColors.White], "Bird", 3, 4, Payoff.Bird,
            Legacy("Wingmate Roc", "put a 3/4 white Bird creature token with flying onto the battlefield."), "Flying", RocAttack),
        new("Wingmate Roc", "Commander 2019", "78", 3, [MagicColors.White, MagicColors.White], "Bird", 3, 4, Payoff.Bird,
            "Raid — When Wingmate Roc enters the battlefield, if you attacked with a creature this turn, " + RocBird, "Flying", RocAttack),
        new(RigHauler, "Rivals of Ixalan", "36", 3, [MagicColors.Blue], "Human Pirate", 3, 2, Payoff.Bounce,
            "Raid— When Deadeye Rig-Hauler enters the battlefield, if you attacked with a creature this turn, you may return target creature to its owner's hand."),
    ];

    private static readonly TokenDefinitionSpec Warrior = TokenDefinitionReader.Read("create a 1/1 white Warrior creature token.")!;
    private static readonly TokenDefinitionSpec FlyingBird = TokenDefinitionReader.Read(RocBird)
        ?? throw new InvalidOperationException("The Wingmate Roc Bird token is unreadable.");
    private static readonly TokenDefinitionSpec HumanSoldier = TokenDefinitionReader.Read("create a 1/1 white Human Soldier creature token.")!;
    internal static bool Knows(string name) => Printings.Any(program => program.Name == name);
    internal static bool HasDamage(string name) => Printings.Any(program => program.Name == name && program.Effect == Payoff.Damage);
    internal static bool HasBounce(string name) => name == RigHauler;

    private static Program? Match(CardDefinition card) => card.OracleText == card.RulesText && card.Stats.Extra.Count == 0
        ? Printings.FirstOrDefault(program => program.Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
                card.PrintedManaCost, card.Types, card.OracleText) && card.Stats.Power == program.Power
            && card.Stats.Toughness == program.Toughness && card.ManaValue == program.GenericMana
            && card.Keywords.SequenceEqual(program.Keywords)) : null;

    private static TokenDefinitionSpec? TokenFor(Payoff? payoff) => payoff switch
    {
        Payoff.Warrior => Warrior,
        Payoff.Bird => FlyingBird,
        Payoff.HumanSoldier => HumanSoldier,
        Payoff.Clue => InvestigateRecipe.Clue,
        _ => null,
    };
    internal static TokenDefinitionSpec? TokenOf(CardDefinition definition) => TokenFor(Match(definition)?.Effect);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        var program = Printings.FirstOrDefault(printing => printing.Matches(card.Name, card.Id, card.SetName,
            card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            && card.Power == printing.Power.ToString(System.Globalization.CultureInfo.InvariantCulture)
            && card.Toughness == printing.Toughness.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (program is null || card.Loyalty is not null) return new([], [card.OracleText], []);
        // An as-entry replacement has no waiting or stacked trigger (CR 614.1c).
        if (program.Effect == Payoff.EntryCounter) return new([], [], program.Keywords);
        IEffect[] effects = TokenFor(program.Effect) is { } token ? [new CreateTokenEffect(token.DefinitionId, 1)] : program.Effect switch
        {
            Payoff.Reanimate => [new ReturnGraveyardCreatureToBattlefieldEffect()],
            Payoff.Draw => [new DrawCardsEffect(1)],
            Payoff.Damage => [new DamageTargetEffect(2)],
            Payoff.Bounce => [new OptionalEntryBounceEffect()],
            // An entry-triggered ability does not qualify as a triggered mana ability (CR 605.1b).
            Payoff.MarduMana => [new AddManaEffect(MagicColors.Red), new AddManaEffect(MagicColors.White), new AddManaEffect(MagicColors.Black)],
            _ => throw new InvalidOperationException("An attack-gated entry program has no payoff."),
        };
        var label = program.EntryText.StartsWith("Raid", StringComparison.Ordinal) ? " — raid" : " — entry";
        ITargetSpec[] targets = program.Effect switch
        {
            Payoff.Reanimate => [SmallCreatureReanimationRecipe.Target],
            Payoff.Damage => [AnyTarget],
            Payoff.Bounce => [CreatureTarget],
            _ => [],
        };
        var entry = new TriggeredAbility(card.Id + Suffix, card.Name + label, TriggerType.OnEnterBattlefield,
            [], targets, effects, program.EntryText);
        return new(program.AttackText is { } attackText
            ? [entry, new TriggeredAbility(card.Id + AttackLifeSuffix, card.Name + " — gain life", TriggerType.OnAttacks,
                [], [], [new ChangeLifeEffect(new CountAttackingCreatures())], attackText, [new BattleCryRecipe.SelfDeclaredAttackCondition()])]
            : [entry], [], program.Keywords);
    }

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility trigger
        && trigger.Id.EndsWith(Suffix, StringComparison.Ordinal) ? trigger.Id[..^Suffix.Length] : null;
    internal static string? AttackLifeSource(ICardAbility? ability) => ability is TriggeredAbility trigger
        && trigger.Id.EndsWith(AttackLifeSuffix, StringComparison.Ordinal) ? trigger.Id[..^AttackLifeSuffix.Length] : null;
    internal static string? DrawSource(ICardAbility? ability) => ability is { Effects: [DrawCardsEffect { Count: 1, Who: null }] }
        ? Source(ability) : null;
    internal static bool IsReanimation(ICardAbility ability) => Source(ability) is not null && SmallCreatureReanimationRecipe.HasInstruction(ability);
    internal static bool IsBounce(ICardAbility ability) => Source(ability) is not null && ability.Targets is [var target]
        && ReferenceEquals(target, CreatureTarget) && ability.Effects is [OptionalEntryBounceEffect];
    internal static bool IsDamage(ICardAbility ability) => Source(ability) is not null && ability.Targets is [var target]
        && ReferenceEquals(target, AnyTarget) && ability.Effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 },
            Preventable: true, SourceName: "{this}", BoundSourceColors: null, UnpreventableAtX: null }];

    internal static bool Supports(CardDefinition definition, TriggeredAbility trigger) => Match(definition) is { } program
        && (SupportsEntry(definition, trigger, program) || SupportsAttackLife(definition, trigger, program));

    private static bool SupportsEntry(CardDefinition definition, TriggeredAbility trigger, Program program) =>
        Source(trigger) == definition.Id && trigger.Text == program.EntryText
        && trigger is { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0 }
        && (program.Effect switch
        {
            Payoff.Warrior or Payoff.HumanSoldier or Payoff.Clue or Payoff.Bird => trigger is { Targets.Count: 0,
                Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token] }
                && token.TokenDefinitionId == TokenFor(program.Effect)?.DefinitionId,
            Payoff.Reanimate => IsReanimation(trigger),
            Payoff.Damage => IsDamage(trigger),
            Payoff.Bounce => IsBounce(trigger),
            Payoff.Draw => trigger.Targets.Count == 0 && DrawSource(trigger) is not null,
            Payoff.MarduMana => trigger is { Targets.Count: 0, Effects: [AddManaEffect { Color: MagicColors.Red, Amount: 1 },
                AddManaEffect { Color: MagicColors.White, Amount: 1 }, AddManaEffect { Color: MagicColors.Black, Amount: 1 }] },
            _ => false,
        });

    private static bool SupportsAttackLife(CardDefinition definition, TriggeredAbility trigger, Program program) =>
        program.AttackText is { } text && AttackLifeSource(trigger) == definition.Id && trigger.Text == text
        && trigger is { Trigger: TriggerType.OnAttacks, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions: [BattleCryRecipe.SelfDeclaredAttackCondition], Effects: [ChangeLifeEffect { Who: null, Value: CountAttackingCreatures }] };

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && HasProgram(pool, definition, program);

    internal static bool EntersWithCounter(MagicCardPool pool, CardDefinition definition) => Match(definition) is { Effect: Payoff.EntryCounter } program
        && HasProgram(pool, definition, program);

    private static bool HasProgram(MagicCardPool pool, CardDefinition definition, Program program) =>
        (pool.GetAbilities(definition) switch
        {
            [] => program.Effect == Payoff.EntryCounter,
            [TriggeredAbility entry] => program.AttackText is null && SupportsEntry(definition, entry, program),
            [TriggeredAbility entry, TriggeredAbility attack] => SupportsEntry(definition, entry, program)
                && SupportsAttackLife(definition, attack, program) && pool.HasRuntimeTokenDefinition(FlyingBird.DefinitionId),
            _ => false,
        })
        && pool.GetManaCost(definition) is var mana && mana.Value == program.GenericMana && mana.Colors.SequenceEqual(program.Colors)
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null;

    private sealed record CountAttackingCreatures : IDynamicValue
    {
        // Include any current attacking creature, not only those controlled by the trigger controller.
        public int Amount(MatchState state, AbilityResolution resolution) => state.Battlefields.Count(card => card.IsAttacking
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature));
        public string Describe() => "the number of attacking creatures";
    }
}
