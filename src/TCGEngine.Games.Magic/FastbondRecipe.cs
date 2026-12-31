// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class UnlimitedLandPlayEffect : IEffect
{
    public string Id => "land_play:unlimited";
    public string Describe() => "You may play any number of lands on each of your turns.";
}

internal static class FastbondRecipe
{
    private const string Name = "Fastbond";
    private const string TriggerText = "Whenever you play a land, if it wasn't the first land you played this turn, Fastbond deals 1 damage to you.";
    private const string TriggerSuffix = ":additional-land-damage";
    private const string AdditionalText = "You may play any number of additional lands on each of your turns.$" + TriggerText;
    private const string UnlimitedText = "You may play any number of lands on each of your turns.$" + TriggerText;
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green]);

    private sealed record Printing(string Edition, string Slot, string Rarity, string Text);
    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Dictionary<string, Printing>(StringComparer.Ordinal)
    {
        ["fastbond|limited-edition-alpha"] = new("Limited Edition Alpha", "101", "R", AdditionalText),
        ["fastbond|limited-edition-beta"] = new("Limited Edition Beta", "101", "R", UnlimitedText),
        ["fastbond|unlimited-edition"] = new("Unlimited Edition", "101", "R", AdditionalText),
        ["fastbond|revised-edition"] = new("Revised Edition", "101", "R", AdditionalText),
        ["fastbond|masters-edition-iv"] = new("Masters Edition IV", "152", "R", AdditionalText),
        ["fastbond|vintage-masters"] = new("Vintage Masters", "209", "M", UnlimitedText),
    };

    internal static bool IsCandidate(string name, string? edition) => name == Name
        && Printings.Values.Any(printing => printing.Edition == edition);
    internal static bool IsKnownPrinting(string id) => Printings.ContainsKey(id);

    private static bool Matches(string id, string name, string? edition, string? number, string? rarity, string? price,
        IReadOnlyList<string> types, string text) =>
        name == Name && price == "{G}" && types is [MagicCardTypes.Enchantment]
        && Printings.TryGetValue(id, out var printing)
        && (edition, number, rarity, text) == (printing.Edition, printing.Slot, printing.Rarity, printing.Text);

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.ManaValue == 0 && card.ManaColors is ["Green"]
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, Name, TriggerType.OnLandPlayed, [], [],
            [new DamagePlayerEffect(1)], TriggerText)], [], [])
        : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", Name, [new MagicManaCost(Price)], [], [], card.OracleText)
        : null;

    internal static IReadOnlyList<IEffect> ReadStatic(CardDefinition card) =>
        Matches(card) ? [new UnlimitedLandPlayEffect()] : [];

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) => Matches(card)
        && trigger.Id == card.Id + TriggerSuffix && trigger.Text == TriggerText
        && trigger is { Trigger: TriggerType.OnLandPlayed, NeedsOnBattlefield: true, Step.Length: 0,
            Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0 }
        && trigger.Effects is [DamagePlayerEffect { Amount: 1, Who: null }];
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptFastbond(MagicCardPool pool, CardDefinition card) =>
        pool.GetAbilities(card) is [TriggeredAbility trigger] && FastbondRecipe.Supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card) is [UnlimitedLandPlayEffect]
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && PriceMatches(pool, card, spell, 0, [MagicColors.Green]);
}
