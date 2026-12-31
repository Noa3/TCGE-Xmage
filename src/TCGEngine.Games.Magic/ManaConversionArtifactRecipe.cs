// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Entry draws and paid mana conversion on complete artifact programs.</summary>
internal static class ManaConversionArtifactRecipe
{
    private const string Stone = "Kaleidostone", Egg = "Golden Egg", Pizza = "Omni-Cheese Pizza";
    private const string EntrySuffix = ":trigger0", ManaSuffix = ":ability", LifeSuffix = ":sacrifice_gain_life";
    private static readonly MagicColors[] Palette = [MagicColors.White, MagicColors.Blue, MagicColors.Black, MagicColors.Red, MagicColors.Green];

    private sealed record Program(string Name, string Set, string Number, string Entry, string Mana, string? Life = null)
    {
        internal bool IsFood => Life is not null;
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string Text => Life is null ? Entry + "$" + Mana : Entry + "$" + Mana + "$" + Life;
        internal int Price => IsFood ? 1 : 5;
        internal bool Matches(string name, string set, string number, string? price, IReadOnlyList<string> types, string text) =>
            Name == name && Set == set && Number == number && price == "{2}" && text == Text
            && (IsFood ? types is [MagicCardTypes.Artifact, "Food"] : types is [MagicCardTypes.Artifact]);
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Program[]
    {
        new(Stone, "Conflux", "137", "When Kaleidostone enters the battlefield, draw a card.",
            "{5}, {tap}, Sacrifice Kaleidostone: Add {W}{U}{B}{R}{G}."),
        new(Egg, "Throne of Eldraine", "220", "When Golden Egg enters the battlefield, draw a card.",
            "{1}, {T}, Sacrifice Golden Egg: Add one mana of any color.", "{2}, {T}, Sacrifice Golden Egg: You gain 3 life."),
        new(Pizza, "Teenage Mutant Ninja Turtles", "176", "When this artifact enters, draw a card.",
            "{1}, {T}, Sacrifice this artifact: Add one mana of any color.", "{2}, {T}, Sacrifice this artifact: You gain 3 life."),
    }.ToDictionary(program => program.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Stone or Egg or Pizza;
    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Id, out var program)
        && card.RulesText == card.OracleText && card.Keywords.Count == 0 && card.ManaColors.Count == 0 && card.ManaValue == 2
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && program.Matches(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? program : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Programs.TryGetValue(card.Id, out var program) || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !program.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var entry = new TriggeredAbility(card.Id + EntrySuffix, "Triggered ability", TriggerType.OnEnterBattlefield,
            [], [], [new DrawCardsEffect(1)], program.Entry);
        IEffect[] output = program.IsFood ? [new AddAnyManaEffect()] : Palette.Select(color => (IEffect)new AddManaEffect(color, 1)).ToArray();
        var mana = new ActivatedAbility(card.Id + ManaSuffix, program.IsFood ? "Add one mana of any color" : "Add {W}{U}{B}{R}{G}",
            Costs(program.Price), [], output, program.Mana, isManaAbility: true);
        return program.Life is { } life
            ? new([entry, mana, new ActivatedAbility(card.Id + LifeSuffix, "Gain 3 life", Costs(2), [], [new ChangeLifeEffect(3)], life)], [], [])
            : new([entry, mana], [], []);
    }

    private static ICost[] Costs(int generic) => [new MagicManaCost(new(generic, [])), new TapCost(), new SacrificeCost(1)];
    private static bool MatchesCosts(ICardAbility ability, int price) => ability.Costs is
        [MagicManaCost { Cost: { Value: var generic, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }] && generic == price;

    internal static string? EntrySource(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Conditions.Count: 0, Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }] }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal) && Programs.TryGetValue(ability.Id[..^EntrySuffix.Length], out var program)
        && ability.Text == program.Entry ? program.Id : null;
    internal static bool SupportsEntry(CardDefinition card, TriggeredAbility ability) => EntrySource(ability) == card.Id && Match(card) is not null;

    private static bool SupportsMana(Program program, ActivatedAbility ability) => ability.IsManaAbility
        && ability.Id == program.Id + ManaSuffix && ability.Text == program.Mana && MatchesCosts(ability, program.Price)
        && (program.IsFood ? ability.Effects is [AddAnyManaEffect { Amount: 1 } any] && any.Choices.SequenceEqual(Palette)
            : ability.Effects.Count == Palette.Length && ability.Effects.Zip(Palette).All(pair =>
                pair.First is AddManaEffect { Amount: 1 } add && add.Color == pair.Second));
    private static bool SupportsLife(Program program, ActivatedAbility ability) => !ability.IsManaAbility && program.Life is not null
        && ability.Id == program.Id + LifeSuffix && ability.Text == program.Life && MatchesCosts(ability, 2)
        && ability.Effects is [ChangeLifeEffect { Value: StaticValue { Value: 3 }, Who: null }];
    private static bool IsActivation(ActivatedAbility ability) => ability is { CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0 };
    internal static bool SupportsActivation(CardDefinition card, ActivatedAbility ability) => Match(card) is { } program
        && IsActivation(ability) && (SupportsMana(program, ability) || SupportsLife(program, ability));
    internal static int ModeCount(ActivatedAbility ability) => ability.IsManaAbility && ability.Effects is [AddAnyManaEffect] ? 1 : 0;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.GetManaCost(card) is { Value: 2, Colors.Count: 0 } && pool.GetTargetSpecs(card).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && (program.IsFood
            ? pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility mana, ActivatedAbility life]
                && SupportsEntry(card, entry) && IsActivation(mana) && SupportsMana(program, mana) && IsActivation(life) && SupportsLife(program, life)
            : pool.GetAbilities(card) is [TriggeredAbility singleEntry, ActivatedAbility fixedMana]
                && SupportsEntry(card, singleEntry) && IsActivation(fixedMana) && SupportsMana(program, fixedMana));
}
