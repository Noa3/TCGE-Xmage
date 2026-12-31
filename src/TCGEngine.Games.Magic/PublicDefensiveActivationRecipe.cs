// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete public defensive activations from Prophecy.</summary>
internal static class PublicDefensiveActivationRecipe
{
    internal const string Wall = "Quicksilver Wall", Sanctuary = "Samite Sanctuary";
    private const string Set = "Prophecy", Suffix = ":public-defense";
    private const string DefenderText = "Defender (This creature can't attack.)";
    private const string WallText = "{4}: Return Quicksilver Wall to its owner's hand. Any player may activate this ability.";
    private const string SanctuaryText = "{2}: Prevent the next 1 damage that would be dealt to target creature this turn. Any player may activate this ability.";
    private static readonly MagicManaCost WallPrice = new(new(4, [])), SanctuaryPrice = new(new(2, []));

    internal static bool Knows(string name) => name is Wall or Sanctuary;
    private static string ActivationText(string name) => name == Wall ? WallText : SanctuaryText;
    private static MagicColors Color(string name) => name == Wall ? MagicColors.Blue : MagicColors.White;
    private static string DefinitionId(string name) => XmageCard.Slug(name) + "|prophecy";

    private static bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        Knows(name) && id == DefinitionId(name) && set == Set && (name == Wall
            ? number == "41" && cost == "{2}{U}" && types.SequenceEqual([MagicCardTypes.Creature, "Wall"]) && text == DefenderText + "$" + WallText
            : number == "21" && cost == "{2}{W}" && types.SequenceEqual([MagicCardTypes.Enchantment]) && text == SanctuaryText);

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == card.OracleText && card.ManaValue == 2 && card.Stats.Extra.Count == 0
        && (card.Name == Wall ? card.Stats is { Power: 1, Toughness: 6 } && card.Keywords is [MagicKeywords.Defender] && card.ManaColors is ["Blue" or "U"]
            : card.Stats is { Power: 0, Toughness: 0 } && card.Keywords.Count == 0 && card.ManaColors is ["White" or "W"]);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        if (card.Name == Wall && card.Power == "1" && card.Toughness == "6")
            return new([new ActivatedAbility(card.Id + Suffix, "Return this creature to its owner's hand", [WallPrice], [],
                [new ReturnSourceToOwnersHandEffect()], WallText)], [], [MagicKeywords.Defender]);
        if (card.Name == Sanctuary && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness))
            return new([new ActivatedAbility(card.Id + Suffix, "Prevent 1 damage", [SanctuaryPrice], [MagicTargets.Creature],
                [new PreventDamageUntilEndOfTurnEffect(1)], SanctuaryText)], [], []);
        return new([], [card.OracleText], []);
    }

    internal static string? WallSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 4, Colors.Count: 0 } }], Effects: [ReturnSourceToOwnersHandEffect], Text: WallText,
    } && ability.Id == DefinitionId(Wall) + Suffix ? DefinitionId(Wall) : null;

    internal static string? SanctuarySource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets: [var target],
        Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } }], Effects: [PreventDamageUntilEndOfTurnEffect { Amount: 1 }], Text: SanctuaryText,
    } && ReferenceEquals(target, MagicTargets.Creature) && ability.Id == DefinitionId(Sanctuary) + Suffix ? DefinitionId(Sanctuary) : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && (card.Name == Wall ? WallSource(ability) : SanctuarySource(ability)) == card.Id;

    private static bool MatchesCost(MagicMana.ManaCost cost, CardDefinition card) => cost.Value == 2
        && cost.Colors is [var color] && color == Color(card.Name);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new(2, [Color(card.Name)]))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), card)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && activation.Text == ActivationText(card.Name) && Supports(card, activation);
}

// The resolver checks the source incarnation first. This is a zone move, never a target or a cost.
internal sealed class ReturnSourceToOwnersHandEffect : EffectComponent
{
    public override string Id => "return-source-to-owners-hand";
    public override string Describe() => "return this permanent to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
            context.Runtime.MoveCard(source.Id, ZoneId.Of(ZoneKind.Hand, source.Owner));
    }
}
