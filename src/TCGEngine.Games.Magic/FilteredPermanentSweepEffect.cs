// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal enum PermanentSweepRestriction
{
    White,
    Nonland,
    Nonartifact,
    NonbasicLand,
    CreatureOrLand,
    OpponentsNonland,
    Enchantment,
    NonwhiteEnchantment,
    Aura,
    NonAuraEnchantment,
    UncontrolledCreatureOrPlaneswalker,
    CreaturesWithoutCounters,
    TappedCreatures,
    CreaturesAndTheirAttachments,
    NonCommanderCreaturesOrPlaneswalkers,
    ArtifactOrCreatureOrLand,
    ArtifactOrCreatureOrEnchantment,
    Artifact,
    UnenchantedCreatures,
    UncontrolledCreatures,
    GreenCreatures,
    CreaturesWithPowerAtLeastFour,
    BlockingOrBlockedCreatures,
    CreaturesWithPowerGreaterThanTarget,
    Creatures,
    Land,
}

/// <summary>What a sweep does with the number of permanents it destroyed ("destroyed this way").</summary>
internal enum SweepLifeConsequence
{
    None,
    /// <summary>Its controller gains N life for each one destroyed.</summary>
    ControllerGains,
    /// <summary>Each player loses life equal to the number destroyed that they controlled.</summary>
    EachPlayerLosesForOwn,
    /// <summary>Its controller gains N life for each one of their own permanents destroyed this way.</summary>
    ControllerGainsForOwn,
    /// <summary>"For each nontoken creature destroyed this way, you create a tapped Treasure token." (Blood Money).</summary>
    TappedTreasurePerNontoken,
}

/// <summary>One non-targeted instruction that destroys a union or filtered set of permanents.</summary>
internal sealed class FilteredPermanentSweepEffect(PermanentSweepRestriction restriction, bool noRegeneration = false,
    SweepLifeConsequence consequence = SweepLifeConsequence.None, int lifePerCreature = 0) : EffectComponent, IDeclaresCardDependency
{
    public IEnumerable<string> DefinitionIds => consequence == SweepLifeConsequence.TappedTreasurePerNontoken
        ? [TreasureSpellRecipe.Treasure.DefinitionId] : [];

    private static readonly IsBlockingPredicate Blocking = new();
    private static readonly IsBlockedPredicate Blocked = new();

    internal PermanentSweepRestriction Restriction { get; } = restriction;
    public override string Id => $"destroy_filtered_permanents:{Restriction}" + (noRegeneration ? ":no_regeneration" : "")
        + consequence switch
        {
            SweepLifeConsequence.ControllerGains => $":gain_{lifePerCreature}_each",
            SweepLifeConsequence.EachPlayerLosesForOwn => ":each_player_loses_for_own",
            SweepLifeConsequence.ControllerGainsForOwn => $":gain_{lifePerCreature}_own",
            SweepLifeConsequence.TappedTreasurePerNontoken => ":tapped_treasure_per_nontoken",
            _ => "",
        };

    public override string Describe() => "destroy all " + (Restriction switch
    {
        PermanentSweepRestriction.White => "white permanents",
        PermanentSweepRestriction.Nonland => "nonland permanents",
        PermanentSweepRestriction.Nonartifact => "nonartifact permanents",
        PermanentSweepRestriction.NonbasicLand => "nonbasic lands",
        PermanentSweepRestriction.CreatureOrLand => "creatures and lands",
        PermanentSweepRestriction.OpponentsNonland => "nonland permanents your opponents control",
        PermanentSweepRestriction.Enchantment => "enchantments",
        PermanentSweepRestriction.NonwhiteEnchantment => "nonwhite enchantments",
        PermanentSweepRestriction.Aura => "Auras",
        PermanentSweepRestriction.NonAuraEnchantment => "non-Aura enchantments",
        PermanentSweepRestriction.UncontrolledCreatureOrPlaneswalker => "creatures you don't control and all planeswalkers you don't control",
        PermanentSweepRestriction.CreaturesWithoutCounters => "creatures with no counters on them",
        PermanentSweepRestriction.TappedCreatures => "tapped creatures",
        PermanentSweepRestriction.CreaturesAndTheirAttachments => "creatures and all permanents attached to creatures",
        PermanentSweepRestriction.NonCommanderCreaturesOrPlaneswalkers => "creatures and planeswalkers except for commanders",
        PermanentSweepRestriction.ArtifactOrCreatureOrLand => "artifacts, creatures, and lands",
        PermanentSweepRestriction.ArtifactOrCreatureOrEnchantment => "artifacts, creatures, and enchantments",
        PermanentSweepRestriction.Artifact => "artifacts",
        PermanentSweepRestriction.UnenchantedCreatures => "creatures that aren't enchanted",
        PermanentSweepRestriction.UncontrolledCreatures => "creatures you don't control",
        PermanentSweepRestriction.GreenCreatures => "green creatures",
        PermanentSweepRestriction.CreaturesWithPowerAtLeastFour => "creatures with power 4 or greater",
        PermanentSweepRestriction.BlockingOrBlockedCreatures => "blocking creatures and all blocked creatures",
        PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget => "creatures with power greater than target creature's power",
        PermanentSweepRestriction.Creatures => "creatures",
        PermanentSweepRestriction.Land => "lands",
        _ => throw new InvalidOperationException("Unknown permanent sweep restriction."),
    }) + (noRegeneration ? ". They can't be regenerated" : "") + consequence switch
    {
        SweepLifeConsequence.ControllerGains => $". You gain {lifePerCreature} life for each {(Restriction == PermanentSweepRestriction.Enchantment ? "enchantment" : "creature")} destroyed this way",
        SweepLifeConsequence.EachPlayerLosesForOwn => ". Each player loses life equal to the number of creatures they controlled that were destroyed this way",
        SweepLifeConsequence.ControllerGainsForOwn => $". You gain {lifePerCreature} life for each creature you controlled that was destroyed this way",
        SweepLifeConsequence.TappedTreasurePerNontoken => ". For each nontoken creature destroyed this way, you create a tapped Treasure token",
        _ => "",
    };

    private bool Includes(EffectContext ctx, CardInstance card, IReadOnlySet<PlayerId>? opponents,
        CommanderRules? commanders, IReadOnlySet<CardInstanceId>? enchanted, int targetPower = 0)
    {
        bool Is(string type) => MagicRules.HasCurrentType(ctx.State, card.Id, type);
        bool IsAura() => MagicRules.CurrentTypeSymbols(ctx.State, card.Id).Any(phrase => phrase
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains("Aura", StringComparer.OrdinalIgnoreCase));
        return Restriction switch
        {
            PermanentSweepRestriction.Creatures => Is(MagicCardTypes.Creature),
            PermanentSweepRestriction.Land => Is(MagicCardTypes.Land),
            PermanentSweepRestriction.Artifact => Is(MagicCardTypes.Artifact),
            PermanentSweepRestriction.UnenchantedCreatures => Is(MagicCardTypes.Creature) && !enchanted!.Contains(card.Id),
            PermanentSweepRestriction.UncontrolledCreatures => card.Controller != ctx.Controller && Is(MagicCardTypes.Creature),
            PermanentSweepRestriction.GreenCreatures => Is(MagicCardTypes.Creature) && MagicRules.HasCurrentColor(ctx.State, card.Id, "green"),
            PermanentSweepRestriction.CreaturesWithPowerAtLeastFour => Is(MagicCardTypes.Creature) && MagicRules.PowerOf(ctx.State, card) >= 4,
            PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget => Is(MagicCardTypes.Creature) && MagicRules.PowerOf(ctx.State, card) > targetPower,
            PermanentSweepRestriction.BlockingOrBlockedCreatures => Is(MagicCardTypes.Creature)
                && (Blocking.IsMet(ctx.State, card, ctx.Controller) || Blocked.IsMet(ctx.State, card, ctx.Controller)),
            PermanentSweepRestriction.White => MagicRules.HasCurrentColor(ctx.State, card.Id, "white"),
            PermanentSweepRestriction.Nonland => !Is(MagicCardTypes.Land),
            PermanentSweepRestriction.Nonartifact => !Is(MagicCardTypes.Artifact),
            PermanentSweepRestriction.NonbasicLand => Is(MagicCardTypes.Land)
                && !MagicRules.HasCurrentSupertype(ctx.State, card.Id, "Basic"),
            PermanentSweepRestriction.CreatureOrLand => Is(MagicCardTypes.Creature) || Is(MagicCardTypes.Land),
            PermanentSweepRestriction.ArtifactOrCreatureOrLand => Is(MagicCardTypes.Artifact) || Is(MagicCardTypes.Creature) || Is(MagicCardTypes.Land),
            PermanentSweepRestriction.ArtifactOrCreatureOrEnchantment => Is(MagicCardTypes.Artifact) || Is(MagicCardTypes.Creature) || Is(MagicCardTypes.Enchantment),
            PermanentSweepRestriction.OpponentsNonland => opponents!.Contains(card.Controller) && !Is(MagicCardTypes.Land),
            PermanentSweepRestriction.Enchantment => Is(MagicCardTypes.Enchantment),
            PermanentSweepRestriction.NonwhiteEnchantment => Is(MagicCardTypes.Enchantment)
                && !MagicRules.HasCurrentColor(ctx.State, card.Id, "white"),
            PermanentSweepRestriction.Aura => Is(MagicCardTypes.Enchantment) && IsAura(),
            PermanentSweepRestriction.NonAuraEnchantment => Is(MagicCardTypes.Enchantment) && !IsAura(),
            PermanentSweepRestriction.UncontrolledCreatureOrPlaneswalker => card.Controller != ctx.Controller
                && (Is(MagicCardTypes.Creature) || Is(MagicCardTypes.Planeswalker)),
            PermanentSweepRestriction.CreaturesWithoutCounters => Is(MagicCardTypes.Creature)
                && !card.Counters.Any(counter => counter.Amount > 0),
            PermanentSweepRestriction.TappedCreatures => Is(MagicCardTypes.Creature) && card.IsTapped,
            PermanentSweepRestriction.CreaturesAndTheirAttachments => Is(MagicCardTypes.Creature)
                || card.AttachedTo is { } host && ctx.State.Cards.TryGet(host) is { Zone.Kind: ZoneKind.Battlefield }
                    && MagicRules.HasCurrentType(ctx.State, host, MagicCardTypes.Creature),
            PermanentSweepRestriction.NonCommanderCreaturesOrPlaneswalkers => commanders?.IsDesignatedCommander(card.Id) != true
                && (Is(MagicCardTypes.Creature) || Is(MagicCardTypes.Planeswalker)),
            _ => false,
        };
    }

    public override void Resolve(EffectContext ctx)
    {
        if (Restriction == PermanentSweepRestriction.NonCommanderCreaturesOrPlaneswalkers)
            throw new InvalidOperationException("Commander-aware destruction must resolve through Magic rules.");
        Resolve(ctx, commanders: null);
    }

    internal void Resolve(EffectContext ctx, CommanderRules? commanders)
    {
        var opponents = Restriction == PermanentSweepRestriction.OpponentsNonland
            ? ctx.Runtime.OpponentsOf(ctx.Controller).ToHashSet()
            : null;
        // CR 303.4b: an attached Aura enchants its host. Equipment and unattached Auras do not.
        var enchanted = Restriction == PermanentSweepRestriction.UnenchantedCreatures
            ? ctx.State.Battlefields.Where(card => card.AttachedTo.HasValue
                    && AuraAttachment.IsAura(MagicRules.CurrentTypeSymbols(ctx.State, card.Id)))
                .Select(card => card.AttachedTo!.Value).ToHashSet()
            : null;
        // CR 608.2h: the target's power is read once as the spell resolves; the target itself is never greater than itself.
        var targetPower = 0;
        if (Restriction == PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget)
        {
            if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target
                || !MagicRules.HasCurrentType(ctx.State, target.Id, MagicCardTypes.Creature))
            {
                ctx.Log("The target creature is no longer on the battlefield.");
                return;
            }
            targetPower = MagicRules.PowerOf(ctx.State, target);
        }
        // Read selectors and indestructible before leaving the battlefield can strip a grant.
        // Regeneration still goes through the runtime; a shield applies only to its own permanent.
        var recipients = ctx.State.Battlefields.Where(card => Includes(ctx, card, opponents, commanders, enchanted, targetPower)
            && !MagicRules.HasBlockingKeyword(ctx.State, card, MagicKeywords.Indestructible)).Select(card => card.Id).ToArray();
        // Controllers are read before anything leaves, so the count is by who controlled each when it was destroyed.
        var controllers = recipients.ToDictionary(id => id, id => ctx.State.Cards.Get(id).Controller);
        // Token status is read before anything leaves: a token that left the battlefield ceases to exist (CR 111.7).
        var tokens = recipients.Where(id => ctx.State.Cards.Get(id).IsToken).ToHashSet();
        var destroyedBy = new Dictionary<PlayerId, int>();
        var destroyed = 0;
        var nontokenCreatures = 0;
        foreach (var id in recipients)
        {
            ctx.Runtime.DestroyPermanent(id, "filtered permanent sweep", allowRegeneration: !noRegeneration);
            if (ctx.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }) continue;
            destroyed++;
            if (!tokens.Contains(id)) nontokenCreatures++;
            destroyedBy[controllers[id]] = destroyedBy.GetValueOrDefault(controllers[id]) + 1;
        }
        ctx.Log($"{destroyed} permanent(s) destroyed.");
        // "Destroyed this way": a regenerated creature never left, so it adds nothing.
        if (consequence == SweepLifeConsequence.ControllerGains && destroyed > 0)
            ctx.Runtime.GainLife(ctx.Controller, destroyed * lifePerCreature);
        else if (consequence == SweepLifeConsequence.EachPlayerLosesForOwn)
            foreach (var player in ctx.State.TurnOrder.Where(destroyedBy.ContainsKey).ToArray())
                ctx.Runtime.LoseLife(player, destroyedBy[player]);
        else if (consequence == SweepLifeConsequence.ControllerGainsForOwn
            && destroyedBy.TryGetValue(ctx.Controller, out var ownDestroyed) && ownDestroyed > 0)
            ctx.Runtime.GainLife(ctx.Controller, ownDestroyed * lifePerCreature);
        else if (consequence == SweepLifeConsequence.TappedTreasurePerNontoken && nontokenCreatures > 0)
            new CreateTokenEffect(TreasureSpellRecipe.Treasure.DefinitionId, nontokenCreatures, tapped: true).Resolve(ctx);
    }
}

/// <summary>"Target creature you control deals damage equal to its power to each other creature and each opponent." (MagicRules).</summary>
internal sealed record TargetPowerSweepInstruction : IEffect
{
    public string Id => "target-power-damage:each-other-creature-and-opponent";
    public string Describe() => "target creature you control deals damage equal to its power to each other creature and each opponent";
}
