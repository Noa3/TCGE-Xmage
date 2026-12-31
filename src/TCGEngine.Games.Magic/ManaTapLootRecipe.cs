// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact creature printings that pay mana and tap to draw, then discard.</summary>
internal static class ManaTapLootRecipe
{
    private const string Text = "{1}, {T}: Draw a card, then discard a card.";
    private const string BlueText = "{1}{U}, {T}: Draw a card, then discard a card.";
    private const string Suffix = ":mana-tap-loot";
    private sealed record Printing(string Name, string Edition, string Number, string Subtype, string Cost, int Generic, int Power, int Toughness,
        bool BlueActivation = false, bool FlyingVigilance = false, string Variant = "")
    {
        public string ActivationText => BlueActivation ? BlueText : Text;
        public string OracleText => FlyingVigilance ? "Flying, vigilance$" + ActivationText : ActivationText;
        public IReadOnlyList<string> Keywords => FlyingVigilance ? [MagicKeywords.Flying, MagicKeywords.Vigilance] : [];
    }

    private static readonly Printing[] Printings =
    [
        new("Facet Reader", "Ikoria: Lair of Behemoths", "50", "Human Wizard", "{1}{U}", 1, 1, 2),
        new("Dragonborn Looter", "Commander Legends: Battle for Baldur's Gate", "65", "Dragon Rogue", "{1}{U}", 1, 1, 2),
        new("Captain of Umbar", "The Lord of the Rings: Tales of Middle-earth", "45", "Human Pirate", "{2}{U}", 2, 2, 3),
        new("A-Dragonborn Looter", "Alchemy Horizons: Baldur's Gate", "A-117", "Dragon Rogue", "{U}", 0, 1, 2),
        new("Dragonborn Looter", "Alchemy Horizons: Baldur's Gate", "117", "Dragon Rogue", "{1}{U}", 1, 1, 2),
        new("Captain of Umbar", "The Hobbit Eternal", "173", "Human Pirate", "{2}{U}", 2, 2, 3),
        new("Erratic Visionary", "War of the Spark", "48", "Human Wizard", "{1}{U}", 1, 1, 3, BlueActivation: true),
        new("Erratic Visionary", "Jumpstart", "150", "Human Wizard", "{1}{U}", 1, 1, 3, BlueActivation: true),
        new("Soothsayer Adept", "Strixhaven: School of Mages", "55", "Merfolk Wizard", "{1}{U}", 1, 1, 3, BlueActivation: true),
        new("Teferi's Protege", "Core Set 2021", "77", "Human Wizard", "{2}{U}", 2, 2, 3, BlueActivation: true),
        new("Teferi's Protege", "Core Set 2021", "295", "Human Wizard", "{2}{U}", 2, 2, 3, BlueActivation: true, Variant: "#1"),
        new("Teferi's Protege", "Jumpstart 2022", "359", "Human Wizard", "{2}{U}", 2, 2, 3, BlueActivation: true),
        new("Strix Lookout", "Foundations", "52", "Bird", "{1}{U}", 1, 1, 2, BlueActivation: true, FlyingVigilance: true),
    ];

    internal static bool Knows(string name) => Printings.Any(printing => printing.Name == name);

    private static Printing? Match(string name, string id, string? edition, string? number, string? cost,
        IReadOnlyList<string> types, string text) => types is [MagicCardTypes.Creature, var subtype] && edition is not null
        ? Array.Find(Printings, printing => printing.Name == name && printing.Edition == edition && printing.Number == number
            && printing.Subtype == subtype && printing.Cost == cost && text == printing.OracleText
            && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(edition) + printing.Variant)
        : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is { } printing
        && card.Loyalty is null && card.Power == printing.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == printing.Toughness.ToString(CultureInfo.InvariantCulture)
            ? new([new ActivatedAbility(card.Id + Suffix, "Draw a card, then discard a card",
                [printing.BlueActivation ? new MagicManaCost(new MagicMana.ManaCost(1, [MagicColors.Blue])) : new ResourceCost("mana", 1), new TapCost()],
                [], [new DrawCardsEffect(1), new DiscardEffect(1)], printing.ActivationText)], [], printing.Keywords)
            : new([], [card.OracleText], []);

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Targets.Count: 0, Activation.Count: 0,
            Effects: [DrawCardsEffect { Value: StaticValue { Value: 1 }, Who: null }, DiscardEffect { Count: 1, Whom: null }],
        } activation
        && activation.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && (activation.Text == Text && activation.Costs is [ResourceCost { ResourceType: "mana", Amount: 1 }, TapCost]
            || activation.Text == BlueText && activation.Costs is [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.Blue] } }, TapCost]);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        Match(definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText) is { } printing
        && definition.RulesText == printing.OracleText && definition.Keywords.SequenceEqual(printing.Keywords)
        && definition.ManaValue == printing.Generic
        && definition.Stats is { Power: var power, Toughness: var toughness, Extra.Count: 0 }
        && power == printing.Power && toughness == printing.Toughness
        && pool.GetManaCost(definition) is { Value: var generic, Colors: [MagicColors.Blue] } && generic == printing.Generic
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [var ability] && ability.Id == definition.Id + Suffix
        && ability.Text == printing.ActivationText && IsProgram(ability);
}
