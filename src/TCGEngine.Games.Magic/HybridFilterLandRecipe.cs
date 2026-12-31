// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The ten filter lands: a free colorless ability and one paid conversion ability.</summary>
internal static class HybridFilterLandRecipe
{
    private const string FreeSuffix = ":tap_mana";
    private const string FilterSuffix = ":tap_hybrid_filter";
    private static readonly IReadOnlyDictionary<string, HybridFilterCost> Costs =
        new Dictionary<string, HybridFilterCost>(StringComparer.Ordinal)
        {
            ["Cascade Bluffs"] = new(MagicColors.Blue, MagicColors.Red),
            ["Fetid Heath"] = new(MagicColors.White, MagicColors.Black),
            ["Fire-Lit Thicket"] = new(MagicColors.Red, MagicColors.Green),
            ["Flooded Grove"] = new(MagicColors.Green, MagicColors.Blue),
            ["Graven Cairns"] = new(MagicColors.Black, MagicColors.Red),
            ["Mystic Gate"] = new(MagicColors.White, MagicColors.Blue),
            ["Rugged Prairie"] = new(MagicColors.Red, MagicColors.White),
            ["Sunken Ruins"] = new(MagicColors.Blue, MagicColors.Black),
            ["Twilight Mire"] = new(MagicColors.Black, MagicColors.Green),
            ["Wooded Bastion"] = new(MagicColors.Green, MagicColors.White),
        };

    internal static bool Knows(string name) => Costs.ContainsKey(name);
    internal static bool IsColorlessActivation(ActivatedAbility ability) => ability.Id.EndsWith(FreeSuffix, StringComparison.Ordinal);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text,
        out HybridFilterCost cost, out string free, out string filter)
    {
        free = filter = string.Empty;
        if (!Costs.TryGetValue(name, out cost!) || types is not [MagicCardTypes.Land]) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (fields is not [var first, var second]) return false;
        var outputs = cost.Outputs.Select(output => HybridFilterCost.Bundle(output.First, output.Second)).ToArray();
        var tail = $": Add {outputs[0]}, {outputs[1]}, or {outputs[2]}.";
        var a = cost.First.Letter(); var b = cost.Second.Letter();
        // Legacy XMage used an unslashed two-letter hybrid token and lower-case tap.
        if (!(first == "{T}: Add {C}." && second == $"{{{a}/{b}}}, {{T}}" + tail)
            && !(first == "{tap}: Add {C}." && second == $"{{{a}{b}}}, {{tap}}" + tail)) return false;
        free = first; filter = second;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var cost, out var free, out var filter))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + FreeSuffix, "Add {C}", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], free, isManaAbility: true),
            new ActivatedAbility(card.Id + FilterSuffix, cost.Describe(), [cost, new TapCost()], [],
                [new AddHybridFilterManaEffect(cost)], filter, isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var expected, out var freeText, out var filterText)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility free, ActivatedAbility filter]
        && Matches(free, definition.Id + FreeSuffix, freeText) && Matches(filter, definition.Id + FilterSuffix, filterText)
        && free.Costs is [TapCost] && free.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
        && filter.Costs is [HybridFilterCost cost, TapCost] && cost == expected
        && filter.Effects is [AddHybridFilterManaEffect effect] && effect.Cost == expected;

    private static bool Matches(ActivatedAbility ability, string id, string text) =>
        ability.Id == id && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Targets.Count == 0 && ability.Activation.Count == 0;
}

/// <summary>One selected colored input and one exact two-unit bundle, carried as two wire modes.</summary>
internal sealed record HybridFilterCost(MagicColors First, MagicColors Second) : ICost
{
    public string ResourceType => MagicResources.Mana;
    public int Amount => 1;
    public string Describe() => $"{{{First.Letter()}/{Second.Letter()}}}";
    public IReadOnlyList<(MagicColors First, MagicColors Second)> Outputs => [(First, First), (First, Second), (Second, Second)];
    internal static string Symbol(MagicColors color) => $"{{{color.Letter()}}}";
    internal static string Bundle(MagicColors first, MagicColors second) => Symbol(first) + Symbol(second);

    internal IEnumerable<ActivateAbilityAction> Expand(ActivateAbilityAction action)
    {
        foreach (var input in new[] { First, Second })
        foreach (var output in Outputs)
            yield return action with { ChosenModes = [Symbol(input), Bundle(output.First, output.Second)] };
    }

    internal bool TrySelect(IReadOnlyList<string>? modes, out MagicColors input,
        out (MagicColors First, MagicColors Second) output)
    {
        input = default; output = default;
        if (modes is not [var paid, var produced]) return false;
        if (paid == Symbol(First)) input = First;
        else if (paid == Symbol(Second)) input = Second;
        else return false;
        foreach (var candidate in Outputs)
        {
            if (produced != Bundle(candidate.First, candidate.Second)) continue;
            output = candidate;
            return true;
        }
        return false;
    }
}

internal sealed class AddHybridFilterManaEffect(HybridFilterCost cost) : EffectComponent
{
    public HybridFilterCost Cost => cost;
    public override string Id => "add-hybrid-filter-mana";
    public override string Describe() => "add the chosen pair of mana";
    public override void Resolve(EffectContext context)
    {
        if (!Cost.TrySelect(context.Resolution.ChosenModes, out _, out var output))
            throw new InvalidOperationException("A filter activation must resolve its validated payment and output choices.");
        if (output.First == output.Second)
            new AddManaEffect(output.First, 2).Resolve(context);
        else
        {
            new AddManaEffect(output.First).Resolve(context);
            new AddManaEffect(output.Second).Resolve(context);
        }
    }
}
