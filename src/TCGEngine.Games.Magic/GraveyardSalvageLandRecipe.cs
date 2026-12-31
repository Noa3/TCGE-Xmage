// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Colorless mana lands with a paid self-sacrifice to recover a typed card.</summary>
internal static class GraveyardSalvageLandRecipe
{
    private const string BuriedRuin = "Buried Ruin";
    private const string PetrifiedField = "Petrified Field";
    private const string Suffix = ":salvage_graveyard";
    private static readonly string[] TapSymbols = ["{T}", "{tap}"];
    private sealed record Program(string IdPrefix, string Type, string Noun, int Generic, TargetSpec Target);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        [BuriedRuin] = new("buried-ruin|", MagicCardTypes.Artifact, "artifact", 2, GraveyardTarget(MagicCardTypes.Artifact, "artifact")),
        [PetrifiedField] = new("petrified-field|", MagicCardTypes.Land, "land", 0, GraveyardTarget(MagicCardTypes.Land, "land")),
    };

    private static TargetSpec GraveyardTarget(string type, string noun) => new($"target {noun} card in your graveyard",
        (state, chooser, id) => MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
            && state.Cards.GetDefinition(id).HasType(type));

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static (string Mana, string Salvage)? ReadFields(string name, string oracle, Program program)
    {
        var fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        // The native Odyssey row has one empty field between the two physical abilities.
        if (!(fields.Length == 2 || name == PetrifiedField && fields is [_, "", _])
            || !TapSymbols.Any(tap => fields[0] == $"{tap}: Add {{C}}.")) return null;
        var price = program.Generic == 0 ? "" : FormattableString.Invariant($"{{{program.Generic}}}, ");
        foreach (var tap in TapSymbols)
            foreach (var subject in new[] { name, "this land" })
                if (fields[^1] == $"{price}{tap}, Sacrifice {subject}: Return target {program.Noun} card from your graveyard to your hand.")
                    return (fields[0], fields[^1]);
        return null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (!Programs.TryGetValue(card.Name, out var program) || card.Types is not [MagicCardTypes.Land]
            || card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || ReadFields(card.Name, text, program) is not { } fields) return new([], [card.OracleText], []);
        ICost[] costs = program.Generic == 0 ? [new TapCost(), new SacrificeCost(1)]
            : [new MagicManaCost(new MagicMana.ManaCost(program.Generic, [])), new TapCost(), new SacrificeCost(1)];
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields.Mana, isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, $"Return target {program.Noun} card to your hand", costs, [program.Target],
                [new ReturnToHandEffect { ToController = true }], fields.Salvage),
        ], [], []);
    }

    private static bool Matches(ActivatedAbility ability, Program program) => ability.Id.StartsWith(program.IdPrefix, StringComparison.Ordinal)
        && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) && !ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Activation.Count == 0 && ability.Targets is [var target] && ReferenceEquals(target, program.Target)
        && ability.Effects is [ReturnToHandEffect { ToController: true }]
        && (program.Generic == 0 ? ability.Costs is [TapCost, SacrificeCost { Count: 1 }]
            : ability.Costs is [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }]
                && cost.Cost.Value == program.Generic && cost.Cost.Colors.Count == 0);

    internal static bool IsSalvageActivation(ICardAbility ability) =>
        ability is ActivatedAbility active && Programs.Values.Any(program => Matches(active, program));

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.Types is [MagicCardTypes.Land] && card.PrintedManaCost == string.Empty && card.ManaValue == 0
        && card.Costs.Count == 0 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && ReadFields(card.Name, card.OracleText, program) is { } fields
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility salvage]
        && mana.Id == card.Id + ":tap_mana" && mana.Text == fields.Mana
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && salvage.Id == card.Id + Suffix && salvage.Text == fields.Salvage && Matches(salvage, program);
}
