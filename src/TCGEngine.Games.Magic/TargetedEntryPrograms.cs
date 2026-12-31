// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Shared question contracts for bounded, fully supported single-target triggered programs.</summary>
internal sealed record TargetedEntryProtocol(string TargetPrefix, string TargetPrompt, string? OptionalPrefix = null,
    string? OptionalPrompt = null, string AcceptLabel = "", string DeclineLabel = "")
{
    internal bool IsOptionalKey(string? key) => OptionalPrefix is { } prefix && key?.StartsWith(prefix, StringComparison.Ordinal) == true;
    internal string OptionalKey(AbilityResolution resolution) => OptionalPrefix + resolution.Id.Value;
    internal DecisionOption[] OptionalOptions() => [new("yes", AcceptLabel), new("no", DeclineLabel)];
}

internal static class TargetedEntryPrograms
{
    internal static readonly TargetedEntryProtocol Return = new(MagicRules.EntryReturnTargetPrefix, MagicRules.EntryReturnTargetPrompt,
        MagicRules.OptionalEntryReturnPrefix, MagicRules.OptionalEntryReturnPrompt, "Return it.", "Leave it in the graveyard.");
    internal static readonly TargetedEntryProtocol Destruction = new(MagicRules.EntryDestructionTargetPrefix, MagicRules.EntryDestructionTargetPrompt,
        MagicRules.OptionalEntryDestructionPrefix, MagicRules.OptionalEntryDestructionPrompt, "Destroy it.", "Leave it on the battlefield.");
    internal static readonly TargetedEntryProtocol Bounce = new(MagicRules.EntryBounceTargetPrefix, MagicRules.EntryBounceTargetPrompt,
        MagicRules.OptionalEntryBouncePrefix, MagicRules.OptionalEntryBouncePrompt, "Return it.", "Leave it on the battlefield.");
    internal static readonly TargetedEntryProtocol PlayerLifeLoss = new(MagicRules.EntryPlayerLifeTargetPrefix, MagicRules.EntryPlayerLifeTargetPrompt);
    internal static readonly TargetedEntryProtocol CountedPlayerLifeLoss = new("magic.entry-counted-life-loss-target:",
        "Choose a player to lose life for this triggered ability.");
    internal static readonly TargetedEntryProtocol PlayerGraveyardExile = new(MagicRules.EntryGraveyardExileTargetPrefix,
        MagicRules.EntryGraveyardExileTargetPrompt);
    internal static readonly TargetedEntryProtocol GontiExile = new("magic.entry-gonti-exile-target:",
        "Choose an opponent whose library's top four cards Gonti looks at.");
    internal static readonly TargetedEntryProtocol OpponentDamage = new(MagicRules.EntryOpponentDamageTargetPrefix,
        MagicRules.EntryOpponentDamageTargetPrompt);
    // Preserve the existing wire identity and its localized caption for two-damage entry triggers.
    internal static readonly TargetedEntryProtocol EntryDamage = new("magic.raid-damage-target:",
        "Choose a target for this triggered ability to deal 2 damage to.");
    internal static readonly TargetedEntryProtocol EntryOneDamage = new("magic.entry-one-damage-target:", EntryOneDamageRecipe.TargetPrompt);
    internal static readonly TargetedEntryProtocol OpponentDiscard = new("magic.entry-opponent-discard-target:",
        "Choose an opponent to discard a card for this triggered ability.");
    internal static readonly TargetedEntryProtocol PlayerMill = new("magic.entry-player-mill-target:",
        "Choose a player to mill cards for this triggered ability.");
    internal static readonly TargetedEntryProtocol CreatureCombatBonus = new("magic.entry-creature-combat-bonus:",
        "Choose a creature as the target of this triggered ability.");
    internal static readonly TargetedEntryProtocol EntryUntap = new("magic.entry-untap-target:", MagicRules.EntryDestructionTargetPrompt);
    internal static readonly TargetedEntryProtocol AttackTap = new("magic.attack-tap-target:", CreatureCombatBonus.TargetPrompt);
    internal static readonly TargetedEntryProtocol AttackUntap = new("magic.attack-untap-target:", CreatureCombatBonus.TargetPrompt);
    internal static readonly TargetedEntryProtocol HeroicCreature = new("magic.heroic-creature-target:", CreatureCombatBonus.TargetPrompt);
    internal static readonly TargetedEntryProtocol OptionalCreatureTap = new("magic.optional-creature-tap-target:", CreatureCombatBonus.TargetPrompt,
        "magic.optional-creature-tap:", "Tap the targeted creature?", "Tap it.", "Do not tap it.");
    internal static readonly TargetedEntryProtocol GraveyardCardExile = new("magic.entry-graveyard-card-exile:",
        "Choose a card in a graveyard to exile for this triggered ability.");
    internal static readonly TargetedEntryProtocol SmallCreatureReanimation = new("magic.small-creature-reanimation-target:",
        MagicRules.EntryReturnTargetPrompt);
    internal static readonly TargetedEntryProtocol GraveyardLibraryTop = new("magic.entry-graveyard-library-top-target:",
        MagicRules.EntryReturnTargetPrompt, "magic.entry-graveyard-library-top-optional:", OptionalGraveyardLibraryTopEffect.Prompt,
        OptionalGraveyardLibraryTopEffect.AcceptLabel, OptionalGraveyardLibraryTopEffect.DeclineLabel);
    // Generic single-target entry and attack triggers (TargetedTriggerBody).
    internal static readonly TargetedEntryProtocol GenericTarget = new("magic.generic-trigger-target:",
        "Choose the target of this triggered ability.");
    // Modal triggers: the mode and its target are one choice made as the trigger is put on the stack (CR 700.2a).
    internal static readonly TargetedEntryProtocol ModalMode = new("magic.modal-trigger-mode:",
        "Choose a mode (and its target) for this triggered ability.");
    // A scheme ability with several or "up to N" target words: every target in one question (SchemeTargetSlots).
    internal static readonly TargetedEntryProtocol SchemeTargets = new("magic.scheme-targets:",
        "Choose the targets of this triggered ability.");
    internal static readonly TargetedEntryProtocol SchemeMode = new("magic.scheme-mode:", "Choose a mode for this triggered ability.");
    internal static IReadOnlyList<TargetedEntryProtocol> Protocols { get; } = [ModalMode, SchemeTargets, SchemeMode, GenericTarget, Return, Destruction, Bounce, PlayerLifeLoss, CountedPlayerLifeLoss,
        PlayerGraveyardExile, GontiExile, OpponentDamage, CreatureCombatBonus, GraveyardCardExile, GraveyardLibraryTop, AttackTap, HeroicCreature,
        OptionalCreatureTap, SmallCreatureReanimation, EntryDamage, EntryOneDamage, OpponentDiscard, EntryUntap, PlayerMill, AttackUntap];
    internal static TargetedEntryProtocol? For(TriggeredAbility ability) => ability.Targets is [SchemeTargetSlots scheme]
        ? scheme.Modes.Count > 0 ? SchemeMode : SchemeTargets
        : OracleInterpreter.IsModalTrigger(ability) ? ModalMode
        : OracleInterpreter.IsModalTriggerMode(ability) ? (ability.Targets.Count == 1 ? GenericTarget : null)
        : EntryGraveyardReturnRecipe.IsTargetedReturn(ability) ? Return
        : EntryDestructionRecipe.IsTargetedDestruction(ability) ? Destruction
        : EntryBounceRecipe.IsTargetedBounce(ability) || RaidEntryRecipe.IsBounce(ability) ? Bounce
        : PiranhaMarshRecipe.IsTrigger(ability) ? PlayerLifeLoss : BojukaBogRecipe.IsTrigger(ability) ? PlayerGraveyardExile
        : GontiRecipe.IsTrigger(ability) ? GontiExile
        : MagaRecipe.TriggerSource(ability) is not null ? CountedPlayerLifeLoss
        : ThunderJunctionDesertRecipe.IsTrigger(ability) ? OpponentDamage
        : EntryOneDamageRecipe.Source(ability) is not null ? EntryOneDamage
        : EntryCreatureAdjustmentRecipe.IsUntap(ability) ? EntryUntap
        : EntryCombatLandRecipe.IsTrigger(ability) || EntryCreatureAdjustmentRecipe.Source(ability) is not null ? CreatureCombatBonus
        : DamageEntrySource(ability) is not null ? EntryDamage
        : OpponentDiscardEntryRecipe.Source(ability) is not null ? OpponentDiscard
        : EntryPlayerMillRecipe.Source(ability) is not null ? PlayerMill
        : BattleCryRecipe.IsAttackTap(ability) ? AttackTap
        : AttackCreatureUntapTrigger.Source(ability) is not null ? AttackUntap
        : OptionalCreatureTapRecipe.TriggerSource(ability) is not null || SpellCastGrowthRecipe.IsOptionalTap(ability) ? OptionalCreatureTap
        : SpellCastGrowthRecipe.IsTargetedHeroic(ability) ? HeroicCreature
        : IsSmallCreatureReanimation(ability) || RaidEntryRecipe.IsReanimation(ability) ? SmallCreatureReanimation
        : UntappedGraveyardTopLandRecipe.IsTrigger(ability) ? GraveyardLibraryTop
        : SoulGuideLanternRecipe.IsEntry(ability) || LanternOfTheLostRecipe.IsEntry(ability) ? GraveyardCardExile
        : ZarielEmblemTriggers.IsAbility(ability) ? GenericTarget
        : ObuunRecipe.IsTrigger(ability) ? GenericTarget
        : TargetedTriggerBody.IsGeneric(ability) ? GenericTarget
        // A scheme's "set in motion" trigger with a target (CR 603.3d): the same single-target question.
        : ArchenemySchemes.IsTargetedTrigger(ability) ? GenericTarget : null;
    internal static bool IsTargeted(TriggeredAbility ability) => For(ability) is not null;
    internal static bool IsSmallCreatureReanimation(ICardAbility ability) => SpellCastGrowthRecipe.IsReanimation(ability)
        || SmallCreatureReanimationRecipe.DeathSource(ability) is not null;
    internal static string? DamageEntrySource(ICardAbility ability) => RaidEntryRecipe.IsDamage(ability)
        ? RaidEntryRecipe.Source(ability) : OmenEnchantmentRecipe.DamageEntrySource(ability) ?? EntryOneDamageRecipe.Source(ability)
            ?? EntryCreatureAdjustmentRecipe.DamageSource(ability);
    internal static string? ColorBoundSource(ICardAbility ability) => BattleCryRecipe.IsAttackTap(ability)
        ? BattleCryRecipe.TriggerSource(ability) : SpellCastGrowthRecipe.IsTargetedHeroic(ability) ? SpellCastGrowthRecipe.TriggerSource(ability)
        : RaidEntryRecipe.IsBounce(ability) ? RaidEntryRecipe.Source(ability)
        : DamageEntrySource(ability) ?? OptionalCreatureTapRecipe.TriggerSource(ability) ?? EntryBounceRecipe.SunCeSource(ability)
            ?? EntryCreatureAdjustmentRecipe.Source(ability) ?? AttackCreatureUntapTrigger.Source(ability);
    internal static bool UsesSourceColors(ICardAbility ability) => ColorBoundSource(ability) is not null;
    internal static bool HasColorBoundOptionalCreatureChoice(ICardAbility ability) =>
        ability.Effects is [OptionalCreatureTapEffect] || RaidEntryRecipe.IsBounce(ability) || EntryBounceRecipe.SunCeSource(ability) is not null;
    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        EntryGraveyardReturnRecipe.Supports(definition, ability) || EntryDestructionRecipe.Supports(definition, ability)
        || EntryBounceRecipe.Supports(definition, ability) || PiranhaMarshRecipe.Supports(definition, ability)
        || MagaRecipe.Supports(definition, ability)
        || BojukaBogRecipe.Supports(definition, ability) || GontiRecipe.Supports(definition, ability) || ThunderJunctionDesertRecipe.Supports(definition, ability)
        || EntryCombatLandRecipe.Supports(definition, ability) || SoulGuideLanternRecipe.SupportsEntry(definition, ability)
        || LanternOfTheLostRecipe.SupportsEntry(definition, ability) || UntappedGraveyardTopLandRecipe.Supports(definition, ability)
        || OptionalCreatureTapRecipe.Supports(definition, ability) || SmallCreatureReanimationRecipe.Supports(definition, ability)
        || EntryPlayerMillRecipe.Supports(definition, ability) || AttackAloneCreatureRecipe.SupportsAttackUntap(definition, ability);
}

internal abstract class OptionalTargetedEntryEffect : EffectComponent
{
    internal abstract TargetedEntryProtocol Protocol { get; }
    internal abstract IEffect AcceptedEffect { get; }
    public override void Resolve(EffectContext context) => Ask(context, Protocol.OptionalOptions());

    internal void Ask(EffectContext context, IReadOnlyList<DecisionOption> options)
    {
        var decision = context.Runtime.NewDecisionId(); context.Resolution.SuspendForDecision(decision);
        context.Runtime.CreateDecision(new DecisionRequest(decision, context.Controller, DecisionKind.ChooseOne,
            Protocol.OptionalPrompt ?? throw new InvalidOperationException("This targeted program has no optional effect."),
            options, 1, 1, Protocol.OptionalKey(context.Resolution)));
    }
}

internal sealed class OptionalEntryDestructionEffect : OptionalTargetedEntryEffect
{
    public override string Id => "optional_entry_destruction";
    public override string Describe() => "you may destroy the targeted permanent";
    internal override TargetedEntryProtocol Protocol => TargetedEntryPrograms.Destruction;
    internal override IEffect AcceptedEffect => new DestroyEffect();
}

internal sealed class OptionalEntryBounceEffect : OptionalTargetedEntryEffect
{
    public override string Id => "optional_entry_bounce";
    public override string Describe() => "you may return the targeted permanent to its owner's hand";
    internal override TargetedEntryProtocol Protocol => TargetedEntryPrograms.Bounce;
    internal override IEffect AcceptedEffect => new ReturnToHandEffect();
}

internal sealed class OptionalCreatureTapEffect : OptionalTargetedEntryEffect
{
    public override string Id => "optional_creature_tap";
    public override string Describe() => "you may tap the targeted creature";
    internal override TargetedEntryProtocol Protocol => TargetedEntryPrograms.OptionalCreatureTap;
    internal override IEffect AcceptedEffect => new TapTargetEffect();
}
