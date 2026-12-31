// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BlessingRecipe
{
    internal const string Name = "Blessing";
    internal const string Printing = "blessing|limited-edition-alpha";
    internal const string SpellId = Printing + ":spell";
    internal const string PumpId = Printing + ":enchanted-pump";
    private const string Edition = "Limited Edition Alpha";
    private const string Cost = "{W}{W}";
    private const string PumpText = "{W}: Enchanted creature gets +1/+1 until end of turn.";
    private const string Text = "Enchant creature$" + PumpText;
    private static readonly MagicMana.ManaCost CastPrice = new(0, [MagicColors.White, MagicColors.White]);
    private static readonly MagicMana.ManaCost PumpPrice = new(0, [MagicColors.White]);

    // The bundled XMage slot for physical LEA #7 is 191.
    private static bool Matches(string name, string id, string? edition, string? slot, string? cost, string text) =>
        (name, id, edition, slot, cost, text) == (Name, Printing, Edition, "191", Cost, Text);

    internal static bool IsAlphaCandidate(CardDefinition card) => card.Name == Name && card.SetCode == Edition;

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) =>
        Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText)
        && card.Rarity == "R" && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([new ActivatedAbility(PumpId, Name, [new MagicManaCost(PumpPrice)], [], [new PumpInstruction()], PumpText)], [], [])
            : null;

    internal static bool Matches(CardDefinition card) =>
        Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText)
        && card.Rarity == "R" && card.RulesText == Text && card.Types is [MagicCardTypes.Enchantment, "Aura"]
        && card.ManaValue == 0 && card.ManaColors is ["White", "White"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0;

    // The match registry merges registered activations into the definition; the printed
    // fingerprint above must work both before and after that projection (e.g. Chaos Warp).
    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card) && card.Abilities.Count == 0
        ? new(SpellId, "Cast " + Name, [new MagicManaCost(CastPrice)], [MagicTargets.Creature], [new AttachAuraEffect()], Text)
        : null;

    internal static bool IsPump(ICardAbility? ability) => ability is ActivatedAbility
    {
        Id: PumpId, Text: PumpText, Effects: [PumpInstruction], Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.White] } }],
        Targets.Count: 0, Activation.Count: 0, IsManaAbility: false, CanActivateOnSelf: true,
    };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && card.Abilities.Count == 0
        && card.Costs is [MagicManaCost printed] && IsCastPrice(printed.Cost) && IsCastPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, MagicTargets.Creature)
        && pool.GetTargetSpecs(card) is [var castTarget] && ReferenceEquals(castTarget, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Id: SpellId, Text: Text, Effects: [AttachAuraEffect],
            Costs: [MagicManaCost casting], Targets: [var spellTarget], IsManaAbility: false, Activation.Count: 0 }
        && ReferenceEquals(spellTarget, MagicTargets.Creature) && IsCastPrice(casting.Cost)
        && pool.GetAbilities(card) is [var pump] && IsPump(pump) && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool IsCastPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.White, MagicColors.White] };

    internal sealed class PumpInstruction : EffectComponent
    {
        public override string Id => "blessing.enchanted-pump";
        public override string Describe() => "Enchanted creature gets +1/+1 until end of turn";
        public override void Resolve(EffectContext ctx) => throw new InvalidOperationException("Blessing needs its attachment binding.");
    }
}
