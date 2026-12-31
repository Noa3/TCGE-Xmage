// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete targeted and nontargeted graveyard sweeps for known printings.</summary>
internal static class GraveyardSweepRecipe
{
    internal const string Crypt = "Tormod's Crypt", Morningtide = "Morningtide", Honor = "Honor the Fallen";
    internal const string Incursion = "Crypt Incursion";
    private const string CryptSuffix = ":sacrifice_exile_player_graveyard";
    private const string OldCryptText = "Exile all cards from target player's graveyard.";
    private const string NewCryptText = "Exile target player's graveyard.";
    private const string LegacyCryptTap = "{tap}, Sacrifice Tormod's Crypt: " + OldCryptText;
    private const string LegacyCryptT = "{T}, Sacrifice Tormod's Crypt: " + OldCryptText;
    private const string HonorText = "Exile all creature cards from all graveyards. You gain 1 life for each card exiled this way.";
    private const string IncursionText = "Exile all creature cards from target player's graveyard. You gain 3 life for each card exiled this way.";
    private static readonly MagicMana.ManaCost SweepPrice = new(1, [MagicColors.White]);
    private static readonly MagicMana.ManaCost IncursionPrice = new(2, [MagicColors.Black]);
    private static readonly PlayerTargetSpec IncursionTarget = new();

    private static bool CryptPrinting(string id, string set, string number, string? rarity, string text) =>
        id == XmageCard.Slug(Crypt) + "|" + XmageCard.Slug(set) && (set, number) switch
        {
            ("Commander 2014", "278") or ("Magic 2013", "219") or ("Magic 2015", "237")
                or ("Time Spiral Timeshifted", "115") or ("Core Set 2021", "241") =>
                text is LegacyCryptT or LegacyCryptTap or "{T}, Sacrifice this artifact: " + NewCryptText,
            ("Chronicles", "89") => rarity == "C" && text == LegacyCryptT,
            ("The Dark", "109") or ("Friday Night Magic", "93") => rarity == "U" && text == LegacyCryptTap,
            _ => false,
        };

    internal static OracleInterpreter.Result ReadCrypt(XmageCard card) => card.Name == Crypt
        && card.Types is [MagicCardTypes.Artifact] && card.ManaCost == "{0}"
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        && CryptPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.OracleText)
        ? new([new ActivatedAbility(card.Id + CryptSuffix, "Exile target player's graveyard",
            [new TapCost(), new SacrificeCost(1)], [new PlayerTargetSpec()],
            [new ExileTargetPlayerGraveyardEffect()], card.OracleText)], [], [])
        : new([], [card.OracleText], []);

    internal static bool IsCryptActivation(CardDefinition card, ICardAbility ability) =>
        ability.Id == card.Id + CryptSuffix && ability.Text == card.OracleText
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0,
            Costs: [TapCost, SacrificeCost { Count: 1 }], Targets: [PlayerTargetSpec { OpponentsOnly: false }],
            Effects: [ExileTargetPlayerGraveyardEffect] };

    internal static bool AcceptCrypt(MagicCardPool pool, CardDefinition card) => card.Name == Crypt
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{0}" && card.ManaValue == 0
        && card.ManaColors.Count == 0 && card.Costs.Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.GetManaCost(card).TotalRequired == 0 && IsPlain(card)
        && card.SetCode is { } set && card.CollectorNumber is { } number
        && CryptPrinting(card.Id, set, number, card.Rarity, card.OracleText)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [ActivatedAbility ability] && IsCryptActivation(card, ability);

    private static bool IsMorningtide(CardDefinition card) => card.Name == Morningtide
        && card.Id == "morningtide|torment" && card.SetCode == "Torment" && card.CollectorNumber == "10"
        && card.Types is [MagicCardTypes.Sorcery] && card.PrintedManaCost == "{1}{W}" && card.ManaValue == 1
        && card.ManaColors is ["White" or "W"] && IsPlain(card)
        && card.OracleText is "Exile all cards from all graveyards." or "Exile all graveyards.";

    private static bool IsHonor(CardDefinition card) => card.Name == Honor
        && card.Id == "honor-the-fallen|mercadian-masques" && card.SetCode == "Mercadian Masques" && card.CollectorNumber == "21"
        && card.Types is [MagicCardTypes.Instant] && card.PrintedManaCost == "{1}{W}" && card.ManaValue == 1
        && card.ManaColors is ["White" or "W"] && IsPlain(card) && card.OracleText == HonorText;

    private static bool IsIncursion(CardDefinition card) => card.Name == Incursion
        && (card.Id, card.SetCode, card.CollectorNumber) is
            (("crypt-incursion|dragon-s-maze", "Dragon's Maze", "23")
            or ("crypt-incursion|tales-of-middle-earth-commander", "Tales of Middle-earth Commander", "198"))
        && card.Types is [MagicCardTypes.Instant] && card.PrintedManaCost == "{2}{B}" && card.ManaValue == 2
        && card.ManaColors is ["Black" or "B"] && IsPlain(card) && card.OracleText == IncursionText;

    internal static bool KnowsSpell(string name) => name is Morningtide or Honor or Incursion;

    internal static ICardAbility? ReadSpell(CardDefinition card)
    {
        if (card.Name == Incursion)
            return IsIncursion(card) ? new ActivatedAbility(card.Id + ":spell", "Cast " + Incursion,
                [new MagicManaCost(IncursionPrice)], [IncursionTarget], [new ExileTargetGraveyardCreaturesAndGainLifeEffect()], card.OracleText) : null;
        IEffect? effect = card.Name switch
        {
            Morningtide when IsMorningtide(card) => new ExileAllGraveyardsEffect(),
            Honor when IsHonor(card) => new ExileGraveyardCreaturesAndGainLifeEffect(),
            _ => null,
        };
        return effect is null ? null : new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(SweepPrice)], [], [effect], card.OracleText);
    }

    internal static bool AcceptSpell(MagicCardPool pool, CardDefinition card) => card.Name == Incursion
        ? AcceptIncursion(pool, card) : AcceptUntargetedSweep(pool, card);

    private static bool AcceptIncursion(MagicCardPool pool, CardDefinition card) => IsIncursion(card)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var effective] && ReferenceEquals(effective, IncursionTarget)
        && pool.TargetsEntryOf(card.Id) is [var stored] && ReferenceEquals(stored, IncursionTarget)
        && pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.Black] }
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0,
            Targets: [var target], Costs: [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Black] } }],
            Effects: [ExileTargetGraveyardCreaturesAndGainLifeEffect] } spell
        && ReferenceEquals(target, IncursionTarget) && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText;

    private static bool AcceptUntargetedSweep(MagicCardPool pool, CardDefinition card) => (IsMorningtide(card) || IsHonor(card))
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetManaCost(card) is { Value: 1, Colors: [MagicColors.White] }
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0,
            Targets.Count: 0, Costs: [MagicManaCost { Cost: { Value: 1, Colors: [MagicColors.White] } }],
            Effects: [var effect] } spell && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && (card.Name == Honor ? effect is ExileGraveyardCreaturesAndGainLifeEffect : effect is ExileAllGraveyardsEffect);

    private static bool IsPlain(CardDefinition card) => card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };
}

internal sealed class ExileAllGraveyardsEffect : EffectComponent
{
    public override string Id => "exile-all-graveyards";
    public override string Describe() => "exile all graveyards";
    public override void Resolve(EffectContext context) => context.Runtime.ExileAllGraveyardsTogether();
}

internal sealed class ExileGraveyardCreaturesAndGainLifeEffect : EffectComponent
{
    public override string Id => "exile-graveyard-creatures-and-gain-life";
    public override string Describe() => "exile all creature cards from all graveyards, then gain 1 life per card exiled this way";

    public override void Resolve(EffectContext context)
    {
        var exiled = context.Runtime.ExileFromAllGraveyardsTogether(static card => card.HasType(MagicCardTypes.Creature));
        if (exiled > 0)
            context.Runtime.GainLife(context.Controller, exiled);
    }
}

internal sealed class ExileTargetGraveyardCreaturesAndGainLifeEffect : EffectComponent
{
    public override string Id => "exile-target-graveyard-creatures-and-gain-life";
    public override string Describe() => "exile all creature cards from target player's graveyard, then gain 3 life per card exiled this way";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { } player) return;
        var exiled = context.Runtime.ExileFromGraveyardTogether(player.Id, static card => card.HasType(MagicCardTypes.Creature));
        if (exiled > 0)
            context.Runtime.GainLife(context.Controller, 3 * exiled);
    }
}
