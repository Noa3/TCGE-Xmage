// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Creature spells whose complete non-keyword rules are one opponent-wide entry discard.</summary>
internal static class EachOpponentDiscardEntryRecipe
{
    private const string Suffix = ":entry-each-opponent-discards";
    private const string Instruction = "each opponent discards a card.";
    private sealed record Program(string Name, string Subtypes, bool Artifact, params (string Set, string Number)[] Printings)
    {
        internal string[] Types => Artifact ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, Subtypes] : [MagicCardTypes.Creature, Subtypes];
        internal string Id(string set) => XmageCard.Slug(Name) + "|" + XmageCard.Slug(set);
        internal bool Matches(string id, string name, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
            Name == name && Printings.Contains((set, number)) && id == Id(set) && cost == "{1}{B}" && types.SequenceEqual(Types)
            && (text == $"When {name} enters the battlefield, {Instruction}" || text == $"When {name} enters, {Instruction}"
                || text == "When this creature enters, " + Instruction);
    }

    private static readonly Program[] Programs =
    [
        new("Burglar Rat", "Rat", false, ("Guilds of Ravnica", "64"), ("Jumpstart", "214"), ("Jumpstart 2022", "384"), ("Foundations", "170")),
        new("Elderfang Disciple", "Elf Cleric", false, ("Kaldheim", "93"), ("Foundations Jumpstart", "432")),
        new("Virus Beetle", "Insect", true, ("Kamigawa: Neon Dynasty", "128"), ("Foundations Jumpstart", "509"), ("Edge of Eternities", "124")),
        new("Hecteyes", "Ooze Horror", false, ("Final Fantasy", "103")),
        new("Stony-Voiced Goblins", "Goblin Bard", false, ("The Hobbit", "85")),
        new("Rank Rat", "Zombie Rat", false, ("Reality Fracture", "61")),
    ];
    private static readonly IReadOnlyDictionary<string, Program> ByName = Programs.ToDictionary(p => p.Name, StringComparer.Ordinal);
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Black]);

    internal static bool Knows(string name) => ByName.ContainsKey(name);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!ByName.TryGetValue(card.Name, out var program) || card.Power != "1" || card.Toughness != "1" || card.Loyalty is not null
            || !program.Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, "Each opponent discards a card", TriggerType.OnEnterBattlefield,
            [], [], [new EachOpponentDiscardEffect()], card.OracleText)], [], []);
    }

    private static bool Matches(CardDefinition definition) => ByName.TryGetValue(definition.Name, out var program)
        && definition.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 } && definition.Keywords.Count == 0
        && definition.OracleText == definition.RulesText
        && program.Matches(definition.Id, definition.Name, definition.SetCode, definition.CollectorNumber,
            definition.PrintedManaCost, definition.Types, definition.OracleText);

    internal static string? Source(ICardAbility ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
          Conditions.Count: 0, Effects: [EachOpponentDiscardEffect] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Source(ability) == definition.Id
        && ability.Text == definition.OracleText && Matches(definition);

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? price) => Matches(definition)
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(price ?? Price)], [], [], definition.OracleText) : null;
}

/// <summary>A terminal instruction run by Magic's private APNAP choice handler.</summary>
internal sealed class EachOpponentDiscardEffect : EffectComponent
{
    public override string Id => "each-opponent-discard:one";
    public override string Describe() => "each opponent discards a card";
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("The Magic resolution dispatcher must run an opponent-wide discard.");
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptEachOpponentDiscard(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && EachOpponentDiscardEntryRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0
        && spell.Effects.Count == 0 && spell.Activation.Count == 0 && PriceMatches(pool, definition, spell, 1, [MagicColors.Black]);
}
