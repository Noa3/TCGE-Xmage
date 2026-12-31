// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class TheHiveRecipe
{
    internal const string Name = "The Hive";
    private const string Suffix = ":create_wasp";
    private const string Body = "Put a 1/1 colorless Insect artifact creature token with flying named Wasp onto the battlefield.";
    private const string Reminder = " (It can't be blocked except by creatures with flying or reach.)";
    private static readonly MagicMana.ManaCost Cost = new(5, []);
    private static readonly TokenDefinitionSpec Wasp = new(1, 1, [], [MagicCardTypes.Artifact, MagicCardTypes.Creature, "Insect"], "Wasp")
    {
        Keywords = [MagicKeywords.Flying],
    };

    // Preserve the exact XMage slots, including Beta #274 and Fourth #369; see MTG_THE_HIVE_PRINTINGS.md.
    private static readonly IReadOnlyDictionary<string, (string Collector, string Tap)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["Limited Edition Alpha"] = ("272", "{tap}"),
            ["Limited Edition Beta"] = ("274", "{tap}"),
            ["Unlimited Edition"] = ("273", "{tap}"),
            ["Revised Edition"] = ("277", "{tap}"),
            ["Fourth Edition"] = ("369", "{tap}"),
            ["Fifth Edition"] = ("402", "{tap}"),
            ["Classic Sixth Edition"] = ("289", "{T}"),
            ["Tenth Edition"] = ("324", "{tap}"),
        };

    internal static bool IsCandidate(string name, string set) => name == Name && Printings.ContainsKey(set);
    private static string? ActivationText(string id, string name, string set, string collector, string? cost,
        IReadOnlyList<string> types, string text)
    {
        if (name != Name || !Printings.TryGetValue(set, out var printing) || collector != printing.Collector
            || id != "the-hive|" + XmageCard.Slug(set) || cost != "{5}" || types is not [MagicCardTypes.Artifact])
            return null;
        var activation = "{5}, " + printing.Tap + ": " + Body;
        return text == activation + Reminder ? activation : null;
    }

    private static string? ActivationText(CardDefinition definition) =>
        definition.OracleText == definition.RulesText && definition.ManaValue == 5 && definition.ManaColors.Count == 0
        && definition.Keywords.Count == 0 && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        ? ActivationText(definition.Id, definition.Name, definition.SetCode, definition.CollectorNumber,
            definition.PrintedManaCost, definition.Types, definition.OracleText)
        : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Loyalty is not null || card.Power.Length != 0 || card.Toughness.Length != 0
            || ActivationText(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) is not { } text)
            return new([], card.OracleText.Length == 0 ? [] : [card.OracleText], []);

        return new([new ActivatedAbility(card.Id + Suffix, "Create a Wasp", [new MagicManaCost(Cost), new TapCost()],
            [], [new CreateTokenEffect(Wasp.DefinitionId)], text)], [], []);
    }

    internal static TokenDefinitionSpec? TokenOf(CardDefinition definition) =>
        definition.Name == Name && ActivationText(definition) is not null ? Wasp : null;

    private static bool IsFiveGeneric(MagicMana.ManaCost cost) => cost.Value == 5 && cost.Colors.Count == 0;

    internal static bool IsPrintedActivation(CardDefinition definition, ICardAbility ability) =>
        IsCandidate(definition.Name, definition.SetCode) && ability.Id == definition.Id + Suffix;

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => ActivationText(definition) is { } text
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 }
        && ability.Id == definition.Id + Suffix && ability.Text == text
        && ability.Costs is [MagicManaCost mana, TapCost] && IsFiveGeneric(mana.Cost)
        && ability.Effects is [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token]
        && token.TokenDefinitionId == Wasp.DefinitionId;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        pool.GetAbilities(definition) is [ActivatedAbility ability] && Supports(definition, ability)
        && IsFiveGeneric(pool.GetManaCost(definition)) && pool.GetTargetSpecs(definition).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.RuntimeTokenDefinitionOf(Wasp.DefinitionId) is not null;
}
