// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact untapped-entry programs for Gemstone Mine and Tendo Ice Bridge.</summary>
internal static class MiningAndChargeLandRecipe
{
    internal const string Mine = "Gemstone Mine";
    private const string Bridge = "Tendo Ice Bridge";
    internal const string MiningCounter = "mining";
    internal const string FixedSuffix = ":tap_mana";
    private const string MineSuffix = ":tap_mining_mana";
    private const string BridgeSuffix = ":tap_charge_mana";

    internal static bool Knows(string name) => name is Mine or Bridge;
    internal static Counter? PayableMiningCounter(CardInstance card) =>
        card.Counters.FirstOrDefault(counter => counter.Type == MiningCounter && counter.Amount > 0);

    internal static bool IsMiningMana(ActivatedAbility ability) => ability.IsManaAbility && ability.Targets.Count == 0
        && ability.Costs is [TapCost, RemoveMiningCounterCost]
        && ability.Effects is [AddAnyManaEffect { Amount: 1 } output, SacrificeSpentMiningLandEffect]
        && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text, out string? fixedMana, out string flexible)
    {
        fixedMana = null;
        flexible = string.Empty;
        if (!Knows(name) || types is not [MagicCardTypes.Land]) return false;
        var lines = text.Split('$', StringSplitOptions.TrimEntries);
        var isMine = name == Mine;
        if (lines.Length != (isMine ? 2 : 3)) return false;
        var counters = isMine ? "three mining counters" : "a charge counter";
        var subject = lines[0] == $"{name} enters the battlefield with {counters} on it." ? name
            : lines[0] == $"This land enters with {counters} on it." ? "this land" : null;
        if (subject is null) return false;

        if (!isMine)
        {
            if (!HasTapBody(lines[1], ": Add {C}.")) return false;
            fixedMana = lines[1];
        }
        var counter = isMine ? MiningCounter : VividLandRecipe.CounterType;
        var body = $", Remove a {counter} counter from {subject}: Add one mana of any color.";
        if (isMine) body += $" If there are no mining counters on {subject}, sacrifice it.";
        if (!HasTapBody(lines[^1], body)) return false;
        flexible = lines[^1];
        return true;
    }

    private static bool HasTapBody(string text, string body) => text == "{T}" + body || text == "{tap}" + body;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var fixedMana, out var flexible))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        if (fixedMana is null)
            return new OracleInterpreter.Result([
                new ActivatedAbility(card.Id + MineSuffix, "Remove a mining counter: Add mana", [new TapCost(), new RemoveMiningCounterCost()], [],
                    [new AddAnyManaEffect(), new SacrificeSpentMiningLandEffect()], flexible, isManaAbility: true)
            ], [], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + FixedSuffix, "Add {C}", [new TapCost()], [], [new AddManaEffect(MagicColors.Colorless)], fixedMana, isManaAbility: true),
            new ActivatedAbility(card.Id + BridgeSuffix, "Remove a charge counter: Add mana", [new TapCost(), new RemoveChargeCounterCost()], [],
                [new AddAnyManaEffect()], flexible, isManaAbility: true)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition)
    {
        if (definition.PrintedManaCost != string.Empty || definition.ManaValue != 0 || definition.Costs.Count != 0
            || definition.ManaColors.Count != 0 || definition.Keywords.Count != 0
            || definition.Stats.Power != 0 || definition.Stats.Toughness != 0 || definition.Stats.Extra.Count != 0
            || definition.RulesText != definition.OracleText
            || !TryRead(definition.Name, definition.Types, definition.OracleText, out var fixedMana, out var flexible)
            || MagicCardPool.StaticEffectsOf(definition).Count != 0 || pool.CostsEntryOf(definition.Id).Count != 0
            || pool.TargetsEntryOf(definition.Id).Count != 0 || pool.GetTargetSpecs(definition).Count != 0 || pool.SpellEntryOf(definition.Id) is not null)
            return false;
        var abilities = pool.GetAbilities(definition);
        if (fixedMana is null)
            return abilities is [ActivatedAbility mine] && Matches(mine, definition.Id + MineSuffix, flexible) && IsMiningMana(mine);
        return abilities is [ActivatedAbility fixedAbility, ActivatedAbility charge]
            && Matches(fixedAbility, definition.Id + FixedSuffix, fixedMana) && fixedAbility.Costs is [TapCost]
            && fixedAbility.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && Matches(charge, definition.Id + BridgeSuffix, flexible) && charge.Costs is [TapCost, RemoveChargeCounterCost]
            && charge.Effects is [AddAnyManaEffect { Amount: 1 } output] && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
    }

    private static bool Matches(ActivatedAbility ability, string id, string text) => ability.Id == id && ability.Text == text
        && ability.IsManaAbility && ability.CanActivateOnSelf && ability.Targets.Count == 0 && ability.Activation.Count == 0;
}

internal sealed record RemoveMiningCounterCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "remove a mining counter";

    internal static void Pay(CardInstance source)
    {
        var counter = MiningAndChargeLandRecipe.PayableMiningCounter(source)
            ?? throw new InvalidOperationException("A mining counter must be available before paying this cost.");
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
    }
}

internal sealed class SacrificeSpentMiningLandEffect : EffectComponent
{
    public override string Id => "sacrifice-spent-mining-land";
    public override string Describe() => "sacrifice this land if it has no mining counters";

    public override void Resolve(EffectContext context)
    {
        // Conditional instruction after mana production, not a cost or a state-based action.
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source
            && source.Controller == context.Controller && MiningAndChargeLandRecipe.PayableMiningCounter(source) is null)
            Sacrifices.One(context.Runtime, source.Id);
    }
}
