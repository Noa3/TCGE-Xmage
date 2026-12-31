// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BasiliskCombatRecipe
{
    private const string Cockatrice = "Cockatrice";
    private const string Basilisk = "Thicket Basilisk";
    private const string BlockSuffix = ":basilisk-block";
    internal const string EndSuffix = ":basilisk-end-of-combat";
    private const string PriceText = "{3}{G}{G}";
    private static readonly MagicMana.ManaCost Price = new(3, [MagicColors.Green, MagicColors.Green]);
    private static readonly IReadOnlyDictionary<(string Name, string Edition), (string Slot, string Rarity)> Printings =
        new Dictionary<(string, string), (string, string)>
        {
            [(Cockatrice, "Limited Edition Alpha")] = ("98", "R"), [(Basilisk, "Limited Edition Alpha")] = ("127", "U"),
            [(Cockatrice, "Limited Edition Beta")] = ("98", "R"), [(Basilisk, "Limited Edition Beta")] = ("127", "U"),
            [(Cockatrice, "Unlimited Edition")] = ("98", "R"), [(Basilisk, "Unlimited Edition")] = ("127", "U"),
            [(Cockatrice, "Revised Edition")] = ("96", "R"), [(Basilisk, "Revised Edition")] = ("125", "U"),
            [(Cockatrice, "Fourth Edition")] = ("121", "R"), [(Basilisk, "Fourth Edition")] = ("158", "U"),
            [(Cockatrice, "Fifth Edition")] = ("146", "R"), [(Basilisk, "Fifth Edition")] = ("193", "U"),
            [(Cockatrice, "Time Spiral Timeshifted")] = ("75", "Special"),
            [(Basilisk, "Classic Sixth Edition")] = ("256", "U"), [(Basilisk, "Masters Edition")] = ("134", "U"),
        };

    internal sealed record Instruction(bool Delayed) : IEffect
    {
        public string Id => Delayed ? "basilisk:destroy" : "basilisk:schedule";
        public string Describe() => Delayed ? "Destroy the creature from the block." : "Schedule a destruction trigger at end of combat.";
    }

    private static string Clause(string name) => $"Whenever {name} blocks or becomes blocked by a non-Wall creature, destroy that creature at end of combat.";
    private static string Text(string name) => (name == Cockatrice ? "Flying$" : "") + Clause(name);
    private static string[] Keywords(string name) => name == Cockatrice ? [MagicKeywords.Flying] : [];
    internal static bool IsCandidate(string name, string? edition) => edition is not null && Printings.ContainsKey((name, edition));

    private static bool Matches(string id, string name, string? edition, string? slot, string rarity, string? cost,
        IReadOnlyList<string> types, string text) => edition is not null && Printings.TryGetValue((name, edition), out var printing)
        && (slot, rarity) == printing && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(edition)
        && cost == PriceText && text == Text(name)
        && types is [MagicCardTypes.Creature, var subtype] && subtype == (name == Cockatrice ? Cockatrice : "Basilisk");

    internal static bool Matches(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card is { Power: "2", Toughness: "4", Loyalty: null, ManaValue: 3, ManaColors: ["G", "G"] };

    private static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode,
        card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == card.OracleText && card.ManaValue == 3 && card.ManaColors is ["Green", "Green"]
        && card.Stats is { Power: 2, Toughness: 4, Extra.Count: 0 } && card.Keywords.SequenceEqual(Keywords(card.Name));

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card)
        ? new([Trigger(card.Id, card.Name, false)], [], Keywords(card.Name)) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + ":spell", card.Name, [new MagicManaCost(Price)], [], [], card.OracleText) : null;

    private static TriggeredAbility Trigger(string id, string name, bool delayed) => new(
        id + (delayed ? EndSuffix : BlockSuffix), name, delayed ? TriggerType.OnEndOfCombat : TriggerType.OnBlocks,
        [], [], [new Instruction(delayed)], delayed ? "At end of combat, destroy that creature." : Clause(name));

    internal static TriggeredAbility EndTrigger(CardDefinition card) => Trigger(card.Id, card.Name, true);

    // Identify the serialized registration even when edited text makes it unreadable. The saved
    // Effects collection is never used as either program identity or executable instructions.
    internal static bool IsSavedTrigger(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("Id", out var id) && id.ValueKind == JsonValueKind.String
                && id.GetString() is { } value && (value.EndsWith(BlockSuffix, StringComparison.Ordinal)
                    || value.EndsWith(EndSuffix, StringComparison.Ordinal));
        }
        catch (JsonException) { return false; }
    }

    internal static bool Supports(CardDefinition card, TriggeredAbility trigger) =>
        trigger.Effects is [Instruction instruction] && Matches(card)
        && Trigger(card.Id, card.Name, instruction.Delayed) is var expected
        && (trigger.Id, trigger.Name, trigger.Trigger, trigger.Text) == (expected.Id, expected.Name, expected.Trigger, expected.Text)
        && trigger is { NeedsOnBattlefield: true, Step.Length: 0, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0 };
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptBasiliskCombat(MagicCardPool pool, CardDefinition card) =>
        pool.GetAbilities(card) is [TriggeredAbility { Effects: [BasiliskCombatRecipe.Instruction { Delayed: false }] } trigger]
        && BasiliskCombatRecipe.Supports(card, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetManaCost(card) is { Value: 3, Colors: [MagicColors.Green, MagicColors.Green] }
        && ExactBasiliskCost(spell.Costs) && ExactBasiliskCost(card.Costs) && ExactBasiliskCost(pool.CostsEntryOf(card.Id));

    private static bool ExactBasiliskCost(IReadOnlyList<ICost> costs) => costs is
        [MagicManaCost { Cost: { Value: 3, Colors: [MagicColors.Green, MagicColors.Green] } }];
}
