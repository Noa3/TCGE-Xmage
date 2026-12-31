// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PublicDiscardActivationRecipe
{
    internal const string Prowler = "Oona's Prowler", Cluster = "Saproling Cluster";
    private const string Lorwyn = "Lorwyn", Nemesis = "Nemesis", Suffix = ":public-discard";
    private const string ProwlerText = "Discard a card: Oona's Prowler gets -2/-0 until end of turn. Any player may activate this ability.";
    private const string ClusterText = "{1}, Discard a card: Put a 1/1 green Saproling creature token onto the battlefield. Any player may activate this ability.";
    private const string Duration = "until end of turn";
    private static readonly TokenDefinitionSpec Saproling = TokenDefinitionReader.Read("Create a 1/1 green Saproling creature token.")
        ?? throw new InvalidOperationException("The Saproling template could not be read.");

    internal static bool Knows(string name) => name is Prowler or Cluster;
    private static string IdOf(string name) => XmageCard.Slug(name) + (name == Prowler ? "|lorwyn" : "|nemesis");
    private static MagicColors Color(string name) => name == Prowler ? MagicColors.Black : MagicColors.Green;

    private static bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        Knows(name) && id == IdOf(name) && (name == Prowler
            ? set == Lorwyn && number == "133" && cost == "{1}{B}" && types.SequenceEqual([MagicCardTypes.Creature, "Faerie Rogue"])
                && text == "Flying$" + ProwlerText
            : set == Nemesis && number == "114" && cost == "{1}{G}" && types.SequenceEqual([MagicCardTypes.Enchantment]) && text == ClusterText);

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == card.OracleText && card.ManaValue == 1 && card.Stats.Extra.Count == 0
        && (card.Name == Prowler ? card.Stats is { Power: 3, Toughness: 1 } && card.Keywords is [MagicKeywords.Flying] && card.ManaColors is ["Black" or "B"]
            : card.Stats is { Power: 0, Toughness: 0 } && card.Keywords.Count == 0 && card.ManaColors is ["Green" or "G"]);

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText) || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        if (card.Name == Prowler && card.Power == "3" && card.Toughness == "1")
            return new([new ActivatedAbility(card.Id + Suffix, "Give this creature -2/-0", [new DiscardCost(1)], [],
                [new ModifySourceStatsEffect(-2, 0)], ProwlerText)], [], [MagicKeywords.Flying]);
        if (card.Name == Cluster && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness))
            return new([new ActivatedAbility(card.Id + Suffix, "Create a Saproling token", [new MagicManaCost(new(1, [])), new DiscardCost(1)], [],
                [new CreateTokenEffect(Saproling.DefinitionId)], ClusterText)], [], []);
        return new([], [card.OracleText], []);
    }

    internal static string? ProwlerSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Text: ProwlerText,
        Costs: [DiscardCost { Count: 1 }], Effects: [ModifySourceStatsEffect { Power: -2, Toughness: 0, DurationText: Duration }],
    } && ability.Id == IdOf(Prowler) + Suffix ? IdOf(Prowler) : null;

    internal static string? ClusterSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Text: ClusterText,
        Costs: [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, DiscardCost { Count: 1 }],
        Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } token],
    } && token.TokenDefinitionId == Saproling.DefinitionId && ability.Id == IdOf(Cluster) + Suffix ? IdOf(Cluster) : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card)
        && (card.Name == Prowler ? ProwlerSource(ability) : ClusterSource(ability)) == card.Id;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => card.Name == Cluster && Matches(card) ? Saproling : null;

    private static bool MatchesCost(MagicMana.ManaCost cost, CardDefinition card) => cost.Value == 1
        && cost.Colors is [var color] && color == Color(card.Name);

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new(1, [Color(card.Name)]))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), card)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation)
        && (card.Name == Prowler || pool.RuntimeTokenDefinitionOf(Saproling.DefinitionId) is not null);
}
