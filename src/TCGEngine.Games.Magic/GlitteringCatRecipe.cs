// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class DisableOwnDamagePreventionEffect : EffectComponent
{
    internal const string Kind = "magic:disable-intrinsic-damage-prevention";
    public override string Id => Kind;
    public override string Describe() => "This creature loses its own damage prevention until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source)
            return;
        if (!source.HasTurnBound(Kind))
            source.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
        context.Log($"{MagicCardNames.Name(context, source)} loses its own damage prevention until end of turn.");
    }
}

internal static class GlitteringCatRecipe
{
    private const string Lion = "Glittering Lion", Lynx = "Glittering Lynx", Set = "Prophecy";
    private const string Suffix = ":glittering-prevention-off";
    internal static bool Knows(string name) => name is Lion or Lynx;
    private static int Size(string name) => name == Lion ? 2 : 1;
    private static int Price(string name) => name == Lion ? 3 : 2;
    private static string Prevention(string subject) => $"Prevent all damage that would be dealt to {subject}.";
    private static string DisableText(string name, string subject) =>
        $"{{{Price(name)}}}: Until end of turn, {subject} loses \"{Prevention(subject)}\" Any player may activate this ability.";
    private static string Text(string name, string subject) => Prevention(subject) + "$" + DisableText(name, subject);

    private static bool Matches(string name, string id, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
        Knows(name) && set == Set && id == XmageCard.Slug(name) + "|prophecy"
        && number == (name == Lion ? "10" : "11") && mana == (name == Lion ? "{2}{W}" : "{W}")
        && types.SequenceEqual([MagicCardTypes.Creature, "Cat"]) && (text == Text(name, name) || text == Text(name, "this creature"));

    private static bool Matches(CardDefinition card) => Matches(card.Name, card.Id, card.SetCode, card.CollectorNumber,
        card.PrintedManaCost, card.Types, card.OracleText) && card.OracleText == card.RulesText
        && card.Stats.Power == Size(card.Name) && card.Stats.Toughness == Size(card.Name) && card.Stats.Extra.Count == 0
        && card.ManaValue == (card.Name == Lion ? 2 : 0) && card.ManaColors is ["White" or "W"] && card.Keywords.Count == 0;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Matches(card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
            || card.Power != Size(card.Name).ToString(CultureInfo.InvariantCulture) || card.Toughness != card.Power || card.Loyalty is not null)
            return new([], [card.OracleText], []);
        return new([new ActivatedAbility(card.Id + Suffix, "Turn off this creature's damage prevention",
            [new MagicManaCost(new(Price(card.Name), []))], [], [new DisableOwnDamagePreventionEffect()], ActivationField(card.OracleText))], [], []);
    }

    private static string ActivationField(string text) => text[(text.IndexOf('$') + 1)..];

    internal static string? ActivationSource(ICardAbility ability) => ability is ActivatedAbility
    {
        IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0,
        Costs: [MagicManaCost { Cost: { Value: 2 or 3, Colors.Count: 0 } }], Effects: [DisableOwnDamagePreventionEffect],
    } && ability.Id.EndsWith(Suffix, StringComparison.Ordinal) ? ability.Id[..^Suffix.Length] : null;

    internal static bool Supports(CardDefinition card, ICardAbility ability) => ActivationSource(ability) == card.Id && Matches(card)
        && ability.Costs is [MagicManaCost price] && price.Cost.Value == Price(card.Name) && ability.Text == ActivationField(card.OracleText);

    private static bool MatchesCost(MagicMana.ManaCost cost, CardDefinition card) => cost.Value == (card.Name == Lion ? 2 : 0)
        && cost.Colors is [MagicColors.White];

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(new(card.Name == Lion ? 2 : 0, [MagicColors.White]))], [], [], card.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card) && MatchesCost(pool.GetManaCost(card), card)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost cast] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText && MatchesCost(cast.Cost, card)
        && pool.GetAbilities(card) is [ActivatedAbility activation] && Supports(card, activation);
}
