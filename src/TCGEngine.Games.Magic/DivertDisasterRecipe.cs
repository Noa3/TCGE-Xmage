// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DivertDisasterRecipe
{
    internal const string Name = "Divert Disaster";
    private const string Set = "Edge of Eternities";
    private const string Printing = "divert-disaster|edge-of-eternities";
    private const string Cost = "{1}{U}";
    private const string Text = "Counter target spell unless its controller pays {2}. If they do, you create a Lander token.";
    internal const string PaymentPrefix = "magic.divert-disaster-payment:";
    internal static readonly TokenDefinitionSpec Lander = TokenDefinitionReader.Read("Create a Lander token.")!;
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Blue]);
    private static readonly StackTargetSpec Target = new("target spell", (_, entry) => entry.Kind == StackItemKind.Spell);
    private static readonly UnlessPaymentEffect Effect = new(new UnlessPaymentCondition(PaymentPayer.TargetController,
        new StaticValue(2)), new CounterTargetSpellEffect(), new CreateTokenEffect(Lander.DefinitionId));

    private static bool Matches(string id, string set, string number, string cost, string text, IReadOnlyList<string> types) =>
        id == Printing && set == Set && number == "55" && cost == Cost && text == Text && types is [MagicCardTypes.Instant];

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => new([], Matches(card.Id, card.SetName,
        card.CollectorNumber, card.ManaCost, card.OracleText, card.Types) && card.Power.Length == 0 && card.Toughness.Length == 0
        ? [] : [card.OracleText], []);

    internal static bool CreatesLander(CardDefinition def) => def.Name == Name && def.OracleText == def.RulesText
        && Matches(def.Id, def.SetCode, def.CollectorNumber, def.PrintedManaCost ?? string.Empty, def.OracleText, def.Types)
        && def.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && def.Keywords.Count == 0
        && def.ManaValue == Price.Value && def.ManaColors is ["Blue" or "U"];

    internal static ICardAbility? ReadSpell(CardDefinition def) => CreatesLander(def)
        ? new ActivatedAbility(Printing + ":spell", "Cast " + Name, [new MagicManaCost(Price)], [Target], [Effect], Text) : null;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { IsManaAbility: false, Activation.Count: 0, Costs: [MagicManaCost mana], Targets: [var target], Effects: [var effect] }
        && ability.Id == Printing + ":spell" && ability.Text == Text && SamePrice(mana.Cost)
        && ReferenceEquals(target, Target) && ReferenceEquals(effect, Effect);

    internal static bool Accept(MagicCardPool pool, CardDefinition def) => CreatesLander(def)
        && IsProgram(pool.SpellEntryOf(def.Id)) && SamePrice(pool.GetManaCost(def))
        && pool.GetTargetSpecs(def) is [var target] && ReferenceEquals(target, Target)
        && pool.GetAbilities(def).Count == 0 && MagicCardPool.StaticEffectsOf(def).Count == 0;

    private static bool SamePrice(MagicMana.ManaCost cost) => cost.Value == Price.Value && cost.Colors.SequenceEqual(Price.Colors);
}
