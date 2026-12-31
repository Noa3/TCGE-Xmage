// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Ravnica artifact's independent, paid exile-and-return activation.</summary>
internal static class VoyagerStaffRecipe
{
    internal const string Name = "Voyager Staff";
    internal const string Printing = "voyager-staff|ravnica-city-of-guilds";
    internal const string ReturnText = "Return the exiled card to the battlefield under its owner's control at the beginning of the next end step.";
    private const string Instructions = "Exile target creature. " + ReturnText;
    private const string LegacyText = "{2}, Sacrifice Voyager Staff: " + Instructions;
    private const string OracleText = "{2}, Sacrifice this artifact: " + Instructions;
    private const string Activation = Printing + ":ability";

    private static bool Matches(string id, string name, string? set, string? number, string? cost, IReadOnlyList<string> types, string text) =>
        id == Printing && name == Name && set == "Ravnica: City of Guilds" && number == "274" && cost == "{1}"
        && types is [MagicCardTypes.Artifact] && text is LegacyText or OracleText;

    internal static bool Matches(CardDefinition card) => card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.ManaValue == 1 && card.ManaColors.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([new ActivatedAbility(Activation, "Exile target creature until the next end step",
            [new MagicManaCost(new(2, [])), new SacrificeCost(1)], [MagicTargets.Creature], [new ExileInstruction()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: Activation, Text: LegacyText or OracleText, IsManaAbility: false, CanActivateOnSelf: true,
        Activation.Count: 0, Targets: [var target],
        Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }, SacrificeCost { Count: 1 }],
        Effects: [ExileInstruction],
    } && ReferenceEquals(target, MagicTargets.Creature);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetAbilities(card) is [var activation] && IsProgram(activation) && activation.Text == card.OracleText
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 } && pool.GetTargetSpecs(card).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0;

    internal sealed class ExileInstruction : EffectComponent
    {
        public override string Id => "voyager-staff:exile-and-schedule-return";
        public override string Describe() => Instructions;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Voyager Staff requires the Magic resolver.");
    }
}
