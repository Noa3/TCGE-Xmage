// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Fixed colorless mana, paid self-untap, and the distinct turn-step restriction.</summary>
internal static class MonolithArtifactRecipe
{
    private const string Basalt = "Basalt Monolith", Grim = "Grim Monolith";
    private const string ManaSuffix = ":tap_mana", UntapSuffix = ":untap_self";
    private static int CastPrice(string name) => name switch { Basalt => 3, Grim => 2, _ => 0 };
    private static int UntapPrice(string name) => name == Grim ? 4 : 3;

    internal static bool Knows(string name) => name is Basalt or Grim;
    private static string PrintedPrice(string name) => $"{{{CastPrice(name)}}}";

    private static string[]? ReadFields(string name, string text)
    {
        if (!Knows(name)) return null;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (name == Grim && fields is [var skip, "", var mana, "", var untap]) fields = [skip, mana, untap];
        if (fields is not [var restriction, "{T}: Add {C}{C}{C}." or "{tap}: Add {C}{C}{C}.", var reset]) return null;
        var price = $"{{{UntapPrice(name)}}}: Untap ";
        return restriction == $"{name} doesn't untap during your untap step." && reset == price + name + "."
            || restriction == "This artifact doesn't untap during your untap step." && reset == price + "this artifact."
            ? fields : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != PrintedPrice(card.Name) || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ManaSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless, 3)], fields[1], isManaAbility: true),
            new ActivatedAbility(card.Id + UntapSuffix, "Untap " + card.Name,
                [new MagicManaCost(new MagicMana.ManaCost(UntapPrice(card.Name), []))], [], [new MonolithUntapEffect()], fields[2]),
        ], [], []);
    }

    internal static bool IsUntap(ICardAbility ability) => ability is ActivatedAbility { Effects: [MonolithUntapEffect] };

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => card.Types is [MagicCardTypes.Artifact]
        && card.PrintedManaCost == PrintedPrice(card.Name) && card.ManaValue == CastPrice(card.Name)
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Costs is [MagicManaCost { Cost: { Colors.Count: 0 } declared }] && declared.Value == CastPrice(card.Name)
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.RulesText == card.OracleText
        && pool.GetManaCost(card) is { Colors.Count: 0 } cast && cast.Value == CastPrice(card.Name)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.GetTargetSpecs(card).Count == 0
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Colors.Count: 0 } registered }]
        && registered.Value == cast.Value && pool.TargetsEntryOf(card.Id).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && ReadFields(card.Name, card.OracleText) is { } fields && pool.GetAbilities(card) is [ActivatedAbility mana, ActivatedAbility untap]
        && mana.Id == card.Id + ManaSuffix && mana.Text == fields[1]
        && mana is { IsManaAbility: true, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Costs: [TapCost],
            Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 3 }] }
        && SupportsUntap(card, untap, fields[2]);

    internal static bool SupportsUntap(CardDefinition card, ActivatedAbility ability) =>
        ReadFields(card.Name, card.OracleText) is { } fields && SupportsUntap(card, ability, fields[2]);

    private static bool SupportsUntap(CardDefinition card, ActivatedAbility ability, string text) =>
        ability.Id == card.Id + UntapSuffix && ability.Text == text
        && ability is { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Colors.Count: 0 } cost }], Effects: [MonolithUntapEffect] }
        && cost.Value == UntapPrice(card.Name);
}

internal sealed class MonolithUntapEffect : EffectComponent
{
    public override string Id => "untap-original-monolith";
    public override string Describe() => "untap the original Monolith";

    public override void Resolve(EffectContext context)
    {
        // The dispatcher has checked the paid ability's captured battlefield incarnation.
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, IsTapped: true } card)
            context.Runtime.Untap(card.Id);
    }
}
