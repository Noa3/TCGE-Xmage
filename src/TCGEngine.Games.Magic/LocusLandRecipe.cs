// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete Locus land programs using the shared live battlefield count.</summary>
internal static class LocusLandRecipe
{
    private const string Cloud = "Cloudpost", Glimmer = "Glimmerpost", Trench = "Trenchpost";
    private const string ManaSuffix = ":tap_mana", EntrySuffix = ":event0";
    internal const string MillSuffix = ":tap_mill_loci";
    private const string FixedMana = "{T}: Add {C}.";
    private const string MillText = "{3}, {T}: Target player mills a card for each Locus you control.";

    internal static bool Knows(string name) => name is Cloud or Glimmer or Trench;

    internal static bool IsTrenchpostMill(ICardAbility ability) => ability is ActivatedAbility
        { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
          Costs: [ResourceCost { ResourceType: MagicResources.Mana, Amount: 3 }, TapCost],
          Targets: [PlayerTargetSpec { OpponentsOnly: false }], Effects: [MillTargetPlayerEffect { CountsControlledLoci: true }],
          Text: MillText } && ability.Id.EndsWith(MillSuffix, StringComparison.Ordinal);

    private static bool Matches(string name, IReadOnlyList<string> types, string oracle, out string[] fields)
    {
        fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        if (types is not [MagicCardTypes.Land, "Locus"] || fields is not [var first, var second]) return false;
        return name switch
        {
            Cloud => LandEntryRules.IsTappedClause(name, types, first)
                && second is "{T}: Add {C} for each Locus on the battlefield." or "{tap}: Add {C} for each Locus on the battlefield.",
            Glimmer => first is "When Glimmerpost enters the battlefield, you gain 1 life for each Locus on the battlefield."
                or "When this land enters, you gain 1 life for each Locus on the battlefield."
                && second is "{T}: Add {C}." or "{tap}: Add {C}.",
            Trench => first == FixedMana && second == MillText,
            _ => false,
        };
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost != string.Empty || card.Power != string.Empty || card.Toughness != string.Empty
            || card.Loyalty is not null || !Matches(card.Name, card.Types, card.OracleText, out var fields))
            return new([], [card.OracleText], []);

        var cloud = card.Name == Cloud;
        var mana = new ActivatedAbility(card.Id + ManaSuffix, "Add colorless mana", [new TapCost()], [],
            [cloud ? new AddManaPerLocusEffect() : new AddManaEffect(MagicColors.Colorless)],
            card.Name == Trench ? fields[0] : fields[1], isManaAbility: true);
        if (card.Name == Trench)
            return new([mana, new ActivatedAbility(card.Id + MillSuffix, "Mill for the Loci you control",
                [new ResourceCost(MagicResources.Mana, 3), new TapCost()], [new PlayerTargetSpec()],
                [new MillTargetPlayerEffect()], fields[1])], [], []);
        return new(cloud ? [mana] : [mana, new TriggeredAbility(card.Id + EntrySuffix,
            fields[0][..fields[0].IndexOf(',')], TriggerType.OnEnterBattlefield, [], [],
            [new ChangeLifeEffect(new CountBattlefieldLoci())], fields[0])], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (card.PrintedManaCost != string.Empty || card.ManaValue != 0 || card.Costs.Count != 0 || card.ManaColors.Count != 0
            || card.Keywords.Count != 0 || card.Stats.Power != 0 || card.Stats.Toughness != 0 || card.Stats.Extra.Count != 0
            || card.RulesText != card.OracleText || !Matches(card.Name, card.Types, card.OracleText, out var fields)
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.SpellEntryOf(card.Id) is not null || MagicCardPool.StaticEffectsOf(card).Count != 0) return false;

        var abilities = pool.GetAbilities(card);
        if (abilities.FirstOrDefault() is not ActivatedAbility mana || mana.Id != card.Id + ManaSuffix
            || mana.Text != (card.Name == Trench ? fields[0] : fields[1]) || !mana.IsManaAbility || !mana.CanActivateOnSelf || mana.Costs is not [TapCost]
            || mana.Targets.Count != 0 || mana.Activation.Count != 0) return false;

        if (card.Name == Cloud) return abilities.Count == 1 && mana.Effects is [AddManaPerLocusEffect];
        if (mana.Effects is not [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]) return false;
        if (card.Name == Trench)
            return abilities is [_, var mill] && mill.Id == card.Id + MillSuffix && IsTrenchpostMill(mill);
        return abilities is [_, TriggeredAbility gain] && gain.Id == card.Id + EntrySuffix && gain.Text == fields[0]
            && gain.Trigger == TriggerType.OnEnterBattlefield && gain.NeedsOnBattlefield && gain.Step.Length == 0
            && gain.Conditions.Count == 0 && gain.Costs.Count == 0 && gain.Targets.Count == 0
            && gain.Effects is [ChangeLifeEffect { Who: null, Value: CountBattlefieldLoci }];
    }
}

internal sealed class CountBattlefieldLoci : IDynamicValue
{
    internal static int Count(MatchState state, PlayerId? controller = null) => state.Battlefields.Count(card =>
        (controller is null || card.Controller == controller) && MagicRules.IsCurrentLand(state, card)
        && MagicRules.HasCurrentLandSubtype(state, card, "Locus"));

    public int Amount(MatchState state, AbilityResolution resolution) => Count(state);
    public string Describe() => "the number of Loci on the battlefield";
}

internal sealed class AddManaPerLocusEffect : EffectComponent
{
    public override string Id => "mana-per-locus";
    public override string Describe() => "add {C} for each Locus on the battlefield";
    public override void Resolve(EffectContext context)
    {
        var amount = CountBattlefieldLoci.Count(context.State);
        if (amount > 0) new AddManaEffect(MagicColors.Colorless, amount).Resolve(context);
    }
}
