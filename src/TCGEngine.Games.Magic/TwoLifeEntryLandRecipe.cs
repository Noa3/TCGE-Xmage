// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole single-mana lands with a mandatory two-life self-entry trigger.</summary>
internal static class TwoLifeEntryLandRecipe
{
    private const string Crossroads = "Kabira Crossroads";
    private const string Fountain = "Radiant Fountain";
    internal static bool Knows(string name) => name is Crossroads or Fountain;

    private static bool TryReadText(string name, string text, out string gain, out string mana, out MagicColors color)
    {
        gain = mana = string.Empty;
        color = name == Crossroads ? MagicColors.White : MagicColors.Colorless;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (name == Crossroads)
        {
            if (fields.Length != 3 || !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0]))
                return false;
        }
        else if (name != Fountain || fields.Length != 2)
            return false;

        gain = fields[^2];
        mana = fields[^1];
        var manaBody = $": Add {{{color.Letter()}}}.";
        return (gain == $"When {name} enters the battlefield, you gain 2 life."
                || gain == $"When {name} enters, you gain 2 life."
                || gain == "When this land enters, you gain 2 life.")
            && (mana == "{T}" + manaBody || mana == "{tap}" + manaBody);
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost != string.Empty || card.Types is not [MagicCardTypes.Land] || card.Power != string.Empty
            || card.Toughness != string.Empty || card.Loyalty is not null
            || !TryReadText(card.Name, card.OracleText, out var gain, out var mana, out var color))
            return new OracleInterpreter.Result([], [card.OracleText], []);

        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddManaEffect(color)], mana, isManaAbility: true),
            new TriggeredAbility(card.Id + ":event0", gain[..gain.IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new ChangeLifeEffect(2)], gain)
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.Types is [MagicCardTypes.Land]
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.Keywords.Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0
        && pool.GetTargetSpecs(definition).Count == 0
        && TryReadText(definition.Name, definition.OracleText, out var gainText, out var manaText, out var color)
        && pool.GetAbilities(definition) is [ActivatedAbility mana, TriggeredAbility gain]
        && mana.Id == definition.Id + ":tap_mana" && mana.Text == manaText && mana.IsManaAbility
        && mana.Targets.Count == 0 && mana.Activation.Count == 0 && mana.Costs is [TapCost]
        && mana.Effects is [AddManaEffect { Amount: 1 } add] && add.Color == color
        && gain.Id == definition.Id + ":event0" && gain.Text == gainText && gain.Trigger == TriggerType.OnEnterBattlefield
        && gain.NeedsOnBattlefield && gain.Step.Length == 0 && gain.Conditions.Count == 0 && gain.Costs.Count == 0
        && gain.Targets.Count == 0 && gain.Effects is [ChangeLifeEffect { Value: StaticValue { Value: 2 }, Who: null }];
}
