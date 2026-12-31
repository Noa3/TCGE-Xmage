// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Exact printed sacrifice-for-damage programs with independent cost and target selections.</summary>
internal static class AdditionalSacrificeDamageRecipe
{
    private const string FieryConclusion = "Fiery Conclusion";
    private const string Artillerize = "Artillerize";
    private const string CollateralDamage = "Collateral Damage";
    private const string RecklessAbandon = "Reckless Abandon";
    private const string ShrapnelBlast = "Shrapnel Blast";
    private const string ImprovisedClub = "Improvised Club";
    private const string Heartfire = "Heartfire";
    private const string Fling = "Fling";
    private const string Thud = "Thud";
    private const string FinalStrike = "Final Strike";
    private const string PyrrhicBlast = "Pyrrhic Blast";
    private const string RiteOfConsumption = "Rite of Consumption";
    private static readonly IReadOnlyList<MagicColors> Red = Array.AsReadOnly(new[] { MagicColors.Red });
    private static readonly IReadOnlyList<MagicColors> Black = Array.AsReadOnly(new[] { MagicColors.Black });
    private static readonly IReadOnlyList<MagicColors> TwoBlack = Array.AsReadOnly(new[] { MagicColors.Black, MagicColors.Black });
    private static readonly IReadOnlyList<ITargetSpec> Creature = Array.AsReadOnly<ITargetSpec>([MagicTargets.Creature]);
    private static readonly IReadOnlyList<ITargetSpec> AnyTarget = Array.AsReadOnly<ITargetSpec>([MagicTargets.DamageTarget]);
    private static readonly IReadOnlyList<ITargetSpec> Opponent = Array.AsReadOnly<ITargetSpec>([new PlayerTargetSpec(opponentsOnly: true)]);
    private static readonly IReadOnlyList<ITargetSpec> PlayerOrPlaneswalker =
        Array.AsReadOnly<ITargetSpec>([new DamageTargetSpec { PlaneswalkersOnly = true }]);
    private static readonly DrawCardsEffect DrawOne = new(1);

    private enum SacrificeDomain { Creature, Artifact, ArtifactOrCreature, CreatureOrPlaneswalker }
    private enum DamageDomain { AnyTarget, Creature, Opponent, PlayerOrPlaneswalker }

    private sealed record Program(string Type, int Generic, int? Amount, SacrificeDomain Domain,
        DamageDomain Target = DamageDomain.AnyTarget, IReadOnlyList<MagicColors>? Colors = null,
        bool Draw = false, bool GainDealtLife = false)
    {
        public IEffect Damage { get; } = Amount is { } fixedDamage
            ? new DamageTargetEffect(fixedDamage) : new CastingSacrificePowerDamageEffect(GainDealtLife);
        public MagicMana.ManaCost Price => new(Generic, Colors ?? Red);
        public string PrintedCost => Price.Describe();
        public IReadOnlyList<ITargetSpec> Targets => Target switch
        {
            DamageDomain.Creature => Creature,
            DamageDomain.Opponent => Opponent,
            DamageDomain.PlayerOrPlaneswalker => PlayerOrPlaneswalker,
            _ => AnyTarget,
        };
        public IReadOnlyList<IEffect> Effects => Draw ? [Damage, DrawOne] : [Damage];
        public string SacrificeText => Domain switch
        {
            SacrificeDomain.Creature => "a creature",
            SacrificeDomain.Artifact => "an artifact",
            SacrificeDomain.ArtifactOrCreature => "an artifact or creature",
            SacrificeDomain.CreatureOrPlaneswalker => "a creature or planeswalker",
            _ => throw new ArgumentOutOfRangeException(nameof(Domain)),
        };
    }

    private static readonly IReadOnlyDictionary<string, Program> Programs = new Dictionary<string, Program>(StringComparer.Ordinal)
    {
        [FieryConclusion] = new(MagicCardTypes.Instant, 1, 5, SacrificeDomain.Creature, DamageDomain.Creature),
        [Artillerize] = new(MagicCardTypes.Instant, 3, 5, SacrificeDomain.ArtifactOrCreature),
        [CollateralDamage] = new(MagicCardTypes.Instant, 0, 3, SacrificeDomain.Creature),
        [RecklessAbandon] = new(MagicCardTypes.Sorcery, 0, 4, SacrificeDomain.Creature),
        [ShrapnelBlast] = new(MagicCardTypes.Instant, 1, 5, SacrificeDomain.Artifact),
        [ImprovisedClub] = new(MagicCardTypes.Instant, 1, 4, SacrificeDomain.ArtifactOrCreature),
        [Heartfire] = new(MagicCardTypes.Instant, 1, 4, SacrificeDomain.CreatureOrPlaneswalker),
        [Fling] = new(MagicCardTypes.Instant, 1, null, SacrificeDomain.Creature),
        [Thud] = new(MagicCardTypes.Sorcery, 0, null, SacrificeDomain.Creature),
        [FinalStrike] = new(MagicCardTypes.Sorcery, 2, null, SacrificeDomain.Creature, DamageDomain.Opponent, TwoBlack),
        [PyrrhicBlast] = new(MagicCardTypes.Instant, 3, null, SacrificeDomain.Creature, Draw: true),
        [RiteOfConsumption] = new(MagicCardTypes.Sorcery, 1, null, SacrificeDomain.Creature,
            DamageDomain.PlayerOrPlaneswalker, Black, GainDealtLife: true),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);
    internal static bool UsesSacrificedPower(string name) => Programs.TryGetValue(name, out var program) && program.Amount is null;
    internal static bool IsPowerDrawProgram(ICardAbility ability) => ability.Effects is [var damage, var draw]
        && ReferenceEquals(damage, Programs[PyrrhicBlast].Damage) && ReferenceEquals(draw, DrawOne);

    internal static bool AcceptsSacrificeTypes(string name, IReadOnlyList<string> types)
    {
        if (!Programs.TryGetValue(name, out var program)) return false;
        return (program.Domain is SacrificeDomain.Creature or SacrificeDomain.ArtifactOrCreature or SacrificeDomain.CreatureOrPlaneswalker)
            && Has(MagicCardTypes.Creature)
            || (program.Domain is SacrificeDomain.Artifact or SacrificeDomain.ArtifactOrCreature) && Has(MagicCardTypes.Artifact)
            || program.Domain == SacrificeDomain.CreatureOrPlaneswalker && Has(MagicCardTypes.Planeswalker);

        bool Has(string type) => types.Contains(type, StringComparer.OrdinalIgnoreCase);
    }

    private static bool MatchesPrinting(Program program, string name, string id, string set, string number, string oracle)
    {
        var baseId = XmageCard.Slug(name) + "|" + XmageCard.Slug(set);
        if (id != ((name, set, number) == (Fling, "WPN Gateway", "69") ? baseId + "#1" : baseId)) return false;
        var subject = (name, set, number) switch
        {
            (FieryConclusion, "Magic Origins", "144") or (FieryConclusion, "Planechase 2012", "42")
                or (FieryConclusion, "Ravnica: City of Guilds", "122") or (FieryConclusion, "Planechase Anthology", "42")
                or (Artillerize, "New Phyrexia", "79") or (CollateralDamage, "Fate Reforged", "95")
                or (RecklessAbandon, "Duel Decks: Speed vs. Cunning", "20") or (RecklessAbandon, "Urza's Destiny", "94")
                or (ShrapnelBlast, "Friday Night Magic", "103") or (ShrapnelBlast, "Magic 2015", "161")
                or (ShrapnelBlast, "Mirrodin", "106") or (ShrapnelBlast, "Modern Masters", "129")
                or (Fling, "Dark Ascension", "90") or (Fling, "Magic 2011", "139") or (Fling, "Magic 2012", "134")
                or (Fling, "Planechase 2012", "44") or (Fling, "Stronghold", "82") or (Fling, "WPN Gateway", "50" or "69")
                or (Fling, "Arena League", "30") or (Fling, "Amonkhet", "132") or (Fling, "Planechase Anthology", "44")
                or (FinalStrike, "Portal", "16") => name,
            (FieryConclusion, "Jumpstart 2022", "530") or (CollateralDamage, "Jumpstart", "305")
                or (ImprovisedClub, "The Lord of the Rings: Tales of Middle-earth", "137") or (ImprovisedClub, "The Hobbit Eternal", "197")
                or (Heartfire, "War of the Spark", "131") or (Heartfire, "Jumpstart", "333")
                or (Fling, "Throne of Eldraine", "126") or (Fling, "Jumpstart", "320") or (Fling, "Foundations Jumpstart", "553")
                or (Thud, "Core Set 2019", "163") or (PyrrhicBlast, "The Brothers' War", "148")
                or (RiteOfConsumption, "Shadowmoor", "76") => "this spell",
            _ => null,
        };
        if (subject is null) return false;
        var target = program.Target switch
        {
            DamageDomain.Creature => "target creature",
            DamageDomain.PlayerOrPlaneswalker => "target player or planeswalker",
            _ => "any target",
        };
        var damage = program.Amount is { } amount ? FormattableString.Invariant($"{amount} damage")
            : "damage equal to the sacrificed creature's power";
        var sentence = program.Target == DamageDomain.Opponent
            ? $"{name} deals damage to target opponent equal to the sacrificed creature's power."
            : $"{name} deals {damage} to {target}.";
        var tail = program.Draw ? " Draw a card." : program.GainDealtLife ? " You gain life equal to the damage dealt this way." : "";
        // The bundled SHM #76 row has the printed target text; Oracle includes planeswalkers.
        return oracle == $"As an additional cost to cast {subject}, sacrifice {program.SacrificeText}.${sentence}{tail}"
            || name == RiteOfConsumption && oracle == $"As an additional cost to cast {name}, sacrifice a creature.${name} deals {damage} to target player.{tail}";
    }

    private static Program? MatchingProgram(CardDefinition definition) => Programs.TryGetValue(definition.Name, out var program)
        && MatchesPrinting(program, definition.Name, definition.Id, definition.SetCode, definition.CollectorNumber, definition.OracleText)
        && definition.PrintedManaCost == program.PrintedCost && definition.ManaValue == program.Generic
        && definition.ManaColors.Count == program.Price.Colors.Count
        && definition.ManaColors.Zip(program.Price.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        && definition.Types is [var type] && type == program.Type
        && definition.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && definition.Keywords.Count == 0 && definition.RulesText == definition.OracleText ? program : null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card) => new([], Programs.TryGetValue(card.Name, out var program)
        && MatchesPrinting(program, card.Name, card.Id, card.SetName, card.CollectorNumber, card.OracleText) && card.ManaCost == program.PrintedCost
        && card.Types is [var type] && type == program.Type && string.IsNullOrEmpty(card.Power) && string.IsNullOrEmpty(card.Toughness)
            ? [] : [card.OracleText], []);

    internal static ICardAbility? ReadSpell(CardDefinition definition) => MatchingProgram(definition) is { } program
        ? new ActivatedAbility(definition.Id + ":spell", "Cast " + definition.Name,
            [new MagicManaCost(program.Price), new SacrificeCost(1)], program.Targets, program.Effects, definition.OracleText)
        : null;

    private static bool MatchesPrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);

    private static bool Supports(CardDefinition definition, ICardAbility? ability, Program program) =>
        ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Costs: [MagicManaCost mana, SacrificeCost { Count: 1 }] }
        && ability.Id == definition.Id + ":spell" && ability.Text == definition.OracleText
        && ability.Targets.SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && (program.Draw ? IsPowerDrawProgram(ability) : ability.Effects is [var effect] && ReferenceEquals(effect, program.Damage))
        && MatchesPrice(mana.Cost, program.Price);

    internal static bool Supports(CardDefinition definition, ICardAbility? ability) =>
        MatchingProgram(definition) is { } program && Supports(definition, ability, program);

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        MatchingProgram(definition) is { } program && Supports(definition, pool.SpellEntryOf(definition.Id), program)
        && pool.GetTargetSpecs(definition).SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && MatchesPrice(pool.GetManaCost(definition), program.Price)
        && pool.GetAbilities(definition).Count == 0 && MagicCardPool.StaticEffectsOf(definition).Count == 0;
}

/// <summary>Module-owned damage instruction consuming the power captured when the creature was sacrificed.</summary>
internal sealed record CastingSacrificePowerDamageEffect(bool GainDealtLife) : IEffect
{
    public string Id => GainDealtLife ? "damage:casting-sacrifice-power:gain-life" : "damage:casting-sacrifice-power";
    public string Describe() => "deal damage equal to the sacrificed creature's power"
        + (GainDealtLife ? ", then gain life equal to the damage dealt" : "");

    internal void Resolve(EffectContext context, int paidPower)
    {
        var dealt = new DamageTargetEffect(paidPower).Deal(context);
        // The gain uses the damage result, not the raw power or the number of loyalty counters removed.
        if (GainDealtLife) MagicRules.GainDamageLife(context.State, context.Runtime, context.Controller, dealt);
    }
}
