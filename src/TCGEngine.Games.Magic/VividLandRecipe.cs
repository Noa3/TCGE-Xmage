// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole Lorwyn Vivid land programs: fixed mana or one color for a charge.</summary>
internal static class VividLandRecipe
{
    internal const string CounterType = "charge";
    internal const string FixedSuffix = ":tap_mana";
    internal const string ChargeSuffix = ":tap_vivid_mana";

    private static readonly IReadOnlyDictionary<string, MagicColors> Colors = new Dictionary<string, MagicColors>(StringComparer.Ordinal)
    {
        ["Vivid Crag"] = MagicColors.Red,
        ["Vivid Creek"] = MagicColors.Blue,
        ["Vivid Grove"] = MagicColors.Green,
        ["Vivid Marsh"] = MagicColors.Black,
        ["Vivid Meadow"] = MagicColors.White,
    };

    internal static bool Knows(string name) => Colors.ContainsKey(name);
    internal static Counter? PayableCounter(CardInstance card) =>
        card.Counters.FirstOrDefault(counter => counter.Type == CounterType && counter.Amount > 0);

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle, out MagicColors color, out string[] lines)
    {
        lines = [];
        if (!Colors.TryGetValue(name, out color) || types is not [MagicCardTypes.Land]) return false;
        lines = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (lines is not [var entry, var fixedMana, var anyMana]) return false;
        var fixedBody = $": Add {{{color.Letter()}}}.";
        if (fixedMana != "{T}" + fixedBody && fixedMana != "{tap}" + fixedBody) return false;
        var subject = entry == $"{name} enters the battlefield tapped with two charge counters on it." ? name
            : entry == "This land enters tapped with two charge counters on it." ? "this land" : null;
        if (subject is null) return false;
        var chargeBody = $", Remove a charge counter from {subject}: Add one mana of any color.";
        return anyMana == "{T}" + chargeBody || anyMana == "{tap}" + chargeBody;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var color, out var lines))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + FixedSuffix, $"Add {{{color.Letter()}}}", [new TapCost()], [],
                [new AddManaEffect(color)], lines[1], isManaAbility: true),
            new ActivatedAbility(card.Id + ChargeSuffix, "Remove a charge counter: Add mana", [new TapCost(), new RemoveChargeCounterCost()], [],
                [new AddAnyManaEffect()], lines[2], isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var color, out var lines)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.CostsEntryOf(definition.Id).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility fixedMana, ActivatedAbility chargeMana]
        && MatchesAbility(fixedMana, definition.Id + FixedSuffix, lines[1]) && fixedMana.Costs is [TapCost]
        && fixedMana.Effects is [AddManaEffect { Amount: 1 } fixedEffect] && fixedEffect.Color == color
        && MatchesAbility(chargeMana, definition.Id + ChargeSuffix, lines[2]) && chargeMana.Costs is [TapCost, RemoveChargeCounterCost]
        && chargeMana.Effects is [AddAnyManaEffect { Amount: 1 } any] && any.Choices.SequenceEqual(AddAnyManaEffect.AllColours);

    private static bool MatchesAbility(ActivatedAbility ability, string id, string text) => ability.Id == id && ability.Text == text
        && ability.IsManaAbility && ability.CanActivateOnSelf && ability.Targets.Count == 0 && ability.Activation.Count == 0;
}

internal sealed record RemoveChargeCounterCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "remove a charge counter";

    internal static void Pay(CardInstance source)
    {
        var counter = VividLandRecipe.PayableCounter(source)
            ?? throw new InvalidOperationException("A charge counter must be available before paying this cost.");
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
    }
}
