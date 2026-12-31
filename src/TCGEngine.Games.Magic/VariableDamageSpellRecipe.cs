// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete damage programs with one announced X in the casting cost.</summary>
internal static class VariableDamageSpellRecipe
{
    private const string Banefire = "Banefire";
    private const string Blaze = "Blaze";
    private const string Geyser = "Volcanic Geyser";
    private const string Earthquake = "Earthquake";
    private const string FaultLine = "Fault Line";
    private const string Hurricane = "Hurricane";
    private const string SquallLine = "Squall Line";
    private const string RollingEarthquake = "Rolling Earthquake";
    private const string HeatRay = "Heat Ray";
    private const string Magmaquake = "Magmaquake";
    private const string BorrowingTheEastWind = "Borrowing the East Wind";
    private const string Windstorm = "Windstorm";
    private const string SavageTwister = "Savage Twister";
    private const string Delete = "Delete";
    private const string DeathGrasp = "Death Grasp";
    private const string SwallowingPlague = "Swallowing Plague";
    private const string RavagingBlaze = "Ravaging Blaze";
    private const int BanefireThreshold = 5;
    private const string OneRed = "{X}{R}";
    private const string TwoRed = "{X}{R}{R}";
    private const string OneGreen = "{X}{G}";
    private const string TwoGreen = "{X}{G}{G}";
    private const string RedGreen = "{X}{R}{G}";
    private const string WhiteBlack = "{X}{W}{B}";
    private const string TwoBlack = "{X}{B}{B}";
    private static readonly IReadOnlyList<ITargetSpec> SingleTarget = Array.AsReadOnly<ITargetSpec>([new DamageTargetSpec()]);
    private static readonly IReadOnlyList<ITargetSpec> SingleCreature = Array.AsReadOnly<ITargetSpec>([MagicTargets.Creature]);
    private static readonly DamageTargetEffect PlainDamage = new(new XValue());
    private static readonly DamageTargetEffect BanefireDamage = new(new XValue()) { UnpreventableAtX = BanefireThreshold };
    private static readonly ChangeLifeEffect GainXLife = new(new XValue());
    private static readonly VariableDamageSweepInstruction GroundSweep = new(VariableDamageCreatureFilter.WithoutFlying);
    private static readonly VariableDamageSweepInstruction FlyingSweep = new(VariableDamageCreatureFilter.WithFlying);
    private static readonly VariableDamageSweepInstruction NonRiderSweep = new(VariableDamageCreatureFilter.WithoutHorsemanship);

    private sealed record Program(string PrintedCost, string Type, MagicMana.ManaCost BaseCost,
        IEffect Effect, IReadOnlyList<ITargetSpec> Targets, string? Subtype = null,
        IEffect? Tail = null, string DamageClauseEnding = ".")
    {
        internal IReadOnlyList<IEffect> Effects { get; } = Array.AsReadOnly<IEffect>(
            Tail is null ? [Effect] : [Effect, Tail]);

        internal bool MatchesTypeLine(IReadOnlyList<string> types) => Subtype is null
            ? types is [var type] && type == Type
            : types is [var baseType, var subtype] && baseType == Type && subtype == Subtype;
    }

    private static readonly MagicMana.ManaCost RedCost = new(0, Array.AsReadOnly(new[] { MagicColors.Red }));
    private static readonly MagicMana.ManaCost DoubleRedCost = new(0, Array.AsReadOnly(new[] { MagicColors.Red, MagicColors.Red }));
    private static readonly MagicMana.ManaCost GreenCost = new(0, Array.AsReadOnly(new[] { MagicColors.Green }));
    private static readonly MagicMana.ManaCost DoubleGreenCost = new(0, Array.AsReadOnly(new[] { MagicColors.Green, MagicColors.Green }));
    private static readonly MagicMana.ManaCost RedGreenCost = new(0, Array.AsReadOnly(new[] { MagicColors.Red, MagicColors.Green }));
    private static readonly Program BanefireProgram = new(OneRed, MagicCardTypes.Sorcery, RedCost, BanefireDamage, SingleTarget);
    private static readonly Program BlazeProgram = new(OneRed, MagicCardTypes.Sorcery, RedCost, PlainDamage, SingleTarget);
    private static readonly Program GeyserProgram = new(TwoRed, MagicCardTypes.Instant, DoubleRedCost, PlainDamage, SingleTarget);
    private static readonly Program QuakeProgram = new(OneRed, MagicCardTypes.Sorcery, RedCost, GroundSweep, []);
    private static readonly Program FaultProgram = new(TwoRed, MagicCardTypes.Instant, DoubleRedCost, GroundSweep, []);
    private static readonly Program HurricaneProgram = new(OneGreen, MagicCardTypes.Sorcery, GreenCost, FlyingSweep, []);
    private static readonly Program SquallProgram = new(TwoGreen, MagicCardTypes.Instant, DoubleGreenCost, FlyingSweep, []);
    private static readonly Program RollingProgram = new(OneRed, MagicCardTypes.Sorcery, RedCost, NonRiderSweep, []);
    private static readonly Program HeatRayProgram = new(OneRed, MagicCardTypes.Instant, RedCost, PlainDamage, SingleCreature);
    private static readonly Program MagmaquakeProgram = new(TwoRed, MagicCardTypes.Instant, DoubleRedCost,
        new VariableDamageSweepInstruction(VariableDamageCreatureFilter.WithoutFlying, VariableDamageSweepTail.Planeswalkers), []);
    private static readonly Program BorrowingProgram = new(TwoGreen, MagicCardTypes.Sorcery, DoubleGreenCost,
        new VariableDamageSweepInstruction(VariableDamageCreatureFilter.WithHorsemanship), []);
    private static readonly Program WindstormProgram = new(OneGreen, MagicCardTypes.Instant, GreenCost,
        new VariableDamageSweepInstruction(VariableDamageCreatureFilter.WithFlying, VariableDamageSweepTail.None), []);
    private static readonly Program SavageTwisterProgram = new(RedGreen, MagicCardTypes.Sorcery, RedGreenCost,
        new VariableDamageSweepInstruction(VariableDamageCreatureFilter.All, VariableDamageSweepTail.None), []);
    private static readonly Program DeleteProgram = new(TwoRed, MagicCardTypes.Sorcery, DoubleRedCost,
        new VariableDamageSweepInstruction(VariableDamageCreatureFilter.Nonartifact), []);
    private static readonly Program DeathGraspProgram = new(WhiteBlack, MagicCardTypes.Sorcery,
        new(0, Array.AsReadOnly(new[] { MagicColors.White, MagicColors.Black })), PlainDamage, SingleTarget,
        Tail: GainXLife, DamageClauseEnding: ". You gain X life.");
    private static readonly Program SwallowingPlagueProgram = new(TwoBlack, MagicCardTypes.Sorcery,
        new(0, Array.AsReadOnly(new[] { MagicColors.Black, MagicColors.Black })), PlainDamage, SingleCreature,
        Subtype: "Arcane", Tail: GainXLife, DamageClauseEnding: " and you gain X life.");
    private static readonly Program RavagingBlazeProgram = new(TwoRed, MagicCardTypes.Instant, DoubleRedCost,
        PlainDamage, SingleCreature, Tail: new SpellMasteryCreatureControllerDamageEffect());

    private static Program? ProgramFor(string? name) => name switch
    {
        Banefire => BanefireProgram, Blaze => BlazeProgram, Geyser => GeyserProgram,
        Earthquake => QuakeProgram, FaultLine => FaultProgram, Hurricane => HurricaneProgram,
        SquallLine => SquallProgram, RollingEarthquake => RollingProgram,
        HeatRay => HeatRayProgram, Magmaquake => MagmaquakeProgram,
        BorrowingTheEastWind => BorrowingProgram, Windstorm => WindstormProgram,
        SavageTwister => SavageTwisterProgram, Delete => DeleteProgram,
        DeathGrasp => DeathGraspProgram, SwallowingPlague => SwallowingPlagueProgram,
        RavagingBlaze => RavagingBlazeProgram, _ => null,
    };

    internal static bool Knows(string? name) => ProgramFor(name) is not null;
    internal static bool Matches(CardDefinition definition) => Match(definition) is not null;
    private static Program? Match(CardDefinition definition)
    {
        var program = ProgramFor(definition.Name);
        if (program is null || definition.PrintedManaCost != program.PrintedCost || definition.ManaValue != 0
            || !program.MatchesTypeLine(definition.Types) || definition.Keywords.Count != 0
            || definition.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 }
            || definition.ManaColors.Count != program.BaseCost.Colors.Count
            || !definition.ManaColors.Zip(program.BaseCost.Colors).All(pair =>
                pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
            || definition.OracleText != definition.RulesText) return null;

        var baseId = XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode);
        // Portal has two separate prints in one set; the second carries the importer's #1 suffix.
        if (definition.Id != baseId && !(definition is { Name: Blaze, SetCode: "Portal", CollectorNumber: "123" }
            && definition.Id == baseId + "#1")) return null;

        var text = definition.Name + " deals " + (program.Effect is VariableDamageSweepInstruction sweep
            ? sweep.DamageText : "X damage to " + program.Targets[0].Describe()) + program.DamageClauseEnding;
        var printing = (definition.SetCode, definition.CollectorNumber);
        if (definition.Name == Banefire)
        {
            var subject = printing switch
            {
                ("Conflux", "58") or ("Duel Decks: Speed vs. Cunning", "31") or ("Modern Masters 2015", "104") => Banefire,
                ("Core Set 2019", "130") or ("Jumpstart 2022", "495") => "this spell",
                _ => null,
            };
            if (subject is null) return null;
            text += "$If X is 5 or more, " + subject + " can't be countered and the damage can't be prevented.";
        }
        else if (definition.Name == RavagingBlaze)
        {
            // Origins loses only the typography of the ability-word separator in the bundle.
            // The entire predicate and instruction must still match the Oracle text exactly.
            var abilityWord = printing switch
            {
                ("Magic Origins", "159") => " $Spell mastery \uFFFD ",
                ("Commander Masters", "250") => "$Spell mastery -- ",
                _ => null,
            };
            if (abilityWord is null) return null;
            text += abilityWord + "If there are two or more instant and/or sorcery cards in your graveyard, "
                + "Ravaging Blaze also deals X damage to that creature's controller.";
        }
        else if (!(definition.Name switch
        {
            Blaze => IsBlazePrinting(printing), Geyser => IsGeyserPrinting(printing),
            Earthquake => IsEarthquakePrinting(printing), FaultLine => printing is ("Urza's Saga", "185"),
            Hurricane => IsHurricanePrinting(printing), SquallLine => printing is ("Time Spiral", "222"),
            RollingEarthquake => IsRollingEarthquakePrinting(printing),
            HeatRay => IsHeatRayPrinting(printing), Magmaquake => IsMagmaquakePrinting(printing),
            BorrowingTheEastWind => printing is ("Portal Three Kingdoms", "133"), Windstorm => IsWindstormPrinting(printing),
            SavageTwister => IsSavageTwisterPrinting(printing), Delete => printing is ("Doctor Who", "81"),
            DeathGrasp => IsDeathGraspPrinting(printing), SwallowingPlague => printing is ("Champions of Kamigawa", "146"),
            _ => false,
        })) return null;
        return definition.OracleText == text ? program : null;
    }

    private static bool IsBlazePrinting((string Set, string Number) printing) => printing is
        ("Classic Sixth Edition", "168") or ("Eighth Edition", "177") or ("Ninth Edition", "175") or ("Planechase", "47")
        or ("Portal", "122") or ("Portal", "123") or ("Portal Second Age", "91") or ("Portal Three Kingdoms", "102")
        or ("Seventh Edition", "175") or ("Tenth Edition", "190") or ("Battlebond", "167")
        or ("Jumpstart 2022", "499") or ("Game Night: Free-for-All", "69");

    private static bool IsGeyserPrinting((string Set, string Number) printing) => printing is
        ("Classic Sixth Edition", "215") or ("Friday Night Magic", "4") or ("Magic 2013", "154") or ("Magic 2014", "160")
        or ("Mirage", "202") or ("Archenemy: Nicol Bolas", "61") or ("Core Set 2021", "171");

    private static bool IsEarthquakePrinting((string Set, string Number) printing) => printing is
        ("Classic Sixth Edition", "173") or ("Fifth Edition", "223") or ("Fourth Edition", "207")
        or ("Limited Edition Alpha", "147") or ("Limited Edition Beta", "148") or ("Magic 2010", "134")
        or ("Commander 2011", "121") or ("Portal", "129") or ("Portal Second Age", "94")
        or ("Revised Edition", "147") or ("Seventh Edition", "180") or ("Unlimited Edition", "147")
        or ("Commander 2015", "152") or ("Commander Anthology", "82") or ("Commander 2017", "137")
        or ("Tales of Middle-earth Commander", "214");

    private static bool IsHurricanePrinting((string Set, string Number) printing) => printing is
        ("Battle Royale Box Set", "33") or ("Classic Sixth Edition", "237") or ("Fifth Edition", "165")
        or ("Fourth Edition", "135") or ("Ice Age", "137") or ("Limited Edition Alpha", "109")
        or ("Limited Edition Beta", "109") or ("Portal", "95") or ("Portal Second Age", "69")
        or ("Revised Edition", "109") or ("Seventh Edition", "252") or ("Tenth Edition", "270")
        or ("Unlimited Edition", "109");

    private static bool IsRollingEarthquakePrinting((string Set, string Number) printing) => printing is
        ("From the Vault: Annihilation", "10") or ("Masters Edition III", "110")
        or ("Portal Three Kingdoms", "122") or ("Double Masters", "142");

    private static bool IsHeatRayPrinting((string Set, string Number) printing) => printing is
        ("Battle Royale Box Set", "32") or ("Magic 2015", "148")
        or ("Rise of the Eldrazi", "150") or ("Urza's Saga", "199");

    private static bool IsMagmaquakePrinting((string Set, string Number) printing) => printing is
        ("Commander 2014", "180") or ("Magic 2013", "140") or ("Commander 2015", "162")
        or ("Game Day", "20") or ("Commander 2018", "125") or ("Commander 2019", "148")
        or ("Jumpstart", "347") or ("Forgotten Realms Commander", "133");

    private static bool IsWindstormPrinting((string Set, string Number) printing) => printing is
        ("Duel Decks Anthology: Garruk vs. Liliana", "25") or ("Duel Decks: Garruk vs. Liliana", "25")
        or ("Khans of Tarkir", "157") or ("Magic 2010", "205") or ("Magic 2014", "201");

    private static bool IsSavageTwisterPrinting((string Set, string Number) printing) => printing is
        ("Archenemy", "93") or ("Commander 2013", "208") or ("Guildpact", "127") or ("Commander 2011", "222")
        or ("Mirage", "340") or ("Modern Masters 2015", "185") or ("Planechase", "94") or ("Commander 2018", "190");

    private static bool IsDeathGraspPrinting((string Set, string Number) printing) => printing is
        ("Apocalypse", "95") or ("Commander 2013", "183") or ("Duel Decks: Sorin vs. Tibalt", "32")
        or ("Vintage Masters", "249") or ("Commander 2015", "215");

    internal static ICardAbility? ReadSpell(CardDefinition definition) => Match(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.BaseCost)], program.Targets, program.Effects, definition.OracleText)
        : null;

    private static bool IsProgram(CardDefinition definition, ICardAbility? ability, Program program) =>
        ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Costs: [MagicManaCost cost] }
        && ability.Id == definition.Id + ":spell" && ability.Text == definition.OracleText
        && ability.Targets.SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && ability.Effects.SequenceEqual(program.Effects, ReferenceEqualityComparer.Instance)
        && cost.Cost.Value == 0 && cost.Cost.Colors.SequenceEqual(program.BaseCost.Colors);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Match(definition) is { } program
        && IsProgram(definition, pool.SpellEntryOf(definition.Id), program)
        && pool.GetTargetSpecs(definition).SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && pool.GetManaCost(definition) is { Value: 0 } fixedCost && fixedCost.Colors.SequenceEqual(program.BaseCost.Colors)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0;

    internal static bool PreventsCounter(CardDefinition definition, ICardAbility? ability, IReadOnlyList<string>? choices) =>
        definition.Name == Banefire && XValue.TryRead(choices, out var x) && x >= BanefireThreshold
        && Match(definition) == BanefireProgram && IsProgram(definition, ability, BanefireProgram);

    internal static bool HasPrintedTargets(CardDefinition definition, IReadOnlyList<CardInstanceId>? cards,
        IReadOnlyList<StackItemId>? stack, IReadOnlyList<PlayerId>? players) => stack is { Count: 0 }
        && (ProgramFor(definition.Name)?.Targets switch
        {
            [] => (cards?.Count, players?.Count) is (0, 0),
            [DamageTargetSpec] => (cards?.Count, players?.Count) is (1, 0) or (0, 1),
            [TargetSpec] => (cards?.Count, players?.Count) is (1, 0),
            _ => false,
        });
}

// Whole-spell target legality is checked before either instruction. The controller is not a target.
internal sealed class SpellMasteryCreatureControllerDamageEffect : EffectComponent
{
    private static readonly CountInstantOrSorceryCardsInYourGraveyard SpellCards = new();
    private static readonly XValue Amount = new();

    public override string Id => "damage:x:creature-controller:spell-mastery";
    public override string Describe() => "with spell mastery, deal X damage to that creature's controller";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } creature || SpellCards.Amount(ctx.State, ctx.Resolution) < 2) return;
        var x = Amount.Amount(ctx.State, ctx.Resolution);
        if (x > 0)
            ctx.Runtime.DealDamageToPlayer(new PlayerDamage(ctx.Resolution.Source, ctx.Controller, creature.Controller, x));
    }
}

internal enum VariableDamageCreatureFilter { All, WithFlying, WithoutFlying, WithHorsemanship, WithoutHorsemanship, Nonartifact, Attacking, OpponentControlled, WithShadow }
internal enum VariableDamageSweepTail { Players, Planeswalkers, None }

// The Magic resolver owns the synchronous mixed-domain damage/lifelink batch.
internal sealed record VariableDamageSweepInstruction(VariableDamageCreatureFilter CreatureFilter,
    VariableDamageSweepTail Tail = VariableDamageSweepTail.Players) : IEffect
{
    internal bool IncludesPlayers => Tail == VariableDamageSweepTail.Players;
    internal bool NeedsOpponents => CreatureFilter == VariableDamageCreatureFilter.OpponentControlled;
    private string CreatureClause => CreatureFilter switch
    {
        VariableDamageCreatureFilter.All => "creature",
        VariableDamageCreatureFilter.WithFlying => "creature with flying",
        VariableDamageCreatureFilter.WithoutFlying => "creature without flying",
        VariableDamageCreatureFilter.WithHorsemanship => "creature with horsemanship",
        VariableDamageCreatureFilter.WithoutHorsemanship => "creature without horsemanship",
        VariableDamageCreatureFilter.Nonartifact => "nonartifact creature",
        VariableDamageCreatureFilter.Attacking => "attacking creature",
        VariableDamageCreatureFilter.OpponentControlled => "creature your opponents control",
        VariableDamageCreatureFilter.WithShadow => "creature with shadow",
        _ => throw new InvalidOperationException("Unknown X damage creature filter."),
    };
    private string? TailNoun => Tail switch
    {
        VariableDamageSweepTail.Players => "player",
        VariableDamageSweepTail.Planeswalkers => "planeswalker",
        VariableDamageSweepTail.None => null,
        _ => throw new InvalidOperationException("Unknown X damage sweep recipient."),
    };
    internal string RecipientText => $"each {CreatureClause}" + (TailNoun is { } noun ? $" and each {noun}" : "");
    internal string RecipientId => "each-" + CreatureClause.Replace(' ', '-') + (TailNoun is { } noun ? "-and-" + noun : "");
    internal string DamageText => $"X damage to {RecipientText}";
    public string Id => CreatureFilter == VariableDamageCreatureFilter.WithoutFlying && IncludesPlayers
        ? "damage:x:each-ground-creature-and-player"
        : "damage:x:" + RecipientId;
    public string Describe() => "deal " + DamageText;

    internal bool Includes(MatchState state, CardInstance card, IReadOnlySet<PlayerId>? opponents) =>
        (MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && MatchesCreatureFilter(state, card, opponents))
        || (Tail == VariableDamageSweepTail.Planeswalkers && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker));

    private bool MatchesCreatureFilter(MatchState state, CardInstance card, IReadOnlySet<PlayerId>? opponents) => CreatureFilter switch
    {
        VariableDamageCreatureFilter.All => true,
        VariableDamageCreatureFilter.WithFlying => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying),
        VariableDamageCreatureFilter.WithoutFlying => !MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying),
        VariableDamageCreatureFilter.WithHorsemanship => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Horsemanship),
        VariableDamageCreatureFilter.WithoutHorsemanship => !MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Horsemanship),
        VariableDamageCreatureFilter.Nonartifact => !MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Artifact),
        VariableDamageCreatureFilter.Attacking => card.IsAttacking,
        VariableDamageCreatureFilter.OpponentControlled => opponents?.Contains(card.Controller) == true,
        VariableDamageCreatureFilter.WithShadow => MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Shadow),
        _ => throw new InvalidOperationException("Unknown X damage creature filter."),
    };
}
