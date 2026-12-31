// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class MongerDamageRecipe
{
    private const string Warmonger = "Warmonger", Squallmonger = "Squallmonger", Efreet = "Ifh-Biff Efreet";
    private const string Masques = "Mercadian Masques", Suffix = ":monger-damage";
    private static readonly MagicManaCost GenericActivation = new(new(2, []));
    private static readonly MagicManaCost GreenActivation = new(new(0, [MagicColors.Green]));

    internal static bool Knows(string name) => name is Warmonger or Squallmonger or Efreet;
    private static bool HitsFlying(string name) => name is Squallmonger or Efreet;
    private static int Generic(string name) => name == Efreet ? 2 : 3;
    private static string Subtype(string name) => name switch { Efreet => "Efreet", Squallmonger => "Monger", _ => "Minotaur Monger" };
    private static string CastText(string name) => name switch { Efreet => "{2}{G}{G}", Squallmonger => "{3}{G}", _ => "{3}{R}" };
    private static IReadOnlyList<MagicColors> CastColors(string name) => name switch
    {
        Efreet => [MagicColors.Green, MagicColors.Green], Squallmonger => [MagicColors.Green], _ => [MagicColors.Red],
    };
    private static string Text(string name) =>
        $"{(name == Efreet ? "{G}" : "{2}")}: {name} deals 1 damage to each creature {(HitsFlying(name) ? "with" : "without")} flying and each player. Any player may activate this ability.";
    private static string Oracle(string name) => (name == Efreet ? "Flying$" : "") + Text(name);

    private static bool Matches(string name, string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        (name, set, number) is (Warmonger, Masques, "225") or (Warmonger, "Media Inserts", "12")
            or (Squallmonger, Masques, "276") or (Squallmonger, "Commander 2011", "173")
            or (Efreet, "Arabian Nights", "34") or (Efreet, "Masters Edition", "123")
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && cost == CastText(name) && text == Oracle(name) && types.SequenceEqual([MagicCardTypes.Creature, Subtype(name)]);

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.RulesText == card.OracleText
        && card.Stats is { Power: 3, Toughness: 3, Extra.Count: 0 } && card.ManaValue == Generic(card.Name)
        && (card.Name == Efreet ? card.Keywords is [MagicKeywords.Flying] : card.Keywords.Count == 0)
        && (card.Name switch
        {
            Efreet => card.ManaColors is ["Green" or "G", "Green" or "G"],
            Squallmonger => card.ManaColors is ["Green" or "G"],
            _ => card.ManaColors is ["Red" or "R"],
        });

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power == "3" && card.Toughness == "3" && card.Loyalty is null
        ? new([new ActivatedAbility(card.Id + Suffix, "Deal 1 damage with " + card.Name,
            [card.Name == Efreet ? GreenActivation : GenericActivation], [], [new MongerDamageInstruction(HitsFlying(card.Name))],
            Text(card.Name))], [], card.Name == Efreet ? [MagicKeywords.Flying] : [])
        : new([], [card.OracleText], []);

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2, Colors.Count: 0 } or { Value: 0, Colors: [MagicColors.Green] } }], Effects: [MongerDamageInstruction],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Matches(card) && ActivationSource(ability) == card.Id
        && ability.Effects is [MongerDamageInstruction damage] && damage.HitsFlying == HitsFlying(card.Name) && ability.Text == Text(card.Name)
        && ability.Costs[0] is MagicManaCost activation && (card.Name == Efreet ? activation.Cost.Value == 0 : activation.Cost.Value == 2);

    private static bool MatchesCost(MagicMana.ManaCost cost, CardDefinition card) => cost.Value == Generic(card.Name)
        && cost.Colors.SequenceEqual(CastColors(card.Name));

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(new(Generic(card.Name), CastColors(card.Name)))], [], [], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), card)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}

// The Magic resolver applies this in one non-targeted damage batch.
internal sealed record MongerDamageInstruction(bool HitsFlying) : IEffect
{
    public string Id => HitsFlying ? "damage:1:each-flying-creature-and-player" : "damage:1:each-ground-creature-and-player";
    public string Describe() => $"deal 1 damage to each creature {(HitsFlying ? "with" : "without")} flying and each player";
}
