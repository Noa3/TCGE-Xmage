// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;
using TCGEngine.Games.Magic;

namespace TCGEngine.Bots;

/// <summary>The broad game plan a deck list asks for.</summary>
public enum MagicDeckPlanKind
{
    /// <summary>Many cheap or hasty creatures: deal damage early, trade when ahead in the race.</summary>
    Aggro,

    /// <summary>Creatures and spells in balance: the default judgement.</summary>
    Midrange,

    /// <summary>Counters, removal and card draw around few creatures: answer, block, win late.</summary>
    Control,
}

/// <summary>
/// A seat's own deck list, read through the registered recipes of its cards.
/// </summary>
/// <remarks>
/// Every count is per copy and comes from the card pool's own spell recipes and printed
/// characteristics, never from a name or a fragment of rules text. Unknown ids are ignored.
/// </remarks>
/// <param name="Kind">The plan the counts below add up to (<see cref="Classify"/>).</param>
/// <param name="Cards">Every resolved card of the list.</param>
/// <param name="Lands">Lands.</param>
/// <param name="Creatures">Creature cards.</param>
/// <param name="AverageCreatureManaValue">Mean mana value of the creature cards (0 without creatures).</param>
/// <param name="Haste">Creature cards with haste.</param>
/// <param name="Counters">Registered plain counterspells.</param>
/// <param name="Removal">Registered single-target destroy / exile / bounce spells.</param>
/// <param name="Burn">Registered plain positive damage spells.</param>
/// <param name="Draw">Spells whose recipe draws cards for their controller (cantrips included).</param>
/// <param name="Pump">Registered plain positive creature pump spells.</param>
/// <param name="LifeGain">Spells whose recipe gains their controller life.</param>
public sealed record MagicDeckPlan(MagicDeckPlanKind Kind, int Cards, int Lands, int Creatures, double AverageCreatureManaValue,
    int Haste, int Counters, int Removal, int Burn, int Draw, int Pump, int LifeGain)
{
    // A deck is a control deck when at least this share of its spells answers or draws instead of
    // threatening (BlueCounter: 18 of 36; BlackDraw: 16 of 36 but with 20 creatures), and its
    // creatures are less than half of its spells.
    private const double ControlSpellShare = 0.45;
    private const double ControlMaxCreatureShare = 0.5;
    // An aggro deck is mostly creatures (RedHaste 36 of 36, WhiteLifegain 20 of 36) that are cheap
    // (mean mana value up to two) or largely hasty (at least a quarter of them).
    private const double AggroMinCreatureShare = 0.55;
    private const double AggroCheapCurve = 2.2;
    private const double AggroHasteShare = 0.25;

    /// <summary>The plan of a list, from the counts of its cards.</summary>
    public static MagicDeckPlanKind Classify(int spells, int creatures, double averageCreatureManaValue, int haste,
        int counters, int removal, int draw)
    {
        if (spells <= 0) return MagicDeckPlanKind.Midrange;
        var answers = counters + removal + draw;
        if (counters > 0 && answers >= ControlSpellShare * spells && creatures < ControlMaxCreatureShare * spells)
            return MagicDeckPlanKind.Control;
        if (creatures >= AggroMinCreatureShare * spells
            && (averageCreatureManaValue <= AggroCheapCurve || haste >= AggroHasteShare * creatures))
            return MagicDeckPlanKind.Aggro;
        return MagicDeckPlanKind.Midrange;
    }
}

/// <summary>
/// Hard's own-deck plan: the seat's deck list, classified once when the drivers hand it over.
/// </summary>
/// <remarks>
/// Only <see cref="BotDifficulty.Hard"/> reads the plan (<see cref="PlaysOwnDeckPlan"/>); Casual and
/// Normal store the list and play exactly as they would without it. Without a list Hard plays as it
/// did before the plan existed: every plan-dependent branch requires <see cref="OwnDeckPlan"/>.
/// </remarks>
public sealed partial class HeuristicMagicBot : IOwnDeckAwareBot
{
    private MagicDeckPlan? _ownDeckPlan;

    /// <summary>The classified own deck list, or null when no driver handed one over.</summary>
    public MagicDeckPlan? OwnDeckPlan => _ownDeckPlan;

    /// <summary>
    /// Whether this level plays the own-deck plan and the instant timing that comes with it.
    /// </summary>
    /// <remarks>Hard and Ultra (which plays Hard), and only once a list is known.</remarks>
    private bool PlaysOwnDeckPlan => PlaysHard && _ownDeckPlan is not null;

    /// <inheritdoc />
    public void UseOwnDeck(IReadOnlyList<string> cardIds)
    {
        ArgumentNullException.ThrowIfNull(cardIds);
        _ownDeckPlan = ClassifyDeck(cardIds);
    }

    /// <summary>Reads a list through the planning pool's registered recipes.</summary>
    public MagicDeckPlan ClassifyDeck(IReadOnlyList<string> cardIds)
    {
        ArgumentNullException.ThrowIfNull(cardIds);
        int cards = 0, lands = 0, creatures = 0, haste = 0, counters = 0, removal = 0, burn = 0, draw = 0, pump = 0, life = 0;
        var creatureManaValue = 0;
        var known = new Dictionary<string, CardDefinition?>(StringComparer.Ordinal);
        foreach (var id in cardIds)
        {
            if (id is null) continue;
            if (!known.TryGetValue(id, out var definition)) known[id] = definition = _planningPool.Find(id);
            if (definition is null) continue;
            cards++;
            if (definition.HasType(MagicCardTypes.Land)) { lands++; continue; }
            if (definition.HasType(MagicCardTypes.Creature))
            {
                creatures++;
                creatureManaValue += definition.ManaValue + definition.ManaColors.Count;
                if (definition.HasKeyword(MagicKeywords.Haste)) haste++;
                continue;
            }
            if (IsPlainCounter(definition)) counters++;
            else if (HardHarmfulCreatureSpell(definition)) removal++;
            else if (IsPlainPositiveDamageRecipe(definition)) burn++;
            else if (IsPlainPositiveStatRecipe(definition)) pump++;
            if (PlanDrawSpell(definition)) draw++;
            if (PlanLifeGainSpell(definition)) life++;
        }
        var spells = cards - lands;
        var average = creatures == 0 ? 0 : (double)creatureManaValue / creatures;
        var kind = MagicDeckPlan.Classify(spells, creatures, average, haste, counters, removal + burn, draw);
        return new MagicDeckPlan(kind, cards, lands, creatures, average, haste, counters, removal, burn, draw, pump, life);
    }

    /// <summary>A registered spell that draws its controller at least one card and harms nobody it targets.</summary>
    private bool PlanDrawSpell(CardDefinition definition)
    {
        if (!_planningPool.HasSpell(definition.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(definition);
        return recipe.Effects.Any(effect => effect is DrawCardsEffect { Count: > 0, Who: null } or DrawEachPlayerEffect)
            || TargetPlayerDrawPlan(definition).Count > 0;
    }

    /// <summary>A registered spell that gains its controller a fixed positive amount of life.</summary>
    private bool PlanLifeGainSpell(CardDefinition definition)
    {
        if (!_planningPool.HasSpell(definition.Id)) return false;
        var recipe = _planningPool.AsSpellAbility(definition);
        return recipe.Effects.Any(effect => effect is ChangeLifeEffect { Value: StaticValue { Value: > 0 }, Who: null });
    }
}
