// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CrookOfCondemnationRecipe
{
    internal const string Name = "Crook of Condemnation";
    private const string Id = "crook-of-condemnation|hour-of-devastation";
    private const string TargetId = Id + ":tap_exile_graveyard_card";
    private const string SweepId = Id + ":exile_source_sweep_graveyards";
    private const string TargetText = ": Exile target card from a graveyard.";

    private static bool Text(string text, out string[] lines)
    {
        lines = text.Split('$');
        return lines is ["{1}, {t}" + TargetText or "{1}, {T}" + TargetText or "{1}, {tap}" + TargetText,
            "{1}, Exile Crook of Condemnation: Exile all cards from all graveyards."
            or "{1}, Exile this artifact: Exile all graveyards."];
    }

    internal static OracleInterpreter.Result Read(XmageCard card) => card.Name == Name
        && card.Id == Id && card.SetName == "Hour of Devastation" && card.CollectorNumber == "159"
        && card.Types is [MagicCardTypes.Artifact] && card.ManaCost == "{2}"
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && Text(card.OracleText, out var lines)
        ? new([
            new ActivatedAbility(TargetId, "Exile target card from a graveyard",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new TapCost()],
                [MagicTargets.CardInAnyGraveyard], [new ExileEffect()], lines[0]),
            new ActivatedAbility(SweepId, "Exile all graveyards",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new ExileSourceActivationCost()],
                [], [new ExileAllGraveyardsEffect()], lines[1])], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsTargeted(ICardAbility? ability) => ability is ActivatedAbility
        { Id: TargetId, CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, TapCost],
          Targets: [var target], Effects: [ExileEffect] }
        && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard);

    internal static bool IsSweep(ICardAbility? ability) => ability is ActivatedAbility
        { Id: SweepId, CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
          Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, ExileSourceActivationCost],
          Targets.Count: 0, Effects: [ExileAllGraveyardsEffect] };

    internal static bool SupportsSweep(CardDefinition card, ICardAbility ability) => Matches(card, out var lines)
        && IsSweep(ability) && ability.Text == lines[1];

    private static bool Matches(CardDefinition card, out string[] lines) => Text(card.OracleText, out lines)
        && card.Name == Name && card.Id == Id
        && card.SetCode == "Hour of Devastation" && card.CollectorNumber == "159"
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{2}" && card.ManaValue == 2
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var lines)
        && pool.GetManaCost(card) is { Value: 2, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility target, ActivatedAbility sweep]
        && IsTargeted(target) && target.Text == lines[0] && IsSweep(sweep) && sweep.Text == lines[1];
}
