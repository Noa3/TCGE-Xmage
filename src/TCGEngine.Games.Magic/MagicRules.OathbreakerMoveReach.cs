// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The Oathbreaker move gate by type and zone (rules page 906.3, CR 205): a moving instruction that cannot find an
/// Oathbreaker - its subject excludes every form an Oathbreaker of the match can have (<see cref="OathbreakerReach"/>), or it
/// moves nothing in the form the card prints - cannot move one, so it needs no question and refuses no card.
/// </summary>
/// <remarks>
/// Each case below mirrors the instruction's own <c>Resolve</c>/<c>Apply</c>: which objects it looks at and where they go.
/// An instruction class without a case here keeps the gate's answer (asked, self-only, battlefield-only or refused).
/// </remarks>
public sealed partial class MagicRules
{
    /// <summary>Whether this instruction of this ability can never move an Oathbreaker of the reach into a zone 906.10 replaces.</summary>
    private static bool CannotMoveAnOathbreaker(IEffect instruction, ICardAbility ability, CardDefinition card, bool isOathbreaker,
        OathbreakerReach reach)
    {
        switch (instruction)
        {
            // A mover class whose printed form here moves no card.
            case SubjectGroupEffect group:
                return group.Kind is not (SubjectGroup.Kind.Destroy or SubjectGroup.Kind.DestroyNoRegeneration or SubjectGroup.Kind.Bounce
                    or SubjectGroup.Kind.Exile) || !reach.CouldBePermanent(group.Subject);
            case CountedGainOrDrawEffect counted:
                return !counted.Draw;
            case WardCostEffect ward:
                return !ward.Discard;
            case DefendingPlayerEffect defending:
                return defending.Verb != "mills";
            case SacrificedValueEffect value:
                return value.Verb != "draw";
            case PartnerEffect partner:
                return partner.Action switch
                {
                    PartnerAction.Destroy or PartnerAction.DestroyNoRegen or PartnerAction.DestroyAtEndOfCombat
                        or PartnerAction.DestroyBoth or PartnerAction.DestroyParticipantAtEndOfCombat or PartnerAction.DestroyGainToughness
                        or PartnerAction.ReturnAtEndOfCombat or PartnerAction.MoveTop => !reach.CouldBePermanent("creature"),
                    PartnerAction.DestroyAttachedAuras => !reach.Permanents.Any(form => form.Subtypes.Contains("aura")),
                    _ => true,
                };
            case EventObjectActionEffect action:
                // "that creature": the creature blocking, blocked by or dealt damage by the source.
                return action.Action is not ("destroy" or "destroy-noregen" or "destroy-end-of-combat") || !reach.CouldBePermanent("creature");
            case LookAtTargetPlayerHandEffect or NoMaximumHandSizeEffect or HandSizeDamageToTargetPlayerEffect or GraveyardTokenCopyEffect
                // The permanent these read was sacrificed as the spell's additional cost (a cost, read from the text).
                or CastingSacrificePowerDamageEffect or CastingSacrificeManaValueLifeEffect:
                return true;
            case PutFromHandEffect put:
                return put.Destination == FetchDestination.Battlefield;
            // "that player sacrifices ...": its edict is a nested instruction of its own, read there.
            case EventPlayerSacrificeEffect:
                return true;

            // Permanents chosen by a description.
            case EachPlayerSacrificeEffect edict:
                return !reach.CouldBePermanent(edict.Kind);
            case TargetPlayerSacrificeEffect:
                return !reach.CouldBePermanent("creature");
            case SacrificeOwnPermanentEffect own:
                return !reach.CouldBePermanent(own.PermanentKind);
            case ReturnOwnPermanentEffect own:
                return !reach.CouldBePermanent(own.PermanentKind);
            case SacrificeEffect sacrifice:
                return sacrifice.CardName is { } named ? !reach.IsNamed(named) && !(isOathbreaker && named == card.Name)
                    : !reach.CouldBePermanent(sacrifice.TypeFilter ?? "permanent");
            case SacrificeUnlessCardsEffect unless:
                // Either the chosen cards pay, or the source itself is sacrificed (its own move).
                return !isOathbreaker && !unless.AtRandom && unless.Cost.Mode switch
                {
                    SelectedCardsMode.Discard => !reach.CouldBeCard(unless.Cost.Filter + " card"),
                    SelectedCardsMode.Return or SelectedCardsMode.Sacrifice => !reach.CouldBePermanent(unless.Cost.Filter),
                    _ => unless.Cost.Tap,
                };
            case FilteredPermanentSweepEffect sweep:
                return SweepCannotDestroyAnOathbreaker(sweep.Restriction, reach);
            case SweepTypedPermanentsEffect typed:
                return !typed.PermanentTypes.Any(type => reach.CouldBePermanent(type));
            case SweepSubtypePermanentsEffect subtype:
                return !reach.CouldBePermanent(subtype.Subtype);
            case NinjutsuEffect:
                // The returned creature is an unblocked attacking creature (CR 702.49a).
                return !reach.CouldBePermanent("creature");
            case EntryLandReturnEffect:
                return !reach.CouldBePermanent("land");
            case DiedCardMoveEffect died:
                // "When enchanted / equipped creature dies, return that card ...": a creature card, to a hand or the battlefield.
                return !died.ToHand || !reach.CanBeCreature;
            case GraveyardReturnSweepEffect sweep:
                // Living Death moves creature cards and creatures; the other sweeps put cards onto the battlefield only.
                return !sweep.Id.EndsWith(nameof(GraveyardReturnSweep.LivingDeath), StringComparison.Ordinal)
                    || !reach.CanBeCreature && !reach.CouldBeCard("creature card");
            case ExileGraveyardCreaturesAndGainLifeEffect or ExileTargetGraveyardCreaturesAndGainLifeEffect:
                return !reach.CouldBeCard("creature card");

            // A library searched or looked at for a described card.
            case EntryLibrarySearchEffect search:
                return LibrarySearchCannotMoveAnOathbreaker(search, ability, reach);
            case SearchLibraryEffect search:
                return search.Destination == FetchDestination.Battlefield || !reach.AnyCard(search.Accepts);
            case PartnerSearchEffect partner:
                return !reach.IsNamed(partner.Partner);
            case SeekSubtypeEffect seek:
                return !reach.AnyCard(definition => CountSubtypePermanents.HasSubtype(definition, seek.Subtype));
            // Aether Snap moves only tokens to exile; a designated Oathbreaker is not a token.
            case RemoveAllCountersAndExileTokensEffect:
                return true;
            case RevealTakeAllEffect reveal:
                return !reveal.RestGraveyard && TopCardsPickEffect.KindMatcher(reveal.CardKind.Replace(" and ", " or ", StringComparison.Ordinal))
                    is { } taken && !reach.AnyCard(taken);
            case TopCardsPickEffect pick:
                // The rest go to the bottom or back on top (no zone change); only a picked card can move into a hand.
                return !pick.RestGraveyard && (pick.To != TopCardsPickEffect.Destination.Hand
                    || pick.CardKind is { } kind && TopCardsPickEffect.KindMatcher(kind) is { } picked && !reach.AnyCard(picked));
            case HandPickDiscardEffect pick:
                return !reach.AnyCard(definition => HandPickDiscardRequest.IsEligible(definition, pick.Filter));

            // The ability's target.
            case DestroyEffect or ExileEffect or ExileGraveyardCardWithGrantEffect or ReturnToHandEffect or ReturnSpellOrCreatureToHandEffect or FlickerEffect or ExileUntilSourceLeavesEffect or ExileIfDiesThisTurnEffect
                or DestroyWithCharacteristicFollowupEffect or DestroyWithFixedControllerDamageEffect or ReturnCreatureControllerLosesLifeEffect or ExileCreatureForControllerLifeEffect
                or ExileCreatureForFixedControllerLifeEffect or PutCreatureOnOwnersLibraryEffect or PutPermanentOnOwnersLibraryEffect
                or GraveyardTargetToLibraryTopEffect or GraveyardTargetToLibraryBottomEffect or OptionalEntryGraveyardReturnEffect
                or OptionalEntryBounceEffect:
                return TargetsCannotBeAnOathbreaker(ability, reach);
            default:
                return instruction.GetType().Name == "RemoveWithControllerTokenEffect" && TargetsCannotBeAnOathbreaker(ability, reach);
        }
    }

    /// <summary>
    /// A search by its destination and subject (EntryLibrarySearchEffect.Accepts). "Its controller may search" (Path to Exile)
    /// first exiles the ability's target; a card put on top of or third from the top of its library stays in that library.
    /// </summary>
    private static bool LibrarySearchCannotMoveAnOathbreaker(EntryLibrarySearchEffect search, ICardAbility ability, OathbreakerReach reach)
    {
        if (search.ExileTargetController && !TargetsCannotBeAnOathbreaker(ability, reach))
            return false;
        if (search.ToBattlefield || search.ToLibraryTop || search.AtomicLibraryPlacementIndex is not null)
            return true;
        return !reach.AnyCard(definition => search.Accepts(definition, null));
    }

    private static bool SweepCannotDestroyAnOathbreaker(PermanentSweepRestriction restriction, OathbreakerReach reach) => restriction switch
    {
        PermanentSweepRestriction.Creatures or PermanentSweepRestriction.UnenchantedCreatures or PermanentSweepRestriction.UncontrolledCreatures
            or PermanentSweepRestriction.GreenCreatures or PermanentSweepRestriction.CreaturesWithPowerAtLeastFour
            or PermanentSweepRestriction.CreaturesWithPowerGreaterThanTarget or PermanentSweepRestriction.BlockingOrBlockedCreatures
            or PermanentSweepRestriction.CreaturesWithoutCounters or PermanentSweepRestriction.TappedCreatures => !reach.CanBeCreature,
        PermanentSweepRestriction.Artifact => !reach.CouldBePermanent("artifact"),
        PermanentSweepRestriction.Land => !reach.CouldBePermanent("land"),
        PermanentSweepRestriction.Enchantment or PermanentSweepRestriction.NonwhiteEnchantment
            or PermanentSweepRestriction.Aura or PermanentSweepRestriction.NonAuraEnchantment
            => !reach.CouldBePermanent("enchantment"),
        PermanentSweepRestriction.NonbasicLand => !reach.CouldBePermanent("land"),
        PermanentSweepRestriction.CreatureOrLand => !reach.CouldBePermanent("creature or land"),
        PermanentSweepRestriction.ArtifactOrCreatureOrLand => !reach.CouldBePermanent("artifact, creature, or land"),
        PermanentSweepRestriction.ArtifactOrCreatureOrEnchantment => !reach.CouldBePermanent("artifact, creature, or enchantment"),
        // "... and all permanents attached to creatures": an Equipment or Aura Oathbreaker could be one.
        PermanentSweepRestriction.CreaturesAndTheirAttachments => !reach.CanBeCreature
            && !reach.Permanents.Any(form => form.Subtypes.Overlaps(["equipment", "aura", "fortification"])),
        // "except for commanders": an Oathbreaker is its owner's commander (rules page 906.14).
        PermanentSweepRestriction.NonCommanderCreaturesOrPlaneswalkers => true,
        _ => false,
    };

    /// <summary>
    /// Whether no card target of this ability can be an Oathbreaker. An instruction moves a target of its ability or of the
    /// part that carries its own targets (a reflexive trigger's "when you do" target, a modal trigger's mode), so every one of
    /// those descriptions is read; an ability without any (the instruction moves something else) is not passed.
    /// </summary>
    private static bool TargetsCannotBeAnOathbreaker(ICardAbility ability, OathbreakerReach reach)
    {
        var specs = ability.Targets.Concat(EveryInstruction(ability.Effects).SelectMany(instruction => instruction switch
        {
            ReflexiveTriggerEffect reflexive => reflexive.Targets,
            ModalTriggerModesEffect modal => modal.Modes.Select(mode => mode.Spec).OfType<ITargetSpec>(),
            _ => [],
        })).ToArray();
        return specs.Length > 0 && specs.All(spec => !TargetCouldBeAnOathbreaker(spec, reach));
    }

    private static bool TargetCouldBeAnOathbreaker(ITargetSpec spec, OathbreakerReach reach) => spec switch
    {
        PlayerTargetSpec => false,
        MultiTargetSpec multi => multi.Options.Any(option => TargetCouldBeAnOathbreaker(option, reach)),
        UpToTargetsSpec upTo => TargetCouldBeAnOathbreaker(upTo.Single, reach),
        EntryPermanentTargetSpec entry => reach.CouldBePermanent(entry.Subject),
        ArtifactCreatureOrLandTargetSpec => reach.CouldBePermanent("artifact, creature, or land"),
        BattlefieldLandTargetSpec => reach.CouldBePermanent("land"),
        TargetSpec single => DescribedTargetCouldBeAnOathbreaker(single.Describe(), reach),
        _ => true,
    };

    // "target creature", "2 x target land", "another target creature you control", "target creature card in your graveyard".
    [GeneratedRegex(@"\A(?:\d+ x )?(?:another )?target (?<subject>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex DescribedTarget();

    private static bool DescribedTargetCouldBeAnOathbreaker(string description, OathbreakerReach reach)
    {
        if (DescribedTarget().Match(description.Trim()) is not { Success: true } match) return true;
        var subject = match.Groups["subject"].Value;
        return subject.Contains(" card", StringComparison.Ordinal) || subject.Contains("spell", StringComparison.Ordinal)
            ? reach.CouldBeCard(subject) : reach.CouldBePermanent(subject);
    }
}
