// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Bounded Flash enchantments with a printed entry trigger and separate sacrifice scry.</summary>
internal static class OmenEnchantmentRecipe
{
    private const string Sea = "Omen of the Sea", Sun = "Omen of the Sun", Hunt = "Omen of the Hunt";
    internal const string Forge = "Omen of the Forge";
    private const string EntrySuffix = ":event0", ActivationSuffix = ":sacrifice-scry";
    private const string SunEntry = "When Omen of the Sun enters the battlefield, create two 1/1 white Human Soldier creature tokens and you gain 2 life.";
    private const string HuntEntry = "When Omen of the Hunt enters the battlefield, you may search your library for a basic land card, put it onto the battlefield tapped, then shuffle";
    private static readonly TokenDefinitionSpec Soldier = TokenDefinitionReader.Read("create a 1/1 white Human Soldier creature token.")!;
    private static readonly DamageTargetSpec AnyTarget = new();

    private sealed record Printing(string Name, string Set, string Number, string Entry)
    {
        internal string Id => XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);
        internal int Generic => Name is Sea or Forge ? 1 : 2;
        private (MagicColors Color, string Symbol) Mana => Name switch
        {
            Sea => (MagicColors.Blue, "{U}"), Sun => (MagicColors.White, "{W}"), Hunt => (MagicColors.Green, "{G}"),
            Forge => (MagicColors.Red, "{R}"),
            _ => throw new InvalidOperationException("Unknown Omen program."),
        };
        internal MagicColors Color => Mana.Color;
        private string Symbol => Mana.Symbol;
        internal string CastCost => $"{{{Generic}}}{Symbol}";
        internal string Activation => $"{{2}}{Symbol}, Sacrifice {Name}: Scry 2.";
        internal string Text => "Flash$" + Entry + "$" + Activation;
        internal bool Matches(string name, string set, string number, string? mana, IReadOnlyList<string> types, string text) =>
            name == Name && Set == set && Number == number && mana == CastCost && types is [MagicCardTypes.Enchantment] && text == Text;
        internal IEffect[] EntryEffects() => Name switch
        {
            Sea => [new EntryScryEffect(2), new DrawCardsEffect(1)],
            Sun => [new BattlefieldTokenGroupEffect(Soldier.DefinitionId, 2), new ChangeLifeEffect(2)],
            Hunt => [new EntryLibrarySearchEffect("basic land", optionalSearch: true, toBattlefield: true, tapOnArrival: true)],
            Forge => [new DamageTargetEffect(2)],
            _ => throw new InvalidOperationException("Unknown Omen program."),
        };
        internal bool MatchesEffects(IReadOnlyList<IEffect> effects) => Name switch
        {
            Sea => effects is [EntryScryEffect { Count: 2, ForActivation: false }, DrawCardsEffect { Count: 1, Who: null }],
            Sun => effects is [BattlefieldTokenGroupEffect { Count: 2, Tapped: false } group, ChangeLifeEffect { Amount: 2, Who: null }]
                && group.TokenDefinitionId == Soldier.DefinitionId,
            Hunt => effects is [EntryLibrarySearchEffect { Subject: "basic land", OptionalSearch: true, ToBattlefield: true, TapOnArrival: true,
                ForSpell: false, ForActivation: false, MaximumCards: 1, SplitToHand: false, RevealSelected: true, ToLibraryTop: false, ExileTargetController: false }],
            Forge => effects is [DamageTargetEffect { Amount: StaticValue { Value: 2 }, Preventable: true, SourceName: "{this}",
                UnpreventableAtX: null, BoundSourceColors: null }],
            _ => false,
        };
    }

    private static readonly IReadOnlyDictionary<string, Printing> Printings = new Printing[]
    {
        new(Sea, "Theros Beyond Death", "58", "When Omen of the Sea enters the battlefield, scry 2, then draw a card."),
        new(Sea, "Foundations Jumpstart", "336", "When Omen of the Sea enters, scry 2, then draw a card."),
        new(Sun, "Theros Beyond Death", "30", SunEntry),
        new(Sun, "Commander Masters", "831", SunEntry),
        new(Hunt, "Theros Beyond Death", "192", HuntEntry + " your library."),
        new(Hunt, "Commander Masters", "906", HuntEntry + "."),
        new(Forge, "Theros Beyond Death", "145", "When Omen of the Forge enters the battlefield, it deals 2 damage to any target."),
    }.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    internal static bool Knows(string name) => name is Sea or Sun or Hunt or Forge;

    private static Printing? Match(CardDefinition card) => Printings.TryGetValue(card.Id, out var printing)
        && card.OracleText == card.RulesText && card.Keywords.Count == 1 && card.Keywords.Contains(MagicKeywords.Flash)
        && card.ManaValue == printing.Generic && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && printing.Matches(card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText) ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!Printings.TryGetValue(card.Id, out var printing) || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !printing.Matches(card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText))
            return new([], [card.OracleText], []);
        var label = printing.Name switch
        {
            Sea => "Scry 2, then draw a card", Sun => "Create two Human Soldiers and gain 2 life", Hunt => "You may search for a basic land",
            Forge => "Deal 2 damage to any target",
            _ => throw new InvalidOperationException("Unknown Omen program."),
        };
        var entry = new TriggeredAbility(card.Id + EntrySuffix, label, TriggerType.OnEnterBattlefield, [],
            printing.Name == Forge ? [AnyTarget] : [], printing.EntryEffects(), printing.Entry);
        var activation = new ActivatedAbility(card.Id + ActivationSuffix, "Scry 2",
            [new MagicManaCost(new(2, [printing.Color])), new SacrificeCost(1)], [], [new EntryScryEffect(2, forActivation: true)], printing.Activation);
        return new([entry, activation], [], [MagicKeywords.Flash]);
    }

    private static Printing? MatchEntry(ICardAbility? ability) => ability is TriggeredAbility
        { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Conditions.Count: 0 }
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^EntrySuffix.Length], out var printing) && ability.Text == printing.Entry
        && (printing.Name == Forge ? ability.Targets is [DamageTargetSpec { CreaturesOnly: false, PlaneswalkersOnly: false }] : ability.Targets.Count == 0)
        && printing.MatchesEffects(ability.Effects) ? printing : null;

    internal static string? EntrySource(ICardAbility? ability) => MatchEntry(ability)?.Id;
    internal static string? DrawEntrySource(ICardAbility? ability) => MatchEntry(ability) is { Name: Sea } printing ? printing.Id : null;
    internal static string? SearchEntrySource(ICardAbility? ability) => MatchEntry(ability) is { Name: Hunt } printing ? printing.Id : null;
    internal static string? DamageEntrySource(ICardAbility? ability) => MatchEntry(ability) is { Name: Forge } printing ? printing.Id : null;
    internal static TokenDefinitionSpec? TokenOf(CardDefinition card) => Match(card) is { Name: Sun } ? Soldier : null;

    internal static string? ActivationSource(ICardAbility? ability) => ability is ActivatedAbility
        { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0,
            Costs: [MagicManaCost { Cost: { Value: 2, Colors: [var color] } }, SacrificeCost { Count: 1 }],
            Effects: [EntryScryEffect { Count: 2, ForActivation: true }] }
        && ability.Id.EndsWith(ActivationSuffix, StringComparison.Ordinal)
        && Printings.TryGetValue(ability.Id[..^ActivationSuffix.Length], out var printing)
        && ability.Text == printing.Activation && color == printing.Color ? printing.Id : null;

    internal static bool SupportsEntry(CardDefinition card, ICardAbility ability) => EntrySource(ability) == card.Id && Match(card) is not null;
    internal static bool SupportsDrawEntry(CardDefinition card, ICardAbility ability) => DrawEntrySource(ability) == card.Id && Match(card) is not null;
    internal static bool SupportsSearchEntry(CardDefinition card, ICardAbility ability) => SearchEntrySource(ability) == card.Id && Match(card) is not null;
    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) => ActivationSource(ability) == card.Id && Match(card) is not null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } printing
        && pool.GetManaCost(card) is { Value: var generic, Colors: [var color] } && generic == printing.Generic && color == printing.Color
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility activation]
        && SupportsEntry(card, entry) && SupportsActivation(card, activation);
}
