// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A bonus every creature gets from a permanent that is on the battlefield, counted from the board as
/// it is right now.
/// </summary>
/// <remarks>
/// <para>
/// Coat of Arms: "Each creature gets +1/+1 for each other creature on the battlefield that shares at
/// least one creature type with it." In 8 of the 82 real decks, and the reason this is a live
/// calculation and not a bonus written onto each creature when the artifact enters the battlefield:
/// the number changes whenever a creature dies, and a version that stamped the bonus once would be
/// wrong from the first combat onwards.
/// </para>
/// <para>
/// Computed on demand, per creature, because the printed number is per creature and not a board
/// total - two Goblin Warriors and a Goblin Shaman give each of the three +2/+2, and a single total
/// would give all three the same wrong number.
/// </para>
/// <para>
/// An effect rather than a property, so the same shape serves a card that gives the bonus to its
/// controller's creatures only, and one that takes it away when it leaves. The board is the input and
/// the board is the answer; there is nothing on the permanent that could go stale.
/// </para>
/// </remarks>
public sealed class SharedCreatureTypeStatBonus : EffectComponent
{
    public SharedCreatureTypeStatBonus(int perPartner)
    {
        PerPartner = perPartner;
    }

    /// <summary>How much each partner contributes.</summary>
    public int PerPartner { get; }

    public override string Id => $"shared_type_bonus:{PerPartner}";

    public override string Describe() => $"each creature gets +{PerPartner}/+{PerPartner} for each creature sharing a creature type with it";

    public override void Resolve(EffectContext ctx)
    {
        // Nothing to do when this resolves. The bonus is not an event - it is a statement about the
        // board that is true from the moment the permanent is there until it is not, and applying it
        // as an effect would mean applying it once and never taking it back.
        //
        // Said out loud, because an effect that deliberately does nothing is otherwise a card that
        // looks like it was read and was not honoured.
        ctx.Log("The bonus applies to the board as it stands, and is not applied by resolving.");
    }

    /// <summary>
    /// The power a creature has from every such permanent on the battlefield right now.
    /// </summary>
    /// <remarks>
    /// Asked per creature, every time a creature's power is read. Cheap enough to be worth not
    /// caching, and the alternative - a cached total - is the bug this class exists to avoid.
    /// </remarks>
    public int PowerFor(MatchState state, CardInstanceId creature) => BoardBonusFor(state, creature);

    // Aggregate each physical source once. Public helpers retain their existing board-wide meaning.
    internal static int BoardBonusFor(MatchState state, CardInstanceId creature)
    {
        var card = state.Cards.TryGet(creature);

        if (card is null || card.Zone.Kind != ZoneKind.Battlefield)
            return 0;

        var total = 0;
        int? partnerCount = null;

        foreach (var source in state.Battlefields)
        {
            // A concealed source cannot contribute its underlying printed static ability.
            if (source.IsFaceDown || !CardTypes.Has(state, source.DefinitionId, MagicCardTypes.Artifact))
                continue;

            var def = state.Cards.GetDefinition(source.Id);

            foreach (var bonus in MagicCardPool.StaticEffectsOf(def).OfType<SharedCreatureTypeStatBonus>())
            {
                // The partner set is source-independent within this read, but never cache across reads.
                partnerCount ??= new SharedCreatureTypePartners(creature).Partners(state).Count;

                if (partnerCount.Value > 0)
                    total += bonus.PerPartner * partnerCount.Value;
            }
        }

        return total;
    }

    /// <summary>The toughness a creature has from every such permanent, on the same terms as above.</summary>
    public int ToughnessFor(MatchState state, CardInstanceId creature) => PowerFor(state, creature);
}
