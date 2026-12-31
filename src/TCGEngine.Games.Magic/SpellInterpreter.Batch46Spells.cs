// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ATarget player skips all combat phases of their next turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46FalsePeace();

    [GeneratedRegex(@"\ATarget opponent skips all combat phases of their next turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46EmptyCityRuse();

    [GeneratedRegex(@"\ADestroy all creatures\. You gain life equal to the number of creatures you controlled that were destroyed this way\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46KayasWrath();

    [GeneratedRegex(@"\ATarget creature you control deals damage equal to its power to each other creature and each opponent\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46ChandrasIgnition();

    // Blood Money (both printed wordings).
    [GeneratedRegex(@"\ADestroy all creatures\. For each nontoken creature destroyed this way, (?:you )?create a tapped Treasure token\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46BloodMoney();

    [GeneratedRegex(@"\ADestroy all enchantments\. You gain (?<life>\d+) life for each enchantment destroyed this way\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46EnchantmentSweepLife();

    [GeneratedRegex(@"\ADestroy all lands or all creatures\. Creatures destroyed this way can't be regenerated\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46Catastrophe();

    [GeneratedRegex(@"\AAll lands become 2/2 creatures until end of turn\. They're still lands\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46NaturalAffinity();

    [GeneratedRegex(@"\AChoose target artifact or enchantment\. Its owner shuffles it into their library\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46UnravelAether();

    [GeneratedRegex(@"\ATarget player discards two cards, then draws as many cards as they discarded this way\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46Forget();

    [GeneratedRegex(@"\ATarget player discards a card for each Swamp you control\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch46MindSludge();

    private static bool IsBatch46SpellShape(CardDefinition definition) =>
        (definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))
        && (definition.Types.Count == 1 || definition.Types.Count == 2 && definition.HasType("Lesson"));

    private static bool TryReadBatch46Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch46SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        // Read before the program text: a Foretell field beside the program is the cast permission Foretell reads, and
        // "if this spell was foretold" reads the cast (ChosenCreatureTypeSpells).
        var fields = definition.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        if (ChosenCreatureTypeSpells.Read(fields.Length == 2 && Foretell.IsLine(fields[1]) ? fields[0] : definition.OracleText) is { } chosenType)
        {
            ability = Program([], chosenType);
            return true;
        }
        if (ChosenTypePlayerDrawSpell.Read(definition.OracleText) is { } chosenTypeDraw) { ability = Program(chosenTypeDraw.Targets, chosenTypeDraw.Effects); return true; }
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        if (Batch46FalsePeace().IsMatch(text) || Batch46EmptyCityRuse().IsMatch(text))
        {
            var opponentsOnly = Batch46EmptyCityRuse().IsMatch(text);
            ability = Program([new PlayerTargetSpec(opponentsOnly)], [new TargetPlayerSkipsNextCombatPhasesEffect()]);
            return true;
        }
        if (LibraryToGraveyardSearchEffect.Read(text) is { } toGraveyard)
        {
            ability = Program([], [toGraveyard]);
            return true;
        }
        if (Batch46ChandrasIgnition().IsMatch(text))
        {
            ability = Program([new TargetSpec("target creature you control", (state, chooser, id) =>
                    state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } creature && creature.Controller == chooser
                    && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature))],
                [new TargetPowerSweepInstruction()]);
            return true;
        }
        if (Batch46BloodMoney().IsMatch(text))
        {
            ability = Program([],
                [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Creatures, consequence: SweepLifeConsequence.TappedTreasurePerNontoken)]);
            return true;
        }
        if (Batch46KayasWrath().IsMatch(text))
        {
            ability = Program([],
                [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Creatures,
                    consequence: SweepLifeConsequence.ControllerGainsForOwn, lifePerCreature: 1)]);
            return true;
        }
        if (Batch46EnchantmentSweepLife().Match(text) is { Success: true } enchantLife
            && int.TryParse(enchantLife.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var gain) && gain > 0)
        {
            ability = Program([],
                [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Enchantment,
                    consequence: SweepLifeConsequence.ControllerGains, lifePerCreature: gain)]);
            return true;
        }
        if (Batch46Catastrophe().IsMatch(text))
        {
            ability = Program([],
                [new EitherOrEffect("destroy all lands",
                    [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Land, noRegeneration: true)],
                    "destroy all creatures",
                    [new FilteredPermanentSweepEffect(PermanentSweepRestriction.Creatures, noRegeneration: true)])]);
            return true;
        }
        if (Batch46NaturalAffinity().IsMatch(text))
        {
            ability = Program([],
                [new AnimateAllLandsEffect(new SelfAnimation.Animation(2, 2, [], [], false, []))]);
            return true;
        }
        if (Batch46UnravelAether().IsMatch(text))
        {
            ability = Program([MagicTargets.ArtifactOrEnchantment],
                [new OwnerShufflesTargetIntoLibraryThenDrawsEffect(0)]);
            return true;
        }
        if (Batch46Forget().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()], [new TargetPlayerDiscardThenDrawEffect(2)]);
            return true;
        }
        if (Batch46MindSludge().IsMatch(text))
        {
            ability = Program([new PlayerTargetSpec()],
                [new TargetPlayerDiscardCountEffect((state, resolution) => state.Battlefields.Count(card =>
                    card.Controller == resolution.Controller
                    && MagicRules.HasCurrentSubtype(state, card.Id, "Swamp")))]);
            return true;
        }
        return false;
    }
}

/// <summary>"Target player / opponent skips all combat phases of their next turn." The pending flag is consumed when that
/// player's next turn begins and stamps that turn's number for MagicRules.AdvancePhase.</summary>
internal sealed class TargetPlayerSkipsNextCombatPhasesEffect : EffectComponent
{
    internal const string PendingKey = "magic.skip-combat-phases-next-turn";
    internal const string TurnKey = "magic.skip-combat-phases-turn";

    public override string Id => "skip-target-player-next-combat-phases";
    public override string Describe() => "target player skips all combat phases of their next turn";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        context.State.Player(target.Id).Resources.Set(PendingKey, 1);
        context.Log($"{target.Id} skips all combat phases of their next turn.");
    }

    internal static void BeginTurn(MatchState state, IEffectRuntime runtime, PlayerId active)
    {
        var seat = state.Player(active);
        if (seat.Resources[PendingKey] <= 0) return;
        seat.Resources.Set(PendingKey, 0);
        seat.Resources.Set(TurnKey, state.TurnNumber);
        runtime.Log($"{active} skips all combat phases this turn.");
    }

    internal static bool SkipsCombat(MatchState state) =>
        state.TurnNumber > 0 && state.Player(state.ActivePlayer).Resources[TurnKey] == state.TurnNumber;
}

/// <summary>"All lands become 2/2 creatures until end of turn. They're still lands." (Natural Affinity).</summary>
internal sealed class AnimateAllLandsEffect(SelfAnimation.Animation animation) : EffectComponent
{
    internal SelfAnimation.Animation Animation { get; } = animation;
    public override string Id => "animate-all-lands:" + Animation.Kind;
    public override string Describe() => $"all lands become {Animation.Power}/{Animation.Toughness} creatures until end of turn";

    public override void Resolve(EffectContext context)
    {
        var lands = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land))
            .ToArray();
        foreach (var land in lands) SelfAnimation.ApplyTo(land, context.State, Animation);
        context.Log($"{lands.Length} land(s) become {Animation.Power}/{Animation.Toughness} creatures until end of turn.");
    }
}

/// <summary>"Target player discards a card for each Swamp you control." (Mind Sludge): the target player chooses cards on
/// resolution; the count is fixed as the trigger resolves.</summary>
internal sealed class TargetPlayerDiscardCountEffect(Func<MatchState, AbilityResolution, int> count) : ResolutionChoiceEffect
{
    private readonly Func<MatchState, AbilityResolution, int> _count = count;
    public override string Id => "target-player-discard-count";
    public override string Describe() => "target player discards cards equal to the printed count";
    internal override string Prompt(MatchState state, PlayerId controller) => "Discard the required cards.";
    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, chooser)).Order.ToArray();
        var count = Math.Min(Math.Max(0, _count(state, resolution)), hand.Length);
        if (count <= 0) return [];
        return hand.Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)).ToArray();
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override int MinSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        Math.Min(Math.Max(0, _count(state, resolution)), options);

    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        MinSelectionsFor(state, resolution, options);

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = selected.Select(CardOf).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).ToArray();
        if (cards.Length > 0) runtime.DiscardCardsTogether(cards);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Select(CardOf).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).Select(id => (id, ZoneKind.Graveyard));
}

/// <summary>"Target player discards N cards, then draws as many cards as they discarded this way." (Forget).</summary>
internal sealed class TargetPlayerDiscardThenDrawEffect(int count) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;
    public override string Id => $"target-player-discard-then-draw:{Count}";
    public override string Describe() => $"target player discards {Count} cards, then draws as many cards as they discarded this way";
    internal override string Prompt(MatchState state, PlayerId controller) => FormattableString.Invariant($"Discard exactly {Count} cards.");
    internal override PlayerId? ChooserOf(AbilityResolution resolution) =>
        resolution.PlayerTargets is [var target, ..] ? target : resolution.Controller;

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        var hand = state.Zone(ZoneId.Of(ZoneKind.Hand, chooser)).Order.ToArray();
        var count = Math.Min(Count, hand.Length);
        if (count <= 0) return [];
        return hand.Select(id => new DecisionOption($"card:{id.Value}", state.Cards.GetDefinition(id).Name, id)).ToArray();
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    internal override int MinSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        Math.Min(Count, options);

    internal override int MaxSelectionsFor(MatchState state, AbilityResolution resolution, int options) =>
        Math.Min(Count, options);

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        var cards = selected.Select(CardOf).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand }).ToArray();
        if (cards.Length == 0) return;
        runtime.DiscardCardsTogether(cards);
        runtime.DrawCard(controller, cards.Length);
    }

    internal override IEnumerable<(CardInstanceId Card, ZoneKind To)> HeldMoves(MatchState state, PlayerId controller, IReadOnlyList<string> selected) =>
        selected.Select(CardOf).Where(id => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand })
            .Select(id => (id, ZoneKind.Graveyard));
}
