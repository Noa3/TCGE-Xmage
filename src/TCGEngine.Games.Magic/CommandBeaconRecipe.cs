// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class CommandBeaconRecipe
{
    internal const string Name = "Command Beacon";
    internal const string Suffix = ":commander_to_hand";
    private const string Tail = ": Put your commander into your hand from the command zone.";

    private static bool ReadFields(string text, out string mana, out string move)
    {
        mana = move = string.Empty;
        if (text.Split('$', StringSplitOptions.TrimEntries) is not [var first, var second]
            || first is not ("{T}: Add {C}." or "{tap}: Add {C}.")
            || second is not ("{T}, Sacrifice this land" + Tail or "{T}, Sacrifice Command Beacon" + Tail
                or "{tap}, Sacrifice Command Beacon" + Tail)) return false;
        mana = first; move = second;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Land] || card.ManaCost.Length != 0 || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || !ReadFields(card.OracleText, out var mana, out var move))
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], mana, isManaAbility: true),
            new ActivatedAbility(card.Id + Suffix, "Put your commander into your hand", [new TapCost(), new SacrificeCost(1)], [],
                [new CommandBeaconEffect()], move),
        ], [], []);
    }

    internal static bool IsMove(ICardAbility ability) => ability is ActivatedAbility { IsManaAbility: false,
        CanActivateOnSelf: true, Activation.Count: 0, Costs: [TapCost, SacrificeCost { Count: 1 }],
        Targets.Count: 0, Effects: [CommandBeaconEffect] } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Name == Name && card.Types is [MagicCardTypes.Land]
        && card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0 && card.ManaColors.Count == 0
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.RulesText == card.OracleText && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && ReadFields(card.OracleText, out var manaText, out var moveText)
        && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility move]
        && mana.Id == card.Id + ":tap_mana" && mana.Text == manaText && move.Id == card.Id + Suffix && move.Text == moveText
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Costs: [TapCost], Targets.Count: 0,
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
        && IsMove(move);
}

// Designation and the replacement decision are owned by the Magic rules, not by the card definition.
internal sealed class CommandBeaconEffect : EffectComponent
{
    public override string Id => "commander-command-zone-to-hand";
    public override string Describe() => "Put your commander into your hand from the command zone";
    public override void Resolve(EffectContext context) => throw new InvalidOperationException("Command Beacon must resolve through the Magic rules.");
}
