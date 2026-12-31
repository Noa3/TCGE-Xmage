// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class InstillEnergyRecipe
{
    private const string Name = "Instill Energy";
    private const string ActivationSuffix = ":untap-enchanted";
    private const string Permission = "Enchanted creature can attack as though it had haste.";
    private const string Activation = "{0}: Untap enchanted creature. Activate this ability only during your turn and only once each turn.";
    private const string Text = "Enchant creature$" + Permission + "$" + Activation;
    private static readonly MagicManaCost Price = new(new(0, [MagicColors.Green]));

    private static readonly IReadOnlyDictionary<string, string> Slots = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["Limited Edition Alpha"] = "111", ["Limited Edition Beta"] = "111", ["Unlimited Edition"] = "111",
        ["Revised Edition"] = "110", ["Fourth Edition"] = "136", ["Fifth Edition"] = "166", ["Masters Edition IV"] = "157",
    };
    private static readonly HashSet<string> PrintingIds = Slots.Keys.Select(IdForEdition).ToHashSet(StringComparer.Ordinal);

    private static string IdForEdition(string edition) => "instill-energy|" + XmageCard.Slug(edition);
    internal static bool IsCandidate(string name, string edition) => name == Name && Slots.ContainsKey(edition);
    internal static bool IsPrintingId(string id) => PrintingIds.Contains(id);
    internal static bool IsActivationId(string id) => id.EndsWith(ActivationSuffix, StringComparison.Ordinal)
        && IsPrintingId(id[..^ActivationSuffix.Length]);

    private static bool Matches(string id, string name, string edition, string slot, string rarity, string? cost,
        IReadOnlyList<string> types, string text) => name == Name && Slots.TryGetValue(edition, out var expectedSlot)
        && (id, slot, rarity, cost, text) == (IdForEdition(edition), expectedSlot, "U", "{G}", Text)
        && types is [MagicCardTypes.Enchantment, "Aura"];

    internal static bool Matches(CardDefinition card) => Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber,
        card.Rarity, card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == Text
        && card.ManaValue == 0 && card.ManaColors is ["Green"] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Green] } }];

    internal static OracleInterpreter.Result Read(XmageCard card) => Matches(card.Id, card.Name, card.SetName,
        card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new ActivatedAbility(card.Id + ActivationSuffix, "Untap enchanted creature", [new MagicManaCost(new(0, []))],
            [], [new UntapHost()], Activation)], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? ReadSpell(CardDefinition card, bool staticMetadata) => Matches(card)
        ? new(card.Id + ":spell", "Cast " + Name, [Price], [MagicTargets.Creature],
            staticMetadata ? [new AttackPermission()] : [new AttachAuraEffect()], Text) : null;

    internal sealed class AttackPermission : IEffect
    {
        public string Id => "instill-energy:attack-as-though-haste";
        public string Describe() => Permission;
    }

    internal sealed class UntapHost : IEffect
    {
        public string Id => "instill-energy:untap-enchanted";
        public string Describe() => "Untap enchanted creature.";
    }

    internal static string? ActivationSource(ICardAbility? program) => program is ActivatedAbility
    {
        Id: var id, Text: Activation, IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 0, Colors.Count: 0 } }], Targets.Count: 0, Effects: [UntapHost],
    } && IsActivationId(id) ? id[..^ActivationSuffix.Length] : null;

    internal static bool IsActivation(ICardAbility? program) => ActivationSource(program) is not null;
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptInstillEnergy(MagicCardPool pool, CardDefinition card) => InstillEnergyRecipe.Matches(card)
        && pool.GetAbilities(card) is [var activation] && InstillEnergyRecipe.ActivationSource(activation) == card.Id
        && (card.Abilities.Count == 0 || card.Abilities is [var projected] && InstillEnergyRecipe.ActivationSource(projected) == card.Id)
        && MagicCardPool.StaticEffectsOf(card) is [InstillEnergyRecipe.AttackPermission]
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets: [var spellTarget], Effects: [AttachAuraEffect] } spell
        && ReferenceEquals(spellTarget, MagicTargets.Creature) && spell.Id == card.Id + ":spell"
        && spell.Text == card.OracleText && PriceMatches(pool, card, spell, 0, [MagicColors.Green]);
}
