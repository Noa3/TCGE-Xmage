// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class VariableEntryCreatureActivations
{
    internal enum Package { None, Regeneration, ArtifactRemoval, Ballista, Walker, Apocalypse, Growth, Mikaeus, Bertha, Savageborn, Feral, Haldir }
    internal const string FeralHydraName = "Feral Hydra";
    internal const string HaldirName = "Haldir, Lorien Lieutenant";

    private sealed record Program(string Suffix, string Label, string NamedText, string ModernText,
        IReadOnlyList<ICost> Costs, IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects);

    private static readonly Program Regenerate = new(":x-regenerate", "Regenerate this creature",
        "{1}{G}: Regenerate Krakilin.", "{1}{G}: Regenerate this creature.",
        [new MagicManaCost(new(1, [MagicColors.Green]))], [], [new RegenerateSelf()]);
    private static readonly Program BlackRegenerate = AlphaRegenerationProgram(MagicColors.Black);
    private static readonly Program GreenRegenerate = AlphaRegenerationProgram(MagicColors.Green);
    private static readonly Program RedRegenerate = AlphaRegenerationProgram(MagicColors.Red);
    private static readonly Program GenericRegenerate = AlphaRegenerationProgram(null);

    private static Program AlphaRegenerationProgram(MagicColors? color)
    {
        var cost = color is { } symbol ? new MagicMana.ManaCost(0, [symbol]) : new MagicMana.ManaCost(1, []);
        var text = cost.Describe() + ": Regenerate this creature.";
        return new(":regenerate", Regenerate.Label, text, text, [new MagicManaCost(cost)], [], Regenerate.Effects);
    }

    private static Program AlphaRegenerationOf(MagicColors? color) => color switch
    {
        MagicColors.Black => BlackRegenerate,
        MagicColors.Green => GreenRegenerate,
        MagicColors.Red => RedRegenerate,
        null => GenericRegenerate,
        _ => throw new ArgumentOutOfRangeException(nameof(color)),
    };
    private static readonly Program Destroy = new(":x-destroy", "Destroy target artifact or enchantment",
        "{2}{G}, Remove a +1/+1 counter from Steelbane Hydra: Destroy target artifact or enchantment.",
        "{2}{G}, Remove a +1/+1 counter from this creature: Destroy target artifact or enchantment.",
        [new MagicManaCost(new(2, [MagicColors.Green])), new RemovePlusOneCounterCost()],
        [MagicTargets.ArtifactOrEnchantment], [new DestroyEffect()]);
    private static readonly Program Grow = new(":x-grow", "Put a +1/+1 counter on this creature",
        "{4}: Put a +1/+1 counter on Walking Ballista.", "{4}: Put a +1/+1 counter on this creature.",
        [new MagicManaCost(new(4, []))], [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private static readonly Program Fire = new(":x-fire", "Deal 1 damage to any target",
        "Remove a +1/+1 counter from Walking Ballista: It deals 1 damage to any target.",
        "Remove a +1/+1 counter from this creature: It deals 1 damage to any target.",
        [new RemovePlusOneCounterCost()], [MagicTargets.DamageTarget], [new DamageTargetEffect(1)]);
    private static readonly Program TapToGrow = new(":x-tap-grow", "Put a +1/+1 counter on this creature",
        "{1}, {T}: Put a +1/+1 counter on Hangarback Walker.", "{1}, {T}: Put a +1/+1 counter on this creature.",
        [new MagicManaCost(new(1, [])), new TapCost()], [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private static readonly Program HydraFire = new(":x-hydra-fire", "Deal 1 damage to any target",
        "{1}{R}, Remove a +1/+1 counter from Apocalypse Hydra: Apocalypse Hydra deals 1 damage to any target.",
        "{1}{R}, Remove a +1/+1 counter from this creature: It deals 1 damage to any target.",
        [new MagicManaCost(new(1, [MagicColors.Red])), new RemovePlusOneCounterCost()],
        [MagicTargets.DamageTarget], [new DamageTargetEffect(1)]);
    private const string MikaeusGrowText = "{T}: Put a +1/+1 counter on Mikaeus.";
    private const string MikaeusSpreadText = "{T}, Remove a +1/+1 counter from Mikaeus: Put a +1/+1 counter on each other creature you control.";
    private const string BerthaGrowText = "{1}{G}, {T}: Put a +1/+1 counter on Big Bertha.";
    private static readonly Program MikaeusGrow = new(":x-legend-grow", "Put a +1/+1 counter on Mikaeus",
        MikaeusGrowText, MikaeusGrowText, [new TapCost()], [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private static readonly Program MikaeusSpread = new(":x-share-counter", "Put a +1/+1 counter on each other creature you control",
        MikaeusSpreadText, MikaeusSpreadText, [new TapCost(), new RemovePlusOneCounterCost()], [], [new OtherCreatureCountersEffect()]);
    private static readonly Program BerthaGrow = new(":x-legend-grow", "Put a +1/+1 counter on Big Bertha",
        BerthaGrowText, BerthaGrowText, [new MagicManaCost(new(1, [MagicColors.Green])), new TapCost()], [],
        [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private const string SavagebornGrowthText = ": Put a +1/+1 counter on Savageborn Hydra. Activate this ability only any time you could cast a sorcery.";
    private static readonly HybridActivationCost RedOrGreen = new(MagicColors.Red, MagicColors.Green);
    private static readonly Program SavagebornGrow = new(":x-hybrid-grow", "Put a +1/+1 counter on this creature",
        "{1}{RG}" + SavagebornGrowthText, "{1}{R/G}" + SavagebornGrowthText,
        [new MagicManaCost(new(1, [])), RedOrGreen], [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private const string FeralGrowthText = "{3}: Put a +1/+1 counter on Feral Hydra. Any player may activate this ability.";
    private static readonly Program FeralGrow = new(":x-shared-grow", "Put a +1/+1 counter on Feral Hydra",
        FeralGrowthText, FeralGrowthText, [new MagicManaCost(new(3, []))], [], [new AddCounterToSelfEffect(MagicCounters.PlusOnePlusOne)]);
    private const string ElfBoostText = "{5}{G}: Until end of turn, other Elves you control gain vigilance and get +1/+1 for each +1/+1 counter on Haldir.";
    private static readonly Program HaldirBoost = new(":x-elf-boost", "Boost other Elves",
        ElfBoostText, ElfBoostText, [new MagicManaCost(new(5, [MagicColors.Green]))], [], [new HaldirElfBoostInstruction()]);
    private static readonly Program[] Programs =
        [Regenerate, BlackRegenerate, GreenRegenerate, RedRegenerate, GenericRegenerate,
            Destroy, Grow, Fire, TapToGrow, HydraFire, MikaeusGrow, MikaeusSpread, BerthaGrow, SavagebornGrow, FeralGrow, HaldirBoost];

    private static IReadOnlyList<Program> For(Package package) => package switch
    {
        Package.Regeneration => [Regenerate],
        Package.ArtifactRemoval => [Destroy],
        Package.Ballista => [Grow, Fire],
        Package.Walker => [TapToGrow],
        Package.Apocalypse => [HydraFire],
        Package.Growth => [Grow],
        Package.Mikaeus => [MikaeusGrow, MikaeusSpread],
        Package.Bertha => [BerthaGrow],
        Package.Savageborn => [SavagebornGrow],
        Package.Feral => [FeralGrow],
        Package.Haldir => [HaldirBoost],
        _ => [],
    };

    internal static string OracleTail(Package package, bool modern, bool compactTap, bool legacyTapWord) =>
        string.Concat(For(package).Select(program => "$" + Text(program, modern, compactTap, legacyTapWord)));

    internal static IReadOnlyList<ICardAbility> Read(Package package, string id, bool modern, bool compactTap, bool legacyTapWord) => For(package)
        .Select(program => (ICardAbility)new ActivatedAbility(id + program.Suffix, program.Label,
            program.Costs, program.Targets, program.Effects, Text(program, modern, compactTap, legacyTapWord))).ToArray();

    internal static bool Accept(Package package, string id, bool modern, bool compactTap, bool legacyTapWord, IReadOnlyList<ICardAbility> abilities) =>
        For(package) is { } programs && abilities.Count == programs.Count && abilities.Zip(programs).All(pair =>
            pair.First.Id == id + pair.Second.Suffix && Matches(pair.Second, pair.First)
            && pair.First.Text == Text(pair.Second, modern, compactTap, legacyTapWord));

    private static string Text(Program program, bool modern, bool compactTap, bool legacyTapWord) => modern ? program.ModernText
        : compactTap && ReferenceEquals(program, TapToGrow) ? program.NamedText.Replace(", {T}", ",{T}", StringComparison.Ordinal)
        : legacyTapWord ? program.NamedText.Replace("{T}", "{tap}", StringComparison.Ordinal) : program.NamedText;

    private static bool Matches(Program program, ICardAbility? ability) =>
        ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 } activation
        && activation.Id.EndsWith(program.Suffix, StringComparison.Ordinal)
        && activation.Costs.SequenceEqual(program.Costs, ReferenceEqualityComparer.Instance)
        && activation.Targets.SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && activation.Effects.SequenceEqual(program.Effects, ReferenceEqualityComparer.Instance);

    internal static string? DefinitionId(ICardAbility? ability) => Programs.FirstOrDefault(program => Matches(program, ability)) is { } program
        ? ability!.Id[..^program.Suffix.Length] : null;

    internal static ActivatedAbility ReadAlphaRegeneration(string id, string text, MagicColors? color)
    {
        var program = AlphaRegenerationOf(color);
        return new(id + program.Suffix, program.Label, program.Costs, program.Targets, program.Effects, text);
    }

    internal static bool MatchesAlphaRegeneration(ICardAbility? ability, MagicColors? color) => Matches(AlphaRegenerationOf(color), ability);

    private static bool IsAlphaRegeneration(ICardAbility ability) => Matches(BlackRegenerate, ability) || Matches(GreenRegenerate, ability)
        || Matches(RedRegenerate, ability) || Matches(GenericRegenerate, ability);

    internal static bool AcceptSource(MagicCardPool pool, CardDefinition definition, ICardAbility ability) => IsAlphaRegeneration(ability)
        ? AlphaRegenerationRecipe.Accept(pool, definition) : VariableEntryCreatureRecipe.Accept(pool, definition);

    internal static bool UsesSelfIncarnation(ICardAbility ability) => Matches(Regenerate, ability) || IsAlphaRegeneration(ability)
        || Matches(Grow, ability) || Matches(TapToGrow, ability)
        || Matches(MikaeusGrow, ability) || Matches(BerthaGrow, ability) || SharesCounter(ability) || RequiresSorceryTiming(ability)
        || Matches(FeralGrow, ability) || BoostsOtherElves(ability);
    internal static bool AllowsAnyPlayer(CardDefinition definition, ActivatedAbility ability) => definition.Name == FeralHydraName
        && ability.Id == definition.Id + FeralGrow.Suffix && Matches(FeralGrow, ability);
    internal static bool SharesCounter(ICardAbility ability) => Matches(MikaeusSpread, ability);
    internal static bool BoostsOtherElves(ICardAbility ability) => Matches(HaldirBoost, ability);
    internal static bool RequiresSorceryTiming(ICardAbility ability) => Matches(SavagebornGrow, ability);
    internal static bool DestroysArtifactOrEnchantment(ICardAbility ability) => Matches(Destroy, ability);
    internal static bool IsHydraFire(ICardAbility ability) => Matches(HydraFire, ability);

    internal static bool HasPrintedChoices(ICardAbility ability, IReadOnlyList<CardInstanceId>? cards,
        IReadOnlyList<StackItemId>? stack, IReadOnlyList<PlayerId>? players, IReadOnlyList<string>? modes) =>
        (RequiresSorceryTiming(ability) ? RedOrGreen.TrySelect(modes, out _) : modes is { Count: 0 })
        && stack is { Count: 0 } && (Matches(Fire, ability) || IsHydraFire(ability)
            ? (cards?.Count, players?.Count) is (1, 0) or (0, 1)
            : (cards?.Count, players?.Count) == (Matches(Destroy, ability) ? 1 : 0, 0));

    private sealed class RegenerateSelf : EffectComponent
    {
        public override string Id => "regenerate-self";
        public override string Describe() => "regenerate this creature";
        public override void Resolve(EffectContext context)
        {
            if (context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield } card)
                RegenerateTargetEffect.GrantShield(context.State, card);
        }
    }
}

/// <summary>Removing the source's +1/+1 counter is payment, not a resolving instruction.</summary>
internal sealed record RemovePlusOneCounterCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "remove a +1/+1 counter";

    internal static Counter? PayableCounter(CardInstance source) => source.Counters.FirstOrDefault(counter =>
        counter.Type == MagicCounters.PlusOnePlusOne && counter.Amount > 0);

    internal static void Pay(CardInstance source)
    {
        var counter = PayableCounter(source)
            ?? throw new InvalidOperationException("A +1/+1 counter must be available before paying this cost.");
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
    }
}
