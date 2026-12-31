// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature Auras whose continuous stat modifier counts current permanents.</summary>
internal static class CountedAuraRecipe
{
    internal enum Basis { Lands, ControlledEnchantments, ControlledArtifactsOrEnchantments, OtherEnchantments, AttachedAuras, ControlledCreatureAuras, HalfForests }

    internal const string Reverie = "Sage's Reverie";
    private const string ReverieTriggerSuffix = ":creature-aura-draw";
    private const string CreatureAuraClause = "Aura you control that's attached to a creature.";

    internal sealed record Modifier(Basis CountBasis, int Power, int Toughness, string? Keyword = null, string? LandType = null)
    {
        internal string Text { get; } = CountBasis == Basis.HalfForests
            ? "Enchanted creature gets +X/+Y, where X is half the number of Forests you control, rounded down, and Y is half the number of Forests you control, rounded up."
            : $"Enchanted creature gets {Signed(Power)}/{Signed(Toughness)} for each " + (CountBasis switch
            {
                Basis.Lands => (LandType ?? "land") + " you control",
                Basis.ControlledEnchantments => "enchantment you control",
                Basis.ControlledArtifactsOrEnchantments => "artifact and/or enchantment you control",
                Basis.OtherEnchantments => "other enchantment on the battlefield",
                Basis.AttachedAuras => "Aura attached to it",
                Basis.ControlledCreatureAuras => CreatureAuraClause[..^1],
                _ => throw new ArgumentOutOfRangeException(nameof(CountBasis)),
            }) + (Keyword is null ? "." : " and has " + Keyword + ".");

        private static string Signed(int amount) => amount.ToString("+0;-0;+0", CultureInfo.InvariantCulture);

        internal decimal Amount(MatchState state, CardInstance aura, CardInstanceId host, bool toughness)
        {
            var coefficient = toughness ? Toughness : Power;
            if (coefficient == 0) return 0;
            var count = Count(state, aura, host);
            if (CountBasis == Basis.HalfForests)
                count = toughness ? count - count / 2 : count / 2;
            return (decimal)coefficient * count;
        }

        private int Count(MatchState state, CardInstance aura, CardInstanceId host) => CountBasis switch
        {
            // CR 109.5: "you" follows the Aura, not the creature it enchants.
            Basis.Lands => MagicRules.CountCurrentLands(state, aura.Controller, LandType),
            Basis.HalfForests => MagicRules.CountCurrentLands(state, aura.Controller, MagicBasicLands.Forest),
            Basis.ControlledEnchantments => state.Battlefields.Count(card => card.Controller == aura.Controller && IsEnchantment(state, card)),
            // An artifact enchantment is one permanent, not two matches.
            Basis.ControlledArtifactsOrEnchantments => state.Battlefields.Count(card => card.Controller == aura.Controller
                && (IsEnchantment(state, card) || MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact))),
            Basis.OtherEnchantments => state.Battlefields.Count(card => card.Id != aura.Id && IsEnchantment(state, card)),
            Basis.AttachedAuras => state.Battlefields.Count(card => card.Id != host && card.AttachedTo == host
                && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(state, card.Id))),
            Basis.ControlledCreatureAuras => CountControlledCreatureAuras.Read(state, aura.Controller),
            _ => throw new InvalidOperationException("Unknown Aura count basis."),
        };

        private static bool IsEnchantment(MatchState state, CardInstance card) =>
            MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Enchantment);
    }

    private sealed record Program(Modifier Bonus, int Generic, MagicColors Color, int Colored,
        HashSet<(string Set, string Number)> Printings, bool ReadOracleOnlyForListedPrintings = false, string? Rarity = null)
    {
        internal MagicMana.ManaCost Price { get; } = new(Generic, Array.AsReadOnly(Enumerable.Repeat(Color, Colored).ToArray()));
    }

    private const string Enchant = "Enchant creature";
    // XmageCardText strips renderer markup before handing the Oracle text to the recipe.
    private const string Reminder = " (Target a creature as you cast this. This card enters the battlefield attached to that creature.)";
    private static readonly TargetSpec Target = MagicTargets.Creature;
    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        ["Quag Sickness"] = new(new(Basis.Lands, -1, -1, LandType: MagicBasicLands.Swamp), 2, MagicColors.Black, 1,
            [("Magic 2011", "111"), ("Magic 2014", "110")]),
        ["Blanchwood Armor"] = new(new(Basis.Lands, 1, 1, LandType: MagicBasicLands.Forest), 2, MagicColors.Green, 1,
            [("Eighth Edition", "234"), ("Ninth Edition", "232"), ("Seventh Edition", "232"), ("Tenth Edition", "253"),
             ("Urza's Saga", "237"), ("Core Set 2019", "169"), ("The Brothers' War", "171"), ("Foundations", "213")]),
        // These are bundled XMage slots, not the physical collector numbers.
        ["Aspect of Wolf"] = new(new(Basis.HalfForests, 1, 1), 1, MagicColors.Green, 1,
            [("Limited Edition Alpha", "93"), ("Limited Edition Beta", "93"), ("Unlimited Edition", "93"),
             ("Revised Edition", "93"), ("Fourth Edition", "117"), ("Fifth Edition", "140")],
            ReadOracleOnlyForListedPrintings: true, Rarity: "R"),
        ["Granite Grip"] = new(new(Basis.Lands, 1, 0, LandType: MagicBasicLands.Mountain), 2, MagicColors.Red, 1,
            [("Seventh Edition", "195"), ("Urza's Legacy", "81")]),
        ["Armored Ascension"] = new(new(Basis.Lands, 1, 1, MagicKeywords.Flying, MagicBasicLands.Plains), 3, MagicColors.White, 1,
            [("Magic 2010", "3"), ("Magic 2011", "5"), ("Shadowmoor", "2")]),
        ["Claws of Valakut"] = new(new(Basis.Lands, 1, 0, MagicKeywords.FirstStrike, MagicBasicLands.Mountain), 1, MagicColors.Red, 2,
            [("Duel Decks: Knights vs. Dragons", "72"), ("Worldwake", "75")]),
        ["Crystalline Armor"] = new(new(Basis.Lands, 1, 1, MagicKeywords.Trample), 3, MagicColors.Green, 1,
            [("Avatar: The Last Airbender Eternal", "137"), ("Avatar: The Last Airbender Eternal", "204")]),
        ["All That Glitters"] = new(new(Basis.ControlledArtifactsOrEnchantments, 1, 1), 1, MagicColors.White, 1,
            [("Throne of Eldraine", "2"), ("Commander Masters", "9"), ("Fallout", "155"), ("The Zeta Set", "1"),
             ("The Zeta Set", "122"), ("The Zeta Set", "243")]),
        ["Ethereal Armor"] = new(new(Basis.ControlledEnchantments, 1, 1, MagicKeywords.FirstStrike), 0, MagicColors.White, 1,
            [("Return to Ravnica", "9"), ("Wilds of Eldraine Commander", "67"), ("Duskmourn: House of Horror", "7")]),
        ["Ancestral Mask"] = new(new(Basis.OtherEnchantments, 2, 2), 2, MagicColors.Green, 1,
            [("Mercadian Masques", "229"), ("Eternal Masters", "157"), ("Wilds of Eldraine Commander", "119")]),
        ["Auramancer's Guise"] = new(new(Basis.AttachedAuras, 2, 2, MagicKeywords.Vigilance), 2, MagicColors.Blue, 2,
            [("Planar Chaos", "34")]),
        [Reverie] = new(new(Basis.ControlledCreatureAuras, 1, 1), 3, MagicColors.White, 1,
            [("Fate Reforged", "23"), ("Commander 2018", "72"), ("Jumpstart 2022", "58"),
             ("Wilds of Eldraine Commander", "73"), ("Secrets of Strixhaven Commander", "165")]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    internal static bool HandlesOracle(XmageCard card) => Programs.TryGetValue(card.Name, out var program)
        && (!program.ReadOracleOnlyForListedPrintings || program.Printings.Contains((card.SetName, card.CollectorNumber)));

    private static bool Matches(Program program, string name, string id, string set, string number, string? rarity,
        IReadOnlyList<string> types, string? cost, string text) => program.Printings.Contains((set, number))
        && (program.Rarity is null || rarity == program.Rarity)
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
            + ((name, set, number) switch
            {
                ("Crystalline Armor", "Avatar: The Last Airbender Eternal", "204")
                    or ("All That Glitters", "The Zeta Set", "122") => "#1",
                ("All That Glitters", "The Zeta Set", "243") => "#2",
                _ => "",
            })
        && types is [MagicCardTypes.Enchantment, "Aura"] && cost == program.Price.Describe()
        && (name == Reverie
            ? text == Enchant + "$" + ReverieTriggerText(set) + "$" + program.Bonus.Text
            : text == Enchant + "$" + program.Bonus.Text
                || name == "Blanchwood Armor" && text == Enchant + Reminder + "$" + program.Bonus.Text);

    private static string ReverieTriggerText(string set) => (set == "Secrets of Strixhaven Commander"
        ? "When this Aura enters," : "When Sage's Reverie enters the battlefield,") + " draw a card for each " + CreatureAuraClause;

    internal static string? ReverieTriggerSource(ICardAbility? ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "", Conditions.Count: 0,
        Costs.Count: 0, Targets.Count: 0, Effects: [DrawCardsEffect { Who: null, Value: CountControlledCreatureAuras }],
    } trigger && trigger.Id.EndsWith(ReverieTriggerSuffix, StringComparison.Ordinal)
        ? trigger.Id[..^ReverieTriggerSuffix.Length] : null;

    internal static bool SupportsReverieTrigger(CardDefinition card, ICardAbility? trigger) => card.Name == Reverie
        && Match(card) is not null && ReverieTriggerSource(trigger) == card.Id && trigger!.Text == ReverieTriggerText(card.SetCode);

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => Programs.TryGetValue(card.Name, out var program)
        && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness) && card.Loyalty is null
        && Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.Rarity, card.Types, card.ManaCost, card.OracleText)
            ? new(card.Name == Reverie ? [new TriggeredAbility(card.Id + ReverieTriggerSuffix, Reverie, TriggerType.OnEnterBattlefield,
                [], [], [new DrawCardsEffect(new CountControlledCreatureAuras())], ReverieTriggerText(card.SetName))] : [], [], [])
            : new([], [card.OracleText], []);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.RulesText == card.OracleText && card.ManaValue == program.Generic && card.Keywords.Count == 0
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && card.ManaColors.Count == program.Colored && card.ManaColors.All(color =>
            color == program.Color.ToString() || color == program.Color.Letter().ToString())
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.Rarity, card.Types, card.PrintedManaCost, card.OracleText)
            ? program : null;

    internal static Modifier? ReadModifier(CardDefinition card) => Match(card)?.Bonus;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(program.Price)], [Target], [new AttachAuraEffect()], card.OracleText) : null;

    private static bool MatchesPrice(MagicMana.ManaCost price, Program program) => price.Value == program.Generic
        && price.Colors.Count == program.Colored && price.Colors.All(color => color == program.Color);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && MatchesPrice(pool.GetManaCost(card), program)
        && (card.Name == Reverie
            ? pool.GetAbilities(card) is [var trigger] && SupportsReverieTrigger(card, trigger)
                && (card.Abilities.Count == 0 || card.Abilities is [var projected] && SupportsReverieTrigger(card, projected))
            : card.Abilities.Count == 0 && pool.GetAbilities(card).Count == 0)
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, Target)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility
        {
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0,
            Costs: [MagicManaCost cost], Targets: [var spellTarget], Effects: [AttachAuraEffect],
        } spell && ReferenceEquals(spellTarget, Target) && spell.Id == card.Id + ":spell"
        && spell.Text == card.OracleText && MatchesPrice(cost.Cost, program);
}

internal sealed record CountControlledCreatureAuras : IDynamicValue
{
    internal static int Read(MatchState state, PlayerId controller) => state.Battlefields.Count(aura => aura.Controller == controller
        && aura.AttachedTo is { } host && host != aura.Id && state.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
        && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(state, aura.Id))
        && MagicRules.HasCurrentType(state, host, MagicCardTypes.Creature));

    public int Amount(MatchState state, AbilityResolution resolution) => Read(state, resolution.Controller);
    public string Describe() => "the number of Auras you control attached to creatures";
}
