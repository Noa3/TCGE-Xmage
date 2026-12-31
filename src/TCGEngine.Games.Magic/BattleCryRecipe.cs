// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete creature programs with battle cry and explicitly supported companion abilities.</summary>
internal static class BattleCryRecipe
{
    private const string Suffix = ":battle-cry";
    private const string RosariusSuffix = ":rosarius";
    private const string TapSuffix = ":attack-tap";
    internal const string Veteran = "Rhox Veteran";
    private const string TapSubject = "creature an opponent controls";
    private const string EntryTokenSuffix = ":battle-cry-entry-token";
    private const string DeathTokenSuffix = ":battle-cry-death-token";
    private const string Text = "Battle cry (Whenever this creature attacks, each other attacking creature gets +1/+0 until end of turn.)";
    private const string BatText = "create a 1/1 black Bat creature token with flying.";
    private sealed record Printing(string Set, string Number, bool ReplacementTypeSeparator = false);
    private sealed record EntryDeathTokens(string Text, TokenDefinitionSpec Token);
    private sealed record Program(string Subtypes, string Cost, int Generic, MagicColors[] Colors,
        int Power, int Toughness, Printing[] Printings, EntryDeathTokens? Tokens = null, string? RosariusText = null,
        string? FlyingOrReachRestriction = null, string? TapOnAttackText = null)
    {
        internal string OracleText => (Tokens?.Text ?? RosariusText ?? TapOnAttackText) is { } companion ? "Battle cry$" + companion
            : FlyingOrReachRestriction is { } restriction ? Text + "$" + restriction : Text;
    }

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Accorder Paladin"] = new("Human Knight", "{1}{W}", 1, [MagicColors.White], 3, 1, [new("Mirrodin Besieged", "1")]),
        ["Goblin Wardriver"] = new("Goblin Warrior", "{R}{R}", 0, [MagicColors.Red, MagicColors.Red], 2, 2,
            [new("Mirrodin Besieged", "64"), new("Duel Decks: Merfolk vs. Goblins", "50")]),
        ["Loxodon Partisan"] = new("Elephant Soldier", "{4}{W}", 4, [MagicColors.White], 3, 4,
            [new("Mirrodin Besieged", "12"), new("Duel Decks: Elspeth vs. Kiora", "17")]),
        ["Sanguine Evangelist"] = new("Vampire Cleric", "{2}{W}", 2, [MagicColors.White], 2, 1,
            [new("The Lost Caverns of Ixalan", "34")],
            new("When Sanguine Evangelist enters the battlefield or dies, " + BatText,
                TokenDefinitionReader.Read(BatText) ?? throw new InvalidOperationException("The Evangelist Bat token is unreadable."))),
        ["Primaris Chaplain"] = new("Astartes Cleric", "{2}{W}{B}", 2, [MagicColors.White, MagicColors.Black], 3, 3,
            [new("Warhammer 40,000 Commander", "137")],
            RosariusText: "Rosarius -- Whenever Primaris Chaplain attacks, it gains indestructible until end of turn."),
        ["Signal Pest"] = new("Pest", "{1}", 1, [], 0, 1,
            [new("Mirrodin Besieged", "131"), new("WPN Gateway", "66", ReplacementTypeSeparator: true)],
            FlyingOrReachRestriction: "Signal Pest can't be blocked except by creatures with flying or reach."),
        [Veteran] = new("Rhino Soldier", "{3}{W}", 3, [MagicColors.White], 2, 4,
            [new("Modern Horizons", "24")], TapOnAttackText: "Whenever Rhox Veteran attacks, tap target " + TapSubject + "."),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool HasEntryDeathToken(string name) => Programs.TryGetValue(name, out var program) && program.Tokens is not null;

    private static bool Matches(Program program, string name, string id, string set, string number,
        string? cost, string text, IReadOnlyList<string> types) => cost == program.Cost
        && text == program.OracleText
        && id == XmageCard.Slug(name) + "|" + XmageCard.Slug(set)
        && program.Printings.Any(printing => printing.Set == set && printing.Number == number
            && types.SequenceEqual(program.FlyingOrReachRestriction is null ? [MagicCardTypes.Creature, program.Subtypes]
                // Only the pinned promo row contains a literal replacement character instead of a type separator.
                : printing.ReplacementTypeSeparator ? [MagicCardTypes.Artifact, MagicCardTypes.Creature, "\uFFFD", program.Subtypes]
                : [MagicCardTypes.Artifact, MagicCardTypes.Creature, program.Subtypes]));

    internal static OracleInterpreter.Result Read(XmageCard card) =>
        Programs.TryGetValue(card.Name, out var program) && card.Loyalty is null
        && card.Power == program.Power.ToString(CultureInfo.InvariantCulture)
        && card.Toughness == program.Toughness.ToString(CultureInfo.InvariantCulture)
        && Matches(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText, card.Types)
        ? new(program switch
        {
            { Tokens: { } tokens } => [CreateTrigger(card), CreateTokenTrigger(card, tokens, death: false), CreateTokenTrigger(card, tokens, death: true)],
            { RosariusText: { } rosarius } => [CreateTrigger(card), new TriggeredAbility(card.Id + RosariusSuffix,
                card.Name + " — Rosarius", TriggerType.OnAttacks, [], [], [new RosariusEffect()], rosarius, [new SelfDeclaredAttackCondition()])],
            { TapOnAttackText: { } tap } => [CreateTrigger(card), new TriggeredAbility(card.Id + TapSuffix,
                card.Name + " — tap a creature", TriggerType.OnAttacks, [], [new EntryPermanentTargetSpec(TapSubject)],
                [new TapTargetEffect()], tap, [new SelfDeclaredAttackCondition()])],
            _ => [CreateTrigger(card)],
        }, [], [MagicKeywords.BattleCry])
        : new([], [card.OracleText], []);

    internal static TriggeredAbility CreateTrigger(XmageCard card) =>
        new(card.Id + Suffix, card.Name + " — battle cry", TriggerType.OnAttacks,
            [], [], [new BattleCryEffect()], card.OracleText, [new SelfDeclaredAttackCondition()]);

    private static TriggeredAbility CreateTokenTrigger(XmageCard card, EntryDeathTokens tokens, bool death) =>
        new(card.Id + (death ? DeathTokenSuffix : EntryTokenSuffix), card.Name + (death ? " — death" : " — entry"),
            death ? TriggerType.OnDestroyed : TriggerType.OnEnterBattlefield, [], [],
            [new CreateTokenEffect(tokens.Token.DefinitionId)], tokens.Text, death ? [new DiesAsItselfCondition()] : []);

    private static bool Matches(CardDefinition card, out Program program) => Programs.TryGetValue(card.Name, out program!)
        && card.OracleText == card.RulesText && card.Keywords is [MagicKeywords.BattleCry] && card.Stats.Extra.Count == 0
        && card.Stats.Power == program.Power && card.Stats.Toughness == program.Toughness && card.ManaValue == program.Generic
        && Matches(program, card.Name, card.Id, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText, card.Types);

    internal static bool RequiresFlyingOrReachBlocker(CardDefinition card) =>
        Matches(card, out var program) && program.FlyingOrReachRestriction is not null;

    private static bool IsSelfAttackTrigger(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, NeedsOnBattlefield: true, Step: "", Costs.Count: 0,
            Conditions: [SelfDeclaredAttackCondition] };

    private static bool SupportsBattleCry(CardDefinition card, TriggeredAbility ability) =>
        IsSelfAttackTrigger(ability) && ability.Targets.Count == 0 && ability.Effects is [BattleCryEffect { ExcludeOriginal: true }]
        && ability.Id == card.Id + Suffix && ability.Text == card.OracleText
        && (Matches(card, out _) || SpellCastGrowthRecipe.HasBattleCryCompanion(card));

    private static bool SupportsRosarius(CardDefinition card, TriggeredAbility ability) =>
        IsSelfAttackTrigger(ability) && ability.Targets.Count == 0 && ability.Effects is [RosariusEffect] && ability.Id == card.Id + RosariusSuffix
        && Matches(card, out var program) && program.RosariusText is { } text && ability.Text == text;

    private static bool SupportsTap(CardDefinition card, TriggeredAbility ability) =>
        IsSelfAttackTrigger(ability) && ability.Targets is [EntryPermanentTargetSpec { Subject: TapSubject }]
        && ability.Effects is [TapTargetEffect] && ability.Id == card.Id + TapSuffix
        && Matches(card, out var program) && program.TapOnAttackText is { } text && ability.Text == text;

    internal static bool IsAttackTap(ICardAbility ability) => ability is TriggeredAbility { Trigger: TriggerType.OnAttacks }
        && ability.Id.EndsWith(TapSuffix, StringComparison.Ordinal);

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) =>
        SupportsBattleCry(card, ability) || SupportsRosarius(card, ability) || SupportsTap(card, ability);

    internal static string? TriggerSource(ICardAbility ability) => ability is TriggeredAbility { Trigger: TriggerType.OnAttacks } ? ability.Id switch
    {
        var id when id.EndsWith(Suffix, StringComparison.Ordinal) => id[..^Suffix.Length],
        var id when id.EndsWith(RosariusSuffix, StringComparison.Ordinal) => id[..^RosariusSuffix.Length],
        var id when id.EndsWith(TapSuffix, StringComparison.Ordinal) => id[..^TapSuffix.Length],
        _ => null,
    } : null;

    private static string? TokenTriggerSuffix(ICardAbility? ability) => ability switch
    {
        TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield } entry when entry.Id.EndsWith(EntryTokenSuffix, StringComparison.Ordinal) => EntryTokenSuffix,
        TriggeredAbility { Trigger: TriggerType.OnDestroyed } death when death.Id.EndsWith(DeathTokenSuffix, StringComparison.Ordinal) => DeathTokenSuffix,
        _ => null,
    };

    internal static string? TokenSource(ICardAbility? ability) => TokenTriggerSuffix(ability) is { } suffix ? ability!.Id[..^suffix.Length] : null;
    internal static TokenDefinitionSpec? TokenOf(CardDefinition definition) => Matches(definition, out var program) ? program.Tokens?.Token : null;

    internal static bool SupportsToken(CardDefinition definition, TriggeredAbility trigger) =>
        trigger is { NeedsOnBattlefield: true, Step: "", Costs.Count: 0, Targets.Count: 0,
            Effects: [CreateTokenEffect { Amount: StaticValue { Value: 1 }, Tapped: false, CounterType: null, CounterAmount: null } create] }
        && TokenSource(trigger) == definition.Id && Matches(definition, out var program) && program.Tokens is { } tokens
        && trigger.Text == tokens.Text && create.TokenDefinitionId == tokens.Token.DefinitionId
        && (trigger.Trigger == TriggerType.OnDestroyed ? trigger.Conditions is [DiesAsItselfCondition] : trigger.Conditions.Count == 0);

    private static bool MatchesAbilities(MagicCardPool pool, CardDefinition card, Program program)
    {
        var abilities = pool.GetAbilities(card);
        return program switch
        {
            { Tokens: { } tokens } => abilities is [TriggeredAbility battleCry, TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield } entry,
                TriggeredAbility { Trigger: TriggerType.OnDestroyed } death]
                && SupportsBattleCry(card, battleCry) && SupportsToken(card, entry) && SupportsToken(card, death)
                && pool.HasRuntimeTokenDefinition(tokens.Token.DefinitionId),
            { RosariusText: not null } => abilities is [TriggeredAbility battleCry, TriggeredAbility rosarius]
                && SupportsBattleCry(card, battleCry) && SupportsRosarius(card, rosarius),
            { TapOnAttackText: not null } => abilities is [TriggeredAbility battleCry, TriggeredAbility tap]
                && SupportsBattleCry(card, battleCry) && SupportsTap(card, tap),
            _ => abilities is [TriggeredAbility battleCry] && SupportsBattleCry(card, battleCry),
        };
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => SpellCastGrowthRecipe.HasBattleCryCompanion(card)
        ? SpellCastGrowthRecipe.Accept(pool, card)
        : Matches(card, out var program)
        && MatchesAbilities(pool, card, program)
        && pool.GetManaCost(card) is { } price && price.Value == program.Generic && price.Colors.SequenceEqual(program.Colors)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;

    internal sealed class SelfDeclaredAttackCondition : IEventAwareCondition
    {
        public bool IsMet(EffectContext context) => false;
        public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
            attackers.Contains(context.Resolution.Source);
        public string Describe() => "this creature was declared as an attacker";
    }

    private sealed class RosariusEffect : EffectComponent
    {
        public override string Id => "magic:rosarius";
        public override string Describe() => "this permanent gains indestructible until end of turn";

        public override void Resolve(EffectContext context)
        {
            // OriginalPermanentTriggerSource binding has already excluded any returned incarnation.
            if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } source)
                GrantKeywordUntilEndOfTurnEffect.TryGrant(source, MagicKeywords.Indestructible, context.State.TurnNumber);
        }
    }
}

internal sealed class BattleCryEffect(bool excludeOriginal = true) : EffectComponent
{
    internal bool ExcludeOriginal { get; } = excludeOriginal;
    public override string Id => "magic:battle-cry";
    public override string Describe() => "other attacking creatures get +1/+0 until end of turn";

    public override void Resolve(EffectContext context)
    {
        // No controller qualification: a teammate's attackers are also attacking creatures.
        var recipients = context.State.Battlefields.Where(card => card.IsAttacking
            && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
            && (!ExcludeOriginal || card.Id != context.Resolution.Source)).Select(card => card.Id).ToArray();
        foreach (var id in recipients)
            context.Runtime.AddCounterModifier(id, new StatModifier("power", 1, MagicKeywords.BattleCry, context.State.TurnNumber));
    }
}
