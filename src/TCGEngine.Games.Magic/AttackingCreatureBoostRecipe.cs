// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AttackingCreatureBoostRecipe
{
    private const string Instruction = "Attacking creatures get +2/+0 until end of turn.";
    private static readonly AttackingCreatureBoostEffect Effect = new();
    private sealed record Program(string PrintedCost, MagicMana.ManaCost Cost, params (string Set, string Number)[] Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        // XMage uses 56 for this Arabian Nights row; Scryfall's verified corresponding card is ARN 2.
        ["Army of Allah"] = new("{1}{W}{W}", new(1, [MagicColors.White, MagicColors.White]), ("Arabian Nights", "56")),
        ["Trumpet Blast"] = new("{2}{R}", new(2, [MagicColors.Red]), ("Conspiracy: Take the Crown", "172"),
            ("Khans of Tarkir", "124"), ("Magic 2010", "160"), ("Magic 2013", "152"), ("Conspiracy", "154"),
            ("Urza's Destiny", "98"), ("Battlebond", "186"), ("Core Set 2019", "165")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string? set, string? number, IReadOnlyList<string> types, string? cost, string text) =>
        Programs.TryGetValue(name, out var program) && text == Instruction && cost == program.PrintedCost
        && types is [MagicCardTypes.Instant] && set is not null && number is not null && program.Printings.Contains((set, number))
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set) ? program : null;

    private static Program? Match(CardDefinition card) => card.OracleText == card.RulesText && card.Keywords.Count == 0
        && card.Abilities.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
            ? Match(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Types, card.PrintedManaCost, card.OracleText) : null;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Match(card.Name, card.Id, card.SetName, card.CollectorNumber, card.Types, card.ManaCost, card.OracleText) is not null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)], [], [Effect], Instruction)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && card.ManaValue == program.Cost.Value && pool.GetAbilities(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost price] } spell && IsProgram(spell) && spell.Id == card.Id + ":spell" && spell.Text == Instruction
        && SameCost(price.Cost, program.Cost) && SameCost(pool.GetManaCost(card), program.Cost);

    internal static bool IsProgram(ICardAbility ability) => ability.Targets.Count == 0 && ability.Effects is [AttackingCreatureBoostEffect];

    private static bool SameCost(MagicMana.ManaCost first, MagicMana.ManaCost second) =>
        first.Value == second.Value && first.Colors.SequenceEqual(second.Colors);

    private sealed class AttackingCreatureBoostEffect : EffectComponent
    {
        public override string Id => "magic:attacking-creature-boost";
        public override string Describe() => Instruction;

        public override void Resolve(EffectContext context)
        {
            // CR 611.2c: take the current set once, irrespective of who controls each attacker.
            var attackers = context.State.Battlefields.Where(card => card.IsAttacking
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)).Select(card => card.Id).ToArray();
            foreach (var attacker in attackers)
                context.Runtime.AddCounterModifier(attacker, new StatModifier("power", 2, context.Resolution.Source.ToString(), context.State.TurnNumber));
            context.Log($"Gave +2/+0 until end of turn to {attackers.Length} attacking creature(s).");
        }
    }
}
