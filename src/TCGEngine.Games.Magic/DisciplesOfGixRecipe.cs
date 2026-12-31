// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DisciplesOfGixRecipe
{
    internal const string Name = "Disciples of Gix";
    private const string Printing = "disciples-of-gix|the-brothers-war";
    private const string Suffix = ":trigger0";
    private const string Price = "{4}{B}{B}";
    private const string Body = ", search your library for up to three artifact cards, put them into your graveyard, then shuffle.";
    private const string Legacy = "When Disciples of Gix enters the battlefield" + Body;
    private const string Current = "When this creature enters" + Body;

    private static bool Matches(string id, string name, string? set, string? collector, string? cost,
        IReadOnlyList<string> types, string text) => id == Printing && name == Name && set == "The Brothers' War"
        && collector == "90" && cost == Price && types is [MagicCardTypes.Creature, "Phyrexian Human"]
        && text is Legacy or Current;

    internal static bool HasPrintedProgram(XmageCard card) => card.Power == "4" && card.Toughness == "4" && card.Loyalty is null
        && Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new TriggeredAbility(card.Id + Suffix, "Triggered ability", TriggerType.OnEnterBattlefield,
            [], [], [new DisciplesOfGixSearchEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: Printing + Suffix, Text: Legacy or Current, Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true,
        Step: "", Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, Effects: [DisciplesOfGixSearchEffect],
    } ? Printing : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Source(ability) == card.Id
        && card.RulesText == card.OracleText && card.OracleText == ability.Text
        && card.Stats is { Power: 4, Toughness: 4, Extra.Count: 0 } && card.Keywords.Count == 0
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card) is [TriggeredAbility entry]
        && Supports(card, entry) && pool.GetManaCost(card) is { Value: 4, Colors: [MagicColors.Black, MagicColors.Black] }
        && card.Costs is [MagicManaCost { Cost: { Value: 4, Colors: [MagicColors.Black, MagicColors.Black] } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}

internal sealed class DisciplesOfGixSearchEffect() : EntryLibrarySearchEffect("artifact", optionalSearch: false, revealSelected: false)
{
    public override int MaximumCards => 3;
    public override string Id => base.Id + ":graveyard:max3";
}
