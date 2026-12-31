// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    [GeneratedRegex(@"\ADamage can't be prevented this turn\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41FlaringPain();

    [GeneratedRegex(@"\ADamage can't be prevented this turn\. (?<who>.+?) deals (?<n>\d+) damage to any target\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41PreventionOffAnyTarget();

    [GeneratedRegex(@"\ADamage can't be prevented this turn\. (?<who>.+?) deals (?<n>\d+) damage to up to one target creature or planeswalker\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41ImpracticalJoke();

    [GeneratedRegex(@"\APlayers can't gain life this turn\. Damage can't be prevented this turn\. (?<who>.+?) deals (?<n>\d+) damage to target player\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41Skullcrack();

    [GeneratedRegex(@"\APlayers can't gain life this turn\. Damage can't be prevented this turn\. (?<who>.+?) deals (?<n>\d+) damage to any target\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41CallInProfessional();

    [GeneratedRegex(@"\A(?:Ferocious (?:--|-|\u2014|\u2013|&mdash;) )?If you control a creature with power 4 or greater, damage can't be prevented this turn\. (?<who>.+?) deals (?<n>\d+) damage to any target\.\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Batch41WildSlash();

    [GeneratedRegex(@"\ACounter target spell with (?:converted mana cost|mana value) (?<n>\d+) or less\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch41RestrictedCounter();

    private static bool IsBatch41SpellShape(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        if (definition.Types.Count == 1) return true;
        if (definition.Types.Count != 2) return false;
        if (definition.HasType("Arcane")) return true;
        return definition.HasType("Adventure")
            && (definition.Extra.ContainsKey(Adventure.SelectedKey) || definition.Extra.ContainsKey(MagicCardPool.SelectedSplitFaceKey));
    }

    private static bool TryReadBatch41Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch41SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        if (Batch41FlaringPain().IsMatch(text))
        {
            ability = Program([], [new DamageCantBePreventedThisTurnEffect()]);
            return true;
        }
        if (Batch41PreventionOffAnyTarget().Match(text) is { Success: true } stomp
            && IsBatch22Source(stomp.Groups["who"].Value, definition.Name)
            && int.TryParse(stomp.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var stompDamage) && stompDamage > 0)
        {
            ability = Program([MagicTargets.DamageTarget], [new DamageCantBePreventedThisTurnEffect(), new DamageTargetEffect(stompDamage)]);
            return true;
        }
        if (Batch41ImpracticalJoke().Match(text) is { Success: true } joke
            && IsBatch22Source(joke.Groups["who"].Value, definition.Name)
            && int.TryParse(joke.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var jokeDamage) && jokeDamage > 0)
        {
            ability = Program([new UpToTargetsSpec(ModalBatch28Targets.CreatureOrPlaneswalker, 1, 0)],
                [new DamageCantBePreventedThisTurnEffect(), new DamageTargetEffect(jokeDamage)]);
            return true;
        }
        if (Batch41Skullcrack().Match(text) is { Success: true } skullcrack
            && IsBatch22Source(skullcrack.Groups["who"].Value, definition.Name)
            && int.TryParse(skullcrack.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var skullcrackDamage) && skullcrackDamage > 0)
        {
            ability = Program([new PlayerTargetSpec()],
                [new CantGainLifeThisTurnEffect(allPlayers: true), new DamageCantBePreventedThisTurnEffect(), new DamageTargetPlayerEffect(skullcrackDamage)]);
            return true;
        }
        if (Batch41CallInProfessional().Match(text) is { Success: true } call
            && IsBatch22Source(call.Groups["who"].Value, definition.Name)
            && int.TryParse(call.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var callDamage) && callDamage > 0)
        {
            ability = Program([MagicTargets.DamageTarget],
                [new CantGainLifeThisTurnEffect(allPlayers: true), new DamageCantBePreventedThisTurnEffect(), new DamageTargetEffect(callDamage)]);
            return true;
        }
        if (Batch41WildSlash().Match(text) is { Success: true } slash
            && IsBatch22Source(slash.Groups["who"].Value, definition.Name)
            && int.TryParse(slash.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var slashDamage) && slashDamage > 0)
        {
            ability = Program([MagicTargets.DamageTarget], [new FerociousDamageCantBePreventedEffect(), new DamageTargetEffect(slashDamage)]);
            return true;
        }
        if (Batch41RestrictedCounter().Match(text) is { Success: true } counter
            && int.TryParse(counter.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var maximum) && maximum > 0)
        {
            var target = new StackTargetSpec($"target spell with mana value {maximum} or less", (state, entry) =>
                entry is { Kind: StackItemKind.Spell, Countered: false }
                && MagicRules.StackSpellManaValue(state, entry) is { } mv && mv <= maximum);
            ability = Program([target], [new CounterTargetSpellEffect()]);
            return true;
        }
        return false;
    }
}

/// <summary>"Damage can't be prevented this turn." (Flaring Pain, Stomp, Skullcrack): a turn-stamped resource checked by the damage funnel.</summary>
internal sealed class DamageCantBePreventedThisTurnEffect : EffectComponent
{
    internal const string TurnKey = "magic.damage-cant-be-prevented.turn";
    public override string Id => "damage_cant_be_prevented:until_eot";
    public override string Describe() => "damage can't be prevented this turn";

    public override void Resolve(EffectContext context)
    {
        Mark(context);
        context.Log("Damage can't be prevented this turn.");
    }

    internal static void Mark(EffectContext context)
    {
        var state = context.State;
        var player = context.Controller;
        var resources = state.Player(player).Resources;
        var before = resources[TurnKey];
        if (before == state.TurnNumber) return;
        resources.Set(TurnKey, state.TurnNumber);
        context.Runtime.Emit(new ResourceChangedEvent(player, TurnKey, before, state.TurnNumber));
    }

    internal static bool Applies(MatchState state) => state.TurnNumber > 0
        && state.Players.Any(player => player.Resources[TurnKey] == state.TurnNumber);
}

/// <summary>Wild Slash's Ferocious gate: only turns prevention off when its controller has a creature with power 4 or greater.</summary>
internal sealed class FerociousDamageCantBePreventedEffect : EffectComponent
{
    public override string Id => "ferocious_damage_cant_be_prevented";
    public override string Describe() => "if you control a creature with power 4 or greater, damage can't be prevented this turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Battlefields.Any(card => card.Controller == context.Controller
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature)
                && MagicRules.PowerOf(context.State, card) >= 4))
            DamageCantBePreventedThisTurnEffect.Mark(context);
    }
}

/// <summary>"Players can't gain life this turn." (Skullcrack, Call In a Professional): stamps each player for the turn.</summary>
internal sealed class CantGainLifeThisTurnEffect(bool allPlayers) : EffectComponent
{
    internal const string TurnKey = "magic.cant-gain-life.turn";
    internal bool AllPlayers { get; } = allPlayers;
    public override string Id => "cant_gain_life_this_turn:" + (AllPlayers ? "all" : "target");
    public override string Describe() => AllPlayers ? "players can't gain life this turn" : "target player can't gain life this turn";

    public override void Resolve(EffectContext context)
    {
        if (AllPlayers)
        {
            foreach (var player in context.State.Players.ToArray()) Mark(context, player.Id);
            context.Log("Players can't gain life this turn.");
        }
        else if (context.PlayerTargetOrNull(0) is { } target)
        {
            Mark(context, target.Id);
            context.Log($"That player can't gain life this turn.");
        }
    }

    private static void Mark(EffectContext context, PlayerId player)
    {
        var resources = context.State.Player(player).Resources;
        var before = resources[TurnKey];
        if (before == context.State.TurnNumber) return;
        resources.Set(TurnKey, context.State.TurnNumber);
        context.Runtime.Emit(new ResourceChangedEvent(player, TurnKey, before, context.State.TurnNumber));
    }

    internal static bool Bars(MatchState state, PlayerId player) =>
        state.TurnNumber > 0 && state.Player(player).Resources[TurnKey] == state.TurnNumber;
}
