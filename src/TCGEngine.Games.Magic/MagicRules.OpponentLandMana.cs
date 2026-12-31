// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    /// <summary>
    /// CR 106.7: costs are irrelevant to possible production. Dependency-only land cycles
    /// start empty and acquire colors only from real production, never from each other.
    /// Null means a reachable production program has no verified interpretation.
    /// </summary>
    public static IReadOnlyList<MagicColors>? OpponentLandManaColors(MatchState state, PlayerId player,
        Func<PlayerId, IReadOnlyList<PlayerId>> opponents)
        => LandManaProductionTypes(state, player, opponents, controlled: false)
            ?.Where(type => type != MagicColors.Colorless).ToArray();

    public static IReadOnlyList<MagicColors>? ControlledLandManaTypes(MatchState state, PlayerId player,
        Func<PlayerId, IReadOnlyList<PlayerId>> opponents)
        => LandManaProductionTypes(state, player, opponents, controlled: true);

    private static IReadOnlyList<MagicColors>? LandManaProductionTypes(MatchState state, PlayerId player,
        Func<PlayerId, IReadOnlyList<PlayerId>> opponents, bool controlled)
    {
        var lands = state.Battlefields.Where(card => IsCurrentLand(state, card)).ToArray();
        var opposing = controlled ? Array.Empty<PlayerId>() : opponents(player);
        var roots = lands.Where(land => controlled ? land.Controller == player : opposing.Contains(land.Controller)).Select(land => land.Id).ToArray();
        // No root means no production dependency can contribute; do not inspect unrelated programs.
        if (roots.Length == 0) return Array.Empty<MagicColors>();
        var colors = lands.ToDictionary(card => card.Id, _ => new HashSet<MagicColors>());
        var dependencies = lands.ToDictionary(card => card.Id,
            _ => new HashSet<(CardInstanceId Target, bool ColoredOnly)>());
        var unknown = new HashSet<CardInstanceId>();
        var added = ReadAddedLandTypes(state);
        Dictionary<(PlayerId Controller, bool BasicOnly), int>? swampCounts = null;
        int? locusCount = null;
        foreach (var land in lands)
        {
            var definition = state.Cards.GetDefinition(land.Id);
            var current = LandTypesOf(state, land, added);
            for (var index = 0; index < IntrinsicLandTypes.Length; index++)
            {
                var entry = IntrinsicLandTypes[index];
                if (current.HasBasic(definition, index))
                    colors[land.Id].Add(entry.Color);
            }
            if (current.Replaced) continue;
            foreach (var ability in definition.Abilities.Where(ability => ability is ActivatedAbility or TriggeredAbility))
            {
                // Activation permissions do not change what an ability would produce if it resolved.
                // Resolve-time conditions must remain explicit effect programs, never inferred here.
                var leaves = ManaProductionLeaves(ability.Effects).ToArray();
                var producers = leaves.Where(effect => effect is AddManaEffect or AddManaOfEitherEffect
                    or AddAnyManaEffect or AddCommanderIdentityManaEffect or AddOpponentLandManaEffect or AddControlledLandManaTypeEffect
                    or PainManaEffect or AddHybridFilterManaEffect or DepletionManaEffect or AddIceAgeDepletionManaEffect
                    or AddNextUntapRestrictedManaEffect or AddManaPerControlledSwampEffect or AddUrzaTronManaEffect
                    or AddManaPerLocusEffect or AddChosenTypeManaEffect).ToArray();
                // CR 106.7 is not limited to abilities flagged as mana. These resolve-time programs
                // need an interpretation before they can define an empty set, even on an ordinary
                // activation or trigger. Trigger conditions/branching are not inferred by this graph.
                var unresolved = leaves.Any(effect => effect is ConditionalEffect or CoinFlipEffect or ScaledManaEffect);
                var triggerProduction = ability is TriggeredAbility && producers.Length > 0;
                // A plain draw or the Mine's exact post-production sacrifice cannot alter this output.
                // Other unrecognized leaves and a mana flag without production stay refused.
                var unsupportedMana = ability is ActivatedAbility { IsManaAbility: true } mana
                    && !MiningAndChargeLandRecipe.IsMiningMana(mana)
                    && (producers.Length == 0 || leaves.Except(producers).Any(effect => effect is not DrawCardsEffect));
                if (unresolved || triggerProduction || unsupportedMana)
                { unknown.Add(land.Id); continue; }
                foreach (var effect in producers)
                {
                    switch (effect)
                    {
                        case AddManaEffect fixedMana when fixedMana.Amount > 0:
                            colors[land.Id].Add(fixedMana.Color); break;
                        case AddUrzaTronManaEffect:
                            colors[land.Id].Add(MagicColors.Colorless); break;
                        case AddManaPerLocusEffect:
                            locusCount ??= CountBattlefieldLoci.Count(state);
                            if (locusCount > 0) colors[land.Id].Add(MagicColors.Colorless);
                            break;
                        case AddManaOfEitherEffect either:
                            colors[land.Id].UnionWith(new[] { either.First, either.Second }); break;
                        case PainManaEffect pain:
                            colors[land.Id].UnionWith(pain.Choices); break;
                        case AddHybridFilterManaEffect filter:
                            colors[land.Id].UnionWith(new[] { filter.Cost.First, filter.Cost.Second }); break;
                        case DepletionManaEffect depletion:
                            colors[land.Id].Add(depletion.Color); break;
                        case AddIceAgeDepletionManaEffect iceAge:
                            colors[land.Id].UnionWith(new[] { iceAge.First, iceAge.Second }); break;
                        case AddNextUntapRestrictedManaEffect skip:
                            colors[land.Id].UnionWith(new[] { skip.First, skip.Second }); break;
                        case AddManaPerControlledSwampEffect swamps:
                            // Ignore payment and tap availability, but zero output defines no type.
                            swampCounts ??= new();
                            var key = (land.Controller, swamps.BasicOnly);
                            if (!swampCounts.TryGetValue(key, out var amount))
                                swampCounts[key] = amount = swamps.Amount(state, land.Controller);
                            if (amount > 0) colors[land.Id].Add(MagicColors.Black);
                            break;
                        case AddAnyManaEffect listed:
                            colors[land.Id].UnionWith(listed.Choices); break;
                        case AddChosenTypeManaEffect:
                            colors[land.Id].UnionWith(AddAnyManaEffect.AllColours); break;
                        case AddCommanderIdentityManaEffect:
                            if (!CommanderManaIdentity.IsKnown(state, land.Controller)) unknown.Add(land.Id);
                            else colors[land.Id].UnionWith(CommanderManaIdentity.Colors(state, land.Controller));
                            break;
                        case AddOpponentLandManaEffect:
                            var enemies = opponents(land.Controller);
                            dependencies[land.Id].UnionWith(lands.Where(other => enemies.Contains(other.Controller)).Select(other => (other.Id, true)));
                            break;
                        case AddControlledLandManaTypeEffect:
                            dependencies[land.Id].UnionWith(lands.Where(other => other.Controller == land.Controller).Select(other => (other.Id, false)));
                            break;
                    }
                }
            }
        }
        var reachable = new HashSet<CardInstanceId>(roots); var pending = new Queue<CardInstanceId>(roots);
        while (pending.TryDequeue(out var id))
            foreach (var dependency in dependencies[id]) if (reachable.Add(dependency.Target)) pending.Enqueue(dependency.Target);
        if (reachable.Overlaps(unknown)) return null;
        bool changed;
        do
        {
            changed = false;
            foreach (var id in reachable)
                foreach (var dependency in dependencies[id])
                    foreach (var color in colors[dependency.Target])
                        if (!dependency.ColoredOnly || color != MagicColors.Colorless) changed |= colors[id].Add(color);
        } while (changed);
        var result = new HashSet<MagicColors>();
        foreach (var id in roots) result.UnionWith(colors[id]);
        return AddAnyManaEffect.AllColours.Append(MagicColors.Colorless).Where(result.Contains).ToArray();
    }

    private static IEnumerable<IEffect> ManaProductionLeaves(IReadOnlyList<IEffect> effects)
    {
        var pending = new Stack<IEffect>(effects);
        var visited = new HashSet<CompositeEffect>();
        while (pending.TryPop(out var effect))
        {
            if (effect is not CompositeEffect composite) { yield return effect; continue; }
            if (!visited.Add(composite)) continue;
            foreach (var child in composite.Effects) pending.Push(child);
        }
    }
}

/// <summary>The explicit color is rechecked against current state before producing mana.</summary>
public sealed class AddOpponentLandManaEffect : EffectComponent
{
    public override string Id => "mana_opponent_land";
    public override string Describe() => "add one mana of a color an opponent's land could produce";
    public override void Resolve(EffectContext ctx)
    {
        var colors = MagicRules.OpponentLandManaColors(ctx.State, ctx.Controller, ctx.Runtime.OpponentsOf)
            ?? throw new InvalidOperationException("Opponent land mana production is not verified.");
        var mode = ctx.ChosenModeOrEmpty(0);
        if (colors.Count == 0 && mode.Length == 0)
        { ctx.Log($"{ctx.Controller} produces no mana: opposing lands could produce no colored mana."); return; }
        var selected = colors.Where(color => mode.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
            || mode.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase)).Select(color => (MagicColors?)color).FirstOrDefault();
        if (selected is not { } chosen) throw new InvalidOperationException("Choose an available opposing-land mana color.");
        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, chosen, 1, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {{{chosen.Letter()}}} mana.");
    }
}
