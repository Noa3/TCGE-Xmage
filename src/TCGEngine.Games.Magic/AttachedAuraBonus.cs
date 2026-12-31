// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// What the Auras and Equipment attached to a permanent do to it right now.
/// </summary>
/// <remarks>
/// <para>
/// One rule for every card that prints "Enchanted creature gets ..." - 123 distinct cards in the 82
/// decks, in 43 of them. Read per card it would be forty-three separate stat readers, each with its
/// own idea of what "gets" means and its own way of getting the host wrong.
/// </para>
/// <para>
/// <para>
/// Asked of the board on every question rather than stamped onto the creature when the Aura
/// arrives, for the same reason Coat of Arms is asked rather than stamped: the number changes when
/// an Aura is removed, when a host leaves, and when a second Aura attaches. A bonus written at the
/// moment of attachment is a number that describes a board that no longer exists.
/// </para>
/// <para>
/// <para>
/// Goes through <see cref="CardInstance.AttachedTo"/> and through nothing else. An Aura that is on
/// the battlefield with no host contributes nothing, which is what CR 704.5f says after the host is
/// gone - and a card that reached for its own remembered target instead would keep buffing a creature
/// that no longer has an Aura on it.
/// </para>
/// </remarks>
public static class AttachedAuraBonus
{
    /// <summary>
    /// The power the Auras and Equipment attached to a permanent add right now.
    /// </summary>
    /// <remarks>
    /// A negative bonus is a real one. "Enchanted creature gets -1/-0" is Animate Dead and Gloom
    /// Surgeon, and clamping the sum at zero would turn a debuff into a no-op - which is a strictly
    /// better card than the one anybody owns, and in the other direction.
    /// </remarks>
    public static int PowerFor(MatchState state, CardInstanceId permanent) =>
        (int)Math.Clamp(PowerSumFor(state, permanent), int.MinValue, int.MaxValue);

    // Keep the full sum for the authoritative stat fold: other modifier groups
    // can cancel it before the final public Int32 result is bounded.
    internal static decimal PowerSumFor(MatchState state, CardInstanceId permanent) =>
        BonusFor(state, permanent, toughness: false);

    /// <summary>The toughness, on the same terms as <see cref="PowerFor"/>.</summary>
    /// <remarks>
    /// The toughness sum is not the power sum. It returned <see cref="PowerFor"/> directly, which is
    /// right only for the cards that happen to print the same number twice ("+2/+2") and wrong for
    /// every other one: Holy Strength's "gets +1/+2" gave +1 toughness because the power bonus was
    /// handed back for it.
    /// </remarks>
    public static int ToughnessFor(MatchState state, CardInstanceId permanent) =>
        (int)Math.Clamp(ToughnessSumFor(state, permanent), int.MinValue, int.MaxValue);

    internal static decimal ToughnessSumFor(MatchState state, CardInstanceId permanent) =>
        BonusFor(state, permanent, toughness: true);

    /// <summary>The bonus the attached Auras and Equipment give one stat right now.</summary>
    private static decimal BonusFor(MatchState state, CardInstanceId permanent, bool toughness)
    {
        if (state is null || !permanent.IsValid)
            return 0;

        decimal total = 0;

        foreach (var attached in AttachedTo(state, permanent))
        {
            // CR 708.2/708.2a: the concealed source does not retain its printed static text.
            // Keep the physical relationship intact for other consumers and ordinary SBA cleanup.
            if (attached.IsFaceDown) continue;
            var def = state.Cards.GetDefinition(attached.Id);

            if (MagicRules.ActiveBestowAttachment(state, attached) is { } bestow)
                total += toughness ? bestow.AttachedStats.Toughness : bestow.AttachedStats.Power;

            if (GenericAura.Of(def) is { } generic)
            {
                total += toughness ? generic.Toughness : generic.Power;
                // Conditional "gets ... as long as ..." grants (Kamahl's Desire, Favorable Destiny).
                if (state.Cards.TryGet(permanent) is { } hostCard)
                    foreach (var grant in generic.ConditionalGrants)
                        if (GenericAura.ConditionHolds(state, hostCard, attached, grant.Condition))
                            total += toughness ? grant.Toughness : grant.Power;
            }
            else
                foreach (var bonus in MagicCardPool.StaticEffectsOf(def).OfType<AuraStatBonus>())
                    total += toughness ? bonus.Toughness : bonus.Power;
            if (CountedAuraRecipe.ReadModifier(def) is { } counted && AuraAttachment.HasLegalHost(state, attached))
                total += counted.Amount(state, attached, permanent, toughness);
            // "Equipped creature gets +1/+0 for each artifact you control."
            if (EquipmentAttachment.IsEquipment(def) && EquipmentAttachment.Read(def) is { } equipmentRules)
            {
                if (equipmentRules.Counted is { } perCount)
                    total += (toughness ? perCount.Toughness : perCount.Power) * (decimal)perCount.Count(state, attached);
                if (equipmentRules.Conditional.Count > 0 && state.Cards.TryGet(attached.Id) is { } equipmentCard
                    && EquipmentAttachment.ActiveRules(state, equipmentCard, permanent) is { } active)
                    total += toughness ? active.Toughness - equipmentRules.Toughness : active.Power - equipmentRules.Power;
            }
        }

        return total;
    }

    /// <summary>
    /// The permanents on the battlefield that are attached to this one, in instance order.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ordered by instance id, so the same board always produces the same sum. A snapshot restored
    /// after a reordering would otherwise produce a different power for the same position, and a
    /// replay of the rolled-back line would not match the replay of the original - which is the whole
    /// reason a rollback is authoritative rather than cosmetic.
    /// </para>
    /// <para>
    /// Skips an attachment whose host is gone. CR 303.4c and 704.5m send an Aura to its owner's
    /// graveyard when its host leaves, and a window exists between the two events in which the Aura
    /// is still on the battlefield and its host is not. Reading it as a bonus there would buff
    /// nothing and hide the state-based action that is about to fire.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<CardInstance> AttachedTo(MatchState state, CardInstanceId permanent)
    {
        if (state is null || !permanent.IsValid)
            return Array.Empty<CardInstance>();

        return state.Battlefields
            .Where(c => c.AttachedTo is { } host && host == permanent)
            .OrderBy(c => c.Id.Value)
            .ToList();
    }
}

/// <summary>
/// One "Enchanted creature gets +P/+T" line, attached to the Aura that printed it.
/// </summary>
/// <remarks>
/// <para>
/// A value, not a parser. The reader that produces it decides what "gets" means once, and this
/// carries the two numbers to every host that has the Aura attached - which is the point of putting
/// it here rather than in the effect that reads the text.
/// </para>
/// <para>
/// Both numbers travel together because every card that prints them prints them together, and
/// "Enchanted creature gets +2/+2, has vigilance, and can't attack you" is one sentence with three
/// clauses. Splitting them would invite a card that prints them apart to be read as neither.
/// </para>
/// </remarks>
public sealed class AuraStatBonus : EffectComponent
{
    public AuraStatBonus(int power, int toughness)
    {
        Power = power;
        Toughness = toughness;
    }

    /// <summary>The printed power change. May be negative.</summary>
    public int Power { get; }

    /// <summary>The printed toughness change. May be negative.</summary>
    public int Toughness { get; }

    public override string Id => $"aura_stats:{Power}/{Toughness}";

    public override string Describe() =>
        Power == 0 && Toughness == 0
            ? "enchanted creature is affected by this"
            : $"enchanted creature gets {(Power >= 0 ? "+" : string.Empty)}{Power}"
              + $"/{(Toughness >= 0 ? "+" : string.Empty)}{Toughness}";

    public override void Resolve(EffectContext ctx)
    {
        // Nothing to do when this resolves. The bonus is not an event: it is true of the board from
        // the moment the Aura is attached until it is not, and applying it as an effect would mean
        // applying it once and never taking it back.
        //
        // Said out loud, because an effect that deliberately does nothing is otherwise a card that
        // looks like it was read and was not honoured.
        ctx.Log("The bonus follows the Aura and is not applied by resolving.");
    }
}
