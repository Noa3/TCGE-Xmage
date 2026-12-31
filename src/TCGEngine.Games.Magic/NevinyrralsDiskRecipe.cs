// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class NevinyrralsDiskRecipe
{
    internal const string Name = "Nevinyrral's Disk";
    private const string Suffix = ":disk-sweep";
    private const string Entry = Name + " enters the battlefield tapped.";
    private const string Instruction = "Destroy all artifacts, creatures, and enchantments.";
    private const PermanentSweepRestriction Restriction = PermanentSweepRestriction.ArtifactOrCreatureOrEnchantment;
    private static readonly MagicMana.ManaCost ActivationPrice = new(1, []);

    private sealed record Printing(string Set, string Slot, string Tap = "{tap}", string Rarity = "R", string IdSuffix = "")
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set) + IdSuffix;
        internal string Activation => "{1}, " + Tap + ": " + Instruction;
        internal bool Matches(string name, string set, string slot, string rarity, string? cost, IReadOnlyList<string> types, string text) =>
            name == Name && set == Set && slot == Slot && rarity == Rarity && cost == "{4}"
            && types is [MagicCardTypes.Artifact] && text == Entry + "$" + Activation;
    }

    // Preserve legacy XMage slots and the ordered same-set printing IDs.
    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new("Limited Edition Alpha", "266"), new("Limited Edition Beta", "268"), new("Unlimited Edition", "267"),
        new("Revised Edition", "267"), new("Fourth Edition", "356"), new("Fifth Edition", "391"),
        new("Masters Edition", "160"), new("Vintage Masters", "277"), new("From the Vault: Relics", "11", "{T}", "M"),
        new("Commander 2013", "248", "{T}"), new("Commander 2014", "257"), new("Eternal Masters", "228", "{T}"),
        new("Commander 2016", "265", "{T}"), new("Commander 2017", "217", "{T}"),
        new("Commander Legends", "328", "{T}"), new("Commander Legends", "696", "{T}", IdSuffix: "#1"),
        new("Modern Horizons 2", "298", "{T}"), new("Commander Masters", "965", "{T}"),
    }.ToDictionary(row => row.Id, StringComparer.Ordinal);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Printings.TryGetValue(card.Id, out var row) || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !row.Matches(card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText))
            return new([], card.OracleText.Length == 0 ? [] : [card.OracleText], []);

        return new([new ActivatedAbility(row.Id + Suffix, "Destroy all artifacts, creatures, and enchantments",
            [new MagicManaCost(ActivationPrice), new TapCost()], [], [new FilteredPermanentSweepEffect(Restriction)], row.Activation)], [], []);
    }

    private static Printing? Match(CardDefinition definition) => Printings.TryGetValue(definition.Id, out var row)
        && row.Matches(definition.Name, definition.SetCode, definition.CollectorNumber, definition.Rarity,
            definition.PrintedManaCost, definition.Types, definition.OracleText)
        && definition.RulesText == definition.OracleText && definition.ManaValue == 4 && definition.ManaColors.Count == 0
        && definition.Keywords.Count == 0 && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && LandEntryRules.EntersTapped(definition) ? row : null;

    internal static string? Source(ICardAbility? ability) => ability is ActivatedAbility
        { Targets.Count: 0, Activation.Count: 0, IsManaAbility: false, CanActivateOnSelf: true,
          Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, TapCost],
          Effects: [FilteredPermanentSweepEffect { Restriction: Restriction, Id: "destroy_filtered_permanents:ArtifactOrCreatureOrEnchantment" }] }
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^Suffix.Length], out var row) && ability.Text == row.Activation ? row.Id : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is not null
        && card.Costs is [MagicManaCost { Cost: { Value: 4, Colors.Count: 0 } }]
        && pool.GetManaCost(card) is { Value: 4, Colors.Count: 0 }
        && pool.GetAbilities(card) is [var sweep] && Source(sweep) == card.Id
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0;
}
