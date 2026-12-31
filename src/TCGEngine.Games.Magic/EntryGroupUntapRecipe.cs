// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete flash creature with a target-free controlled-creature untap on entry.</summary>
internal static class EntryGroupUntapRecipe
{
    private const string Name = "Village Bell-Ringer";
    private const string Suffix = ":entry_group_untap";
    private const string Cost = "{2}{W}";
    private const string Body = "When Village Bell-Ringer enters the battlefield, untap all creatures you control.";
    private const string ShortText = "Flash$" + Body;
    private const string ReminderText = "Flash (You may cast this spell any time you could cast an instant.)$" + Body;
    private sealed record Printing(string Set, string Number, string Text)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
    }

    private static readonly Printing[] Printings =
    [
        new("Innistrad", "41", ReminderText),
        new("Duel Decks: Blessed vs. Cursed", "22", ReminderText),
        new("March of the Machine Commander", "216", ShortText),
        new("Tales of Middle-earth Commander", "181", ShortText),
    ];

    internal static bool Knows(string name) => name == Name;

    private static bool MatchesPrinting(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        cost == Cost && types is [MagicCardTypes.Creature, "Human Scout"]
        && Printings.Any(p => id == p.Id && set == p.Set && number == p.Number && text == p.Text);

    internal static OracleInterpreter.Result Read(XmageCard card) => Knows(card.Name) && card.Loyalty is null
        && card.Power == "1" && card.Toughness == "4"
        && MatchesPrinting(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        ? new([new TriggeredAbility(card.Id + Suffix, Name, TriggerType.OnEnterBattlefield, [], [],
            [new UntapControlledCreaturesEffect()], Body)], [], [MagicKeywords.Flash])
        : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
        { Name: Name, Text: Body, Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Conditions.Count: 0, Targets.Count: 0, Effects: [UntapControlledCreaturesEffect] }
        && Printings.Any(p => ability.Id == p.Id + Suffix) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Knows(card.Name) && Source(ability) == card.Id
        && card.Stats is { Power: 1, Toughness: 4, Extra.Count: 0 } && card.ManaValue == 2
        && card.OracleText == card.RulesText && card.Keywords.Count == 1 && card.HasKeyword(MagicKeywords.Flash)
        && MatchesPrinting(card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Knows(card.Name)
        && pool.GetAbilities(card) is [TriggeredAbility entry] && Supports(card, entry)
        && pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.White] }
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.White] } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}
