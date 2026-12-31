// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AnimateDeadRecipe
{
    internal const string Name = "Animate Dead";
    internal const string AlphaPrinting = "animate-dead|limited-edition-alpha";
    private const string Cost = "{1}{B}";
    private const string Enchant = "Enchant creature card in a graveyard";
    private const string Stats = "Enchanted creature gets -1/-0.";

    /// <summary>
    /// One graveyard reanimation Aura of this family (CR 303.4k): its name, its stat line, whether the creature comes back
    /// tapped and keeps tapped, and its upkeep line. Animate Dead and Dance of the Dead share the Aura that changes what it
    /// enchants and the leave-the-battlefield sacrifice; the rest is the card's own.
    /// </summary>
    private sealed record Spec(string CardName, string StatsLine, int Power, int Toughness, bool Tapped, string? Upkeep);

    private static readonly Spec AnimateDeadSpec = new(Name, Stats, -1, 0, Tapped: false, Upkeep: null);

    internal const string DanceName = "Dance of the Dead";
    private static readonly Spec DanceSpec = new(DanceName,
        "Enchanted creature gets +1/+1 and doesn't untap during its controller's untap step.", 1, 1, Tapped: true,
        Upkeep: "At the beginning of the upkeep of enchanted creature's controller, that player may pay {1}{B}. If they do, untap that creature.");

    private sealed record Wording(string Entry, string Departure);
    private sealed record Printing(string Edition, string Slot, Wording Wording, Spec Card)
    {
        internal string Text { get; } = Enchant + "$" + Wording.Entry + " " + Wording.Departure + "$" + Card.StatsLine
            + (Card.Upkeep is { } upkeep ? "$" + upkeep : "");
    }
    private static readonly Wording Legacy = new(
        "When Animate Dead enters the battlefield, if it's on the battlefield, it loses \"enchant creature card in a graveyard\" and gains \"enchant creature put onto the battlefield with Animate Dead.\" Return enchanted creature card to the battlefield under your control and attach Animate Dead to it.",
        "When Animate Dead leaves the battlefield, that creature's controller sacrifices it.");
    private static readonly Wording Modern = new(
        "When this Aura enters, if it's on the battlefield, it loses \"enchant creature card in a graveyard\" and gains \"enchant creature put onto the battlefield with this Aura.\" Return enchanted creature card to the battlefield under your control and attach this Aura to it.",
        "When this Aura leaves the battlefield, that creature's controller sacrifices it.");
    private static readonly Wording DanceLegacy = new(
        "When Dance of the Dead enters the battlefield, if it's on the battlefield, it loses \"enchant creature card in a graveyard\" and gains \"enchant creature put onto the battlefield with Dance of the Dead.\" Return enchanted creature card to the battlefield tapped under your control and attach Dance of the Dead to it.",
        "When Dance of the Dead leaves the battlefield, that creature's controller sacrifices it.");
    private const string EntrySuffix = ":return_enchanted_card";
    private const string DepartureSuffix = ":sacrifice_returned_creature";
    private const string SpellSuffix = ":spell";
    private static readonly MagicMana.ManaCost Price = new(1, Array.AsReadOnly(new[] { MagicColors.Black }));
    private static readonly IReadOnlyDictionary<string, Printing> Printings =
        new Dictionary<string, Printing>(StringComparer.Ordinal)
        {
            [AlphaPrinting] = new("Limited Edition Alpha", "1", Legacy, AnimateDeadSpec),
            // Ice Age's row is read with Masters Edition II's words (Data/PrintingTextCorrections.txt; CR 108.1).
            ["dance-of-the-dead|ice-age"] = new("Ice Age", "6", DanceLegacy, DanceSpec),
            ["dance-of-the-dead|masters-edition-ii"] = new("Masters Edition II", "83", DanceLegacy, DanceSpec),
            ["animate-dead|limited-edition-beta"] = new("Limited Edition Beta", "1", Legacy, AnimateDeadSpec),
            ["animate-dead|unlimited-edition"] = new("Unlimited Edition", "1", Legacy, AnimateDeadSpec),
            ["animate-dead|revised-edition"] = new("Revised Edition", "1", Legacy, AnimateDeadSpec),
            ["animate-dead|fourth-edition"] = new("Fourth Edition", "2", Legacy, AnimateDeadSpec),
            ["animate-dead|fifth-edition"] = new("Fifth Edition", "2", Legacy, AnimateDeadSpec),
            ["animate-dead|masters-edition"] = new("Masters Edition", "57", Legacy, AnimateDeadSpec),
            ["animate-dead|premium-deck-series-graveborn"] = new("Premium Deck Series: Graveborn", "16", Legacy, AnimateDeadSpec),
            ["animate-dead|vintage-masters"] = new("Vintage Masters", "104", Legacy, AnimateDeadSpec),
            ["animate-dead|eternal-masters"] = new("Eternal Masters", "78", Legacy, AnimateDeadSpec),
            ["animate-dead|secrets-of-strixhaven-commander"] = new("Secrets of Strixhaven Commander", "207", Modern, AnimateDeadSpec),
            ["animate-dead|the-zeta-set"] = new("The Zeta Set", "34", Modern, AnimateDeadSpec),
            ["animate-dead|the-zeta-set#1"] = new("The Zeta Set", "155", Modern, AnimateDeadSpec),
            ["animate-dead|the-zeta-set#2"] = new("The Zeta Set", "276", Modern, AnimateDeadSpec),
        };

    internal static readonly TargetSpec GraveyardTarget = new("target creature card in a graveyard", IsGraveyardCreature);

    internal static bool IsGraveyardCreature(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false }
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature);

    private static bool MatchesPrinting(string name, string id, string? set, string? number) =>
        Printings.TryGetValue(id, out var expected) && name == expected.Card.CardName && set == expected.Edition && number == expected.Slot;

    internal static bool IsCandidate(CardDefinition card) =>
        Printings.Values.Any(printing => printing.Card.CardName == card.Name && printing.Edition == card.SetCode);

    /// <summary>Dance of the Dead: the returned creature enters tapped.</summary>
    internal static bool ReturnsTapped(CardDefinition aura) => Matches(aura) && Printings[aura.Id].Card.Tapped;

    /// <summary>"Enchanted creature ... doesn't untap during its controller's untap step." (Dance of the Dead), on a matched printing.</summary>
    internal static bool KeepsTapped(CardDefinition aura) => ReturnsTapped(aura);
    internal static bool IsPrinting(string? id) => id is not null && Printings.ContainsKey(id);

    internal static bool HandlesOracle(XmageCard card) => MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber);

    internal static bool HasPrintedProgram(XmageCard card) => HandlesOracle(card) && card.Rarity == "U" && card.ManaCost == Cost
        && card.Types is [MagicCardTypes.Enchantment, "Aura"] && card.OracleText == Printings[card.Id].Text
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card)
    {
        if (!HasPrintedProgram(card)) return new([], [card.OracleText], []);
        var printing = Printings[card.Id];
        var wording = printing.Wording;
        List<ICardAbility> abilities = [
            new TriggeredAbility(card.Id + EntrySuffix, printing.Card.CardName + " — Return creature", TriggerType.OnEnterBattlefield,
                [], [], [new ReturnInstruction()], wording.Entry),
            new TriggeredAbility(card.Id + DepartureSuffix, printing.Card.CardName + " — Sacrifice creature", TriggerType.OnLeavesBattlefield,
                [], [], [new SacrificeInstruction()], wording.Departure, needsOnBattlefield: false),
            new StaticAbility(card.Id + ":stats", printing.Card.CardName, Statics(printing.Card), printing.Card.StatsLine),
        ];
        // "At the beginning of the upkeep of enchanted creature's controller, that player may pay {1}{B}. If they do, untap
        // that creature.": the shared Aura upkeep trigger (AuraUpkeepTrigger), paid by that player.
        if (printing.Card.Upkeep is { } upkeep)
        {
            if (AuraUpkeepTrigger.Read(card, upkeep, 3) is not { } upkeepTrigger) return new([], [card.OracleText], []);
            abilities.Add(upkeepTrigger);
        }
        return new(abilities, [], []);
    }

    internal static bool Matches(CardDefinition card) => MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber)
        && card.Rarity == "U"
        && card.PrintedManaCost == Cost && card.ManaValue == 1 && card.ManaColors is ["Black" or "B"]
        && card.Types is [MagicCardTypes.Enchantment, "Aura"]
        && card.OracleText == Printings[card.Id].Text && card.RulesText == card.OracleText
        && card.Keywords.Count == 0 && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness");

    private static string? SourceFor(string? id, string suffix) => id is not null && id.EndsWith(suffix, StringComparison.Ordinal)
        && IsPrinting(id[..^suffix.Length]) ? id[..^suffix.Length] : null;

    internal static bool IsEntry(ICardAbility ability) => SourceFor(ability.Id, EntrySuffix) is not null;
    internal static bool IsDeparture(ICardAbility ability) => SourceFor(ability.Id, DepartureSuffix) is not null;
    internal static string? TriggerSource(ICardAbility ability) => SourceFor(ability.Id, EntrySuffix) ?? SourceFor(ability.Id, DepartureSuffix);
    internal static bool IsTrigger(ICardAbility ability) => TriggerSource(ability) is not null;
    internal static string? SpellSource(ICardAbility? ability) => SourceFor(ability?.Id, SpellSuffix);
    internal static string? DepartedReprintSource(ICardAbility ability) => TriggerSource(ability) is { } source
        && source != AlphaPrinting ? source : null;

    private static IEffect[] Statics(Spec card) => [new AuraStatBonus(card.Power, card.Toughness)];

    /// <summary>The printing's static stat bonus (Animate Dead -1/-0, Dance of the Dead +1/+1).</summary>
    internal static IEffect[] ReadStatic(CardDefinition card) => Statics(Printings.TryGetValue(card.Id, out var printing) ? printing.Card : AnimateDeadSpec);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) => Matches(card)
        && TriggerSource(ability) == card.Id
        && ability is { Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, Step.Length: 0 }
        && (IsEntry(ability) && ability is { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Effects: [ReturnInstruction] }
                && ability.Text == Printings[card.Id].Wording.Entry
            || IsDeparture(ability) && ability is { Trigger: TriggerType.OnLeavesBattlefield, NeedsOnBattlefield: false, Effects: [SacrificeInstruction] }
                && ability.Text == Printings[card.Id].Wording.Departure);

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + SpellSuffix, "Cast " + card.Name, [new MagicManaCost(Price)], [GraveyardTarget], [new AttachAuraEffect()], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetTriggeredAbilities(card).ToArray() is [var entry, var departure, .. var rest] && IsEntry(entry) && IsDeparture(departure)
        && Supports(card, entry) && Supports(card, departure)
        && (Printings[card.Id].Card.Upkeep is { } upkeep
            ? rest is [var upkeepTrigger] && upkeepTrigger.Text == upkeep && AuraUpkeepTrigger.Supports(card, upkeepTrigger)
            : rest.Length == 0)
        && MagicCardPool.StaticEffectsOf(card) is [AuraStatBonus bonus]
        && bonus.Power == Printings[card.Id].Card.Power && bonus.Toughness == Printings[card.Id].Card.Toughness
        && card.Costs is [MagicManaCost printed] && HasPrice(printed.Cost) && HasPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, GraveyardTarget)
        && pool.GetTargetSpecs(card) is [var current] && ReferenceEquals(current, GraveyardTarget)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cost], Targets: [var target], Effects: [AttachAuraEffect],
        } spell && ReferenceEquals(target, GraveyardTarget) && HasPrice(cost.Cost)
        && SpellSource(spell) == card.Id && spell.Text == card.OracleText;

    private static bool HasPrice(MagicMana.ManaCost price) => price.Value == 1 && price.Colors is [MagicColors.Black];

    // These two instructions need the Magic rules' zone-object identities, not just the physical card IDs.
    internal sealed class ReturnInstruction : IEffect
    {
        public string Id => "aura:return_enchanted_graveyard_card";
        public string Describe() => "return the enchanted creature card and attach this Aura to it";
    }

    internal sealed class SacrificeInstruction : IEffect
    {
        public string Id => "aura:sacrifice_returned_creature";
        public string Describe() => "the returned permanent's controller sacrifices it";
    }
}
