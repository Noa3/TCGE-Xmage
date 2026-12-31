// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The complete Skyshroud Lookout program, rather than a general Oracle-text parser for Seek.</summary>
internal static class EntrySeekRecipe
{
    private const string Name = "Skyshroud Lookout";
    private const string Set = "Jumpstart: Historic Horizons";
    private const string Number = "30";
    private const string Cost = "{1}{G}";
    private const string Clause = "When Skyshroud Lookout enters the battlefield, seek an Elf card.";
    private const string Text = "Reach$" + Clause;
    internal const string TriggerSuffix = ":entry_seek_elf";
    internal static readonly string Printing = XmageCard.Slug(Name) + "|" + XmageCard.Slug(Set);

    internal static bool Knows(string name) => name == Name;

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        card.Power == "1" && card.Toughness == "1" && card.Loyalty is null
        && Matches(card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        ? new([new TriggeredAbility(card.Id + TriggerSuffix, "Seek an Elf card", TriggerType.OnEnterBattlefield,
            [], [], [new SeekSubtypeEffect("Elf")], Clause)], [], [MagicKeywords.Reach])
        : new([], [card.OracleText], []);

    private static bool Matches(string id, string set, string number, string? cost, IReadOnlyList<string> types, string text) =>
        id == Printing && set == Set && number == Number && cost == Cost && text == Text
        && types.SequenceEqual([MagicCardTypes.Creature, "Elf Archer"]);

    internal static bool IsTrigger(ICardAbility ability) => ability.Id == Printing + TriggerSuffix
        && ability is TriggeredAbility
        { Name: "Seek an Elf card", Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "",
            Costs.Count: 0, Conditions.Count: 0, Targets.Count: 0, Effects: [SeekSubtypeEffect { Subtype: "Elf" }] }
        && ability.Text == Clause;

    internal static bool Supports(CardDefinition definition, ICardAbility ability) => Knows(definition.Name)
        && Matches(definition.Id, definition.SetCode, definition.CollectorNumber, definition.PrintedManaCost,
            definition.Types, definition.OracleText)
        && definition.OracleText == definition.RulesText && definition.Keywords is [MagicKeywords.Reach]
        && definition.Stats is { Power: 1, Toughness: 1, Extra.Count: 0 } && IsTrigger(ability);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        pool.GetManaCost(definition) is { Value: 1, Colors: [MagicColors.Green] }
        && pool.CostsEntryOf(definition.Id) is [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Green] } }]
        && pool.GetTargetSpecs(definition).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [TriggeredAbility trigger] && Supports(definition, trigger);
}

/// <summary>Take one random card of the given subtype without drawing, revealing or shuffling.</summary>
internal sealed class SeekSubtypeEffect(string subtype) : EffectComponent
{
    public string Subtype { get; } = subtype;
    public override string Id => $"seek-subtype:{Subtype}";
    public override string Describe() => $"seek a card with subtype {Subtype}";

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        var matches = library.Order.Where(id => CountSubtypePermanents.HasSubtype(ctx.State.Cards.GetDefinition(id), Subtype)).ToArray();
        if (matches.Length == 0) return;
        var chosen = matches[ctx.Runtime.Rng.NextUnbiasedInt(matches.Length)];
        ctx.Runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
    }
}

/// <summary>"Seek a nonland permanent card with mana value N or less" (Sune's Intervention): one random
/// matching card from the library into the hand, without drawing, revealing or shuffling.</summary>
internal sealed class SeekNonlandManaValueEffect(int maxManaValue) : EffectComponent
{
    public override string Id => $"seek-nonland-manavalue:{maxManaValue}";
    public override string Describe() => $"seek a nonland permanent card with mana value {maxManaValue} or less";

    public override void Resolve(EffectContext ctx)
    {
        var library = ctx.State.Zone(ZoneId.Of(ZoneKind.Library, ctx.Controller));
        // Printed mana value, not the battlefield value: the candidates sit in the library.
        var matches = library.Order.Where(id =>
        {
            var definition = ctx.State.Cards.GetDefinition(id);
            return MagicCardTypes.IsPermanent(definition.Types) && !definition.HasType(MagicCardTypes.Land)
                && MagicPermanentManaValue.OfDefinition(definition) <= maxManaValue;
        }).ToArray();
        if (matches.Length == 0) return;
        var chosen = matches[ctx.Runtime.Rng.NextUnbiasedInt(matches.Length)];
        ctx.Runtime.MoveCard(chosen, ZoneId.Of(ZoneKind.Hand, ctx.Controller));
    }
}
