// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Simple creature-entry triggers that add fixed mana. These are not mana abilities (CR 605.1b).</summary>
internal static class FixedEntryManaRecipe
{
    private const string Suffix = ":entry-fixed-mana";
    private sealed record Program(string Name, string Set, string Number, string Subtypes, int Power, int Generic,
        MagicColors Color, int Amount)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal string Price => FormattableString.Invariant($"{{{Generic}}}{{{Color.Letter()}}}");
        internal MagicMana.ManaCost Cost => new(Generic, [Color]);
        internal IReadOnlyList<string> CurrentTypes { get; } = Array.AsReadOnly(new[] { MagicCardTypes.Creature,
            Name is "Priest of Gix" or "Priest of Urabrask" && !Subtypes.StartsWith("Phyrexian ", StringComparison.Ordinal)
                ? "Phyrexian " + Subtypes : Subtypes });

        internal bool Matches(string name, string set, string number, string? cost, string text)
        {
            if (name != Name || set != Set || number != Number || cost != Price) return false;
            var instruction = ", add " + string.Concat(Enumerable.Repeat($"{{{Color.Letter()}}}", Amount)) + ".";
            return text == $"When {name} enters the battlefield{instruction}"
                || text == $"When {name} enters{instruction}" || text == $"When this creature enters{instruction}";
        }
    }

    private static readonly Program[] Programs =
    [
        new("Akki Rockspeaker", "Champions of Kamigawa", "154", "Goblin Shaman", 1, 1, MagicColors.Red, 1),
        new("Priest of Gix", "Duel Decks: Phyrexia vs. the Coalition", "7", "Human Cleric Minion", 2, 2, MagicColors.Black, 3),
        new("Priest of Gix", "Urza's Saga", "150", "Human Cleric Minion", 2, 2, MagicColors.Black, 3),
        new("Priest of Gix", "Foundations Jumpstart", "121", "Phyrexian Human Cleric Minion", 2, 2, MagicColors.Black, 3),
        new("Priest of Urabrask", "New Phyrexia", "90", "Human Cleric", 2, 2, MagicColors.Red, 3),
        new("Priest of Urabrask", "Game Day", "9", "Human Cleric", 2, 2, MagicColors.Red, 3),
    ];
    private static readonly IReadOnlyDictionary<string, Program> Sources = Programs.ToDictionary(program => program.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is "Akki Rockspeaker" or "Priest of Gix" or "Priest of Urabrask";
    private static Program? Match(CardDefinition definition) => Sources.TryGetValue(definition.Id, out var program)
        && definition.Keywords.Count == 0 && definition.Stats is { Toughness: 1, Extra.Count: 0 }
        && definition.Stats.Power == program.Power && definition.OracleText == definition.RulesText
        && definition.Types.SequenceEqual(program.CurrentTypes)
        && program.Matches(definition.Name, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.OracleText) ? program : null;

    private static Program? Match(XmageCard card) => Sources.TryGetValue(card.Id, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture) && card.Toughness == "1"
        && program.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText)
        && (card.Types.SequenceEqual(program.CurrentTypes) || card.Types.SequenceEqual([MagicCardTypes.Creature, program.Subtypes]))
        ? program : null;

    internal static IReadOnlyList<string> ReadTypes(XmageCard card, IReadOnlyList<string> fallback) =>
        Knows(card.Name) && Match(card) is { } program ? program.CurrentTypes : fallback;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (Match(card) is not { } program)
            return new([], [card.OracleText], []);
        return new([new TriggeredAbility(card.Id + Suffix, "Add " + program.Color + " mana", TriggerType.OnEnterBattlefield,
            [], [], [new AddManaEffect(program.Color, program.Amount)], card.OracleText)], [], []);
    }

    internal static ICardAbility? ReadSpell(CardDefinition definition, MagicMana.ManaCost? cost) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name, [new MagicManaCost(cost ?? program.Cost)],
            [], [], definition.OracleText) : null;

    internal static string? Source(ICardAbility ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0,
          Targets.Count: 0, Effects: [AddManaEffect mana] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && Sources.TryGetValue(ability.Id[..^Suffix.Length], out var program)
        && mana.Color == program.Color && mana.Amount == program.Amount ? program.Id : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Source(ability) == definition.Id
        && ability.Text == definition.OracleText && Match(definition) is not null;

    internal static MagicMana.ManaCost PriceOf(CardDefinition definition) => Sources[definition.Id].Cost;
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptFixedEntryMana(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [TriggeredAbility trigger] && FixedEntryManaRecipe.Supports(definition, trigger)
        && pool.GetTargetSpecs(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Targets.Count == 0
        && spell.Effects.Count == 0 && spell.Activation.Count == 0
        && PriceMatches(pool, definition, spell, FixedEntryManaRecipe.PriceOf(definition).Value,
            FixedEntryManaRecipe.PriceOf(definition).Colors);
}
