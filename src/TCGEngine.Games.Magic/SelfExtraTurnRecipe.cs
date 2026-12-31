// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SelfExtraTurnRecipe
{
    private const string Instruction = "Take an extra turn after this one.";
    private static readonly ExtraTurnInstruction Effect = new();
    private sealed record Program(string PrintedCost, MagicMana.ManaCost Cost, params (string Set, string Number)[] Printings);
    private static readonly Program Early = new("{1}{U}", new(1, [MagicColors.Blue]),
        ("Limited Edition Alpha", "84"), ("Limited Edition Beta", "84"), ("Unlimited Edition", "84"), ("Vintage Masters", "2"));
    private static readonly MagicMana.ManaCost DoubleBlue = new(3, [MagicColors.Blue, MagicColors.Blue]);
    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Time Walk"] = Early,
        ["Temporal Manipulation"] = new("{3}{U}{U}", DoubleBlue,
            ("Judge Promo", "94"), ("Masters Edition II", "69"), ("Portal Second Age", "54")),
        ["Capture of Jingzhou"] = new("{3}{U}{U}", DoubleBlue,
            ("Masters Edition III", "33"), ("Portal Three Kingdoms", "38"), ("Commander Masters", "79")),
    };

    internal static bool Knows(string? name) => name is not null && Programs.ContainsKey(name);

    private static Program? Match(string name, string id, string? set, string? number, IReadOnlyList<string> types, string? cost, string text) =>
        Programs.TryGetValue(name, out var program) && text == Instruction && cost == program.PrintedCost
        && types is [MagicCardTypes.Sorcery] && set is not null && number is not null && program.Printings.Contains((set, number))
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

    internal static bool IsProgram(ICardAbility ability) => ability.Targets.Count == 0 && ability.Effects is [ExtraTurnInstruction];

    private static bool SameCost(MagicMana.ManaCost first, MagicMana.ManaCost second) =>
        first.Value == second.Value && first.Colors.SequenceEqual(second.Colors);

    internal sealed class ExtraTurnInstruction : EffectComponent
    {
        public override string Id => "magic:self-extra-turn";
        public override string Describe() => Instruction;
        public override void Resolve(EffectContext context) =>
            throw new InvalidOperationException("Extra turns must be scheduled by the Magic turn sequence.");
    }
}
