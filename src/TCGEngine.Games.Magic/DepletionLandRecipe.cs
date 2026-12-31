// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Mercadian Masques depletion lands: tapped with two counters, two mana per activation.</summary>
internal static class DepletionLandRecipe
{
    internal const string CounterType = "depletion";
    internal const string AbilitySuffix = ":tap_depletion_mana";
    private static readonly IReadOnlyDictionary<string, MagicColors> Colors = new Dictionary<string, MagicColors>(StringComparer.Ordinal)
    {
        ["Hickory Woodlot"] = MagicColors.Green,
        ["Peat Bog"] = MagicColors.Black,
        ["Remote Farm"] = MagicColors.White,
        ["Sandstone Needle"] = MagicColors.Red,
        ["Saprazzan Skerry"] = MagicColors.Blue,
    };

    internal static bool Knows(string name) => Colors.ContainsKey(name);
    internal static Counter? PayableCounter(CardInstance card) =>
        card.Counters.FirstOrDefault(counter => counter.Type == CounterType && counter.Amount > 0);

    private static string Symbols(MagicColors color) => $"{{{color.Letter()}}}{{{color.Letter()}}}";

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle, out MagicColors color, out string activation)
    {
        activation = string.Empty;
        if (!Colors.TryGetValue(name, out color) || types is not [MagicCardTypes.Land]) return false;
        var lines = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (lines is not [var entry, var mana]) return false;
        var symbols = Symbols(color);
        var legacy = entry == $"{name} enters the battlefield tapped with two depletion counters on it."
            && mana == $"{{tap}}, Remove a depletion counter from {name}: Add {symbols}. If there are no depletion counters on {name}, sacrifice it.";
        var modern = entry == "This land enters tapped with two depletion counters on it."
            && mana == $"{{T}}, Remove a depletion counter from this land: Add {symbols}. If there are no depletion counters on this land, sacrifice it.";
        if (!legacy && !modern) return false;
        activation = mana;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var color, out var text))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + AbilitySuffix, $"Add {Symbols(color)}", [new TapCost(), new RemoveDepletionCounterCost()], [],
                [new DepletionManaEffect(color)], text, isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var color, out var text)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.CostsEntryOf(definition.Id).Count == 0
        && pool.TargetsEntryOf(definition.Id).Count == 0 && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility ability]
        && ability.Id == definition.Id + AbilitySuffix && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Targets.Count == 0 && ability.Activation.Count == 0
        && ability.Costs is [TapCost, RemoveDepletionCounterCost]
        && ability.Effects is [DepletionManaEffect effect] && effect.Color == color;
}

internal sealed record RemoveDepletionCounterCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "remove a depletion counter";

    internal static void Pay(CardInstance source)
    {
        var counter = DepletionLandRecipe.PayableCounter(source)
            ?? throw new InvalidOperationException("A depletion counter must be available before paying this cost.");
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
    }
}

internal sealed class DepletionManaEffect(MagicColors color) : EffectComponent
{
    public MagicColors Color => color;
    public override string Id => "add-depletion-mana";
    public override string Describe() => $"add two {Color} mana, then sacrifice the source if depleted";

    public override void Resolve(EffectContext context)
    {
        // The sacrifice is an instruction after production, not an additional activation cost.
        new AddManaEffect(Color, 2).Resolve(context);
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && source.Controller == context.Controller && DepletionLandRecipe.PayableCounter(source) is null)
            Sacrifices.One(context.Runtime, source.Id);
    }
}
