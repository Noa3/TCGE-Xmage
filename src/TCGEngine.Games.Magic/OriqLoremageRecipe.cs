// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact bindings for the two bundled Strixhaven printings of Oriq Loremage.</summary>
internal static class OriqLoremageRecipe
{
    internal const string Name = "Oriq Loremage";
    private const string Printing = "oriq-loremage|strixhaven-school-of-mages";
    private const string Extended = Printing + "#1";
    private const string Suffix = ":ability";
    private const string BaseActivation = Printing + Suffix, ExtendedActivation = Extended + Suffix;
    private const string Set = "Strixhaven: School of Mages";
    private const string Cast = "{2}{B}{B}";
    private const string TextPrefix = "{T}: Search your library for a card, put it into your graveyard, then shuffle. If it's an instant or sorcery card, put a +1/+1 counter on ";
    private const string BundledText = TextPrefix + "Oriq Loremage.";
    private const string OracleText = TextPrefix + "this creature.";

    private static bool Matches(string id, string name, string? set, string? number, string? price, IReadOnlyList<string> types, string text) =>
        name == Name && set == Set && (id, number) is (Printing, "80") or (Extended, "304")
        && price == Cast && types is [MagicCardTypes.Creature, "Human Warlock"] && text is BundledText or OracleText;

    internal static bool HasPrintedProgram(XmageCard card) => card.Power == "3" && card.Toughness == "3" && card.Loyalty is null
        && Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new ActivatedAbility(card.Id + Suffix, "Search your library for a card", [new TapCost()], [],
            [new OriqLoremageSearchEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: BaseActivation or ExtendedActivation, Text: BundledText or OracleText,
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [TapCost], Effects: [OriqLoremageSearchEffect],
    } ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Source(ability) == card.Id
        && card.OracleText == card.RulesText && ability.Text == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 3, Toughness: 3, Extra.Count: 0 }
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card) is [var ability]
        && Supports(card, ability) && pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.Black, MagicColors.Black] }
        && card.Costs is [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Black, MagicColors.Black] } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}

internal sealed class OriqLoremageSearchEffect() : GraveyardLibrarySearchEffect(StackItemKind.ActivatedAbility)
{
    public override string Id => base.Id + ":instant-or-sorcery-counter";
}
