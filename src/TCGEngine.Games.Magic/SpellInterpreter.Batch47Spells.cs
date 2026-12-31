// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    // "Until end of turn, target creature loses all abilities and becomes a blue Frog with base power and toughness 1/1."
    // (Turn to Frog, Gift of Tusks, Amphibian Accident, Snakeform's modern wording with an optional "Draw a card." tail.)
    [GeneratedRegex(@"\AUntil end of turn, target creature loses all abilities and becomes a (?<color>white|blue|black|red|green) (?<subtype>[A-Z][a-z]+) with base power and toughness (?<p>\d+)/(?<t>\d+)\.(?: Draw a card\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch47LoseAbilitiesWithBaseStats();

    // "Target creature loses all abilities and becomes 0/1 until end of turn." / "becomes a 1/1 blue Frog until end of turn."
    [GeneratedRegex(@"\ATarget creature loses all abilities and becomes (?:a )?(?<p>\d+)/(?<t>\d+)(?: (?<color>white|blue|black|red|green))?(?: (?<subtype>[A-Z][a-z]+))? until end of turn\.(?: Draw a card\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch47LoseAbilitiesLegacy();

    // "Until end of turn, each creature target player controls loses all abilities and becomes a blue Frog with base power and toughness 1/1."
    [GeneratedRegex(@"\AUntil end of turn, each creature target player controls loses all abilities and becomes a (?<color>white|blue|black|red|green) (?<subtype>[A-Z][a-z]+) with base power and toughness (?<p>\d+)/(?<t>\d+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch47MassLoseAbilities();

    // "Until end of turn, target creature you control becomes a blue Dragon Illusion with base power and toughness 4/4, loses all abilities, and gains flying."
    [GeneratedRegex(@"\AUntil end of turn, target creature you control becomes a (?<color>white|blue|black|red|green) (?<subtypes>[A-Z][A-Za-z]+(?: [A-Z][A-Za-z]+)*) with base power and toughness (?<p>\d+)/(?<t>\d+), loses all abilities, and gains (?<kw>[a-z ,]+)\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Batch47ControlledLoseAbilities();

    private static bool IsBatch47SpellShape(CardDefinition definition)
    {
        if (!(definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery))) return false;
        if (definition.Types.Count == 1) return true;
        return definition.Types.Count == 2 && (definition.HasType("Lesson")
            || definition.HasType("Adventure") && definition.Extra.ContainsKey(Adventure.SelectedKey));
    }

    private static bool TryReadBatch47Spell(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if (!IsBatch47SpellShape(definition) || !MagicPrintedManaCost.IsSupported(definition)) return false;
        if (ProgramText(definition) is not { } program) return false;
        var text = program.Trim();
        ActivatedAbility Program(ITargetSpec[] targets, IEffect[] effects) =>
            new($"{definition.Id}:spell", $"Cast {definition.Name}",
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>()))],
                targets, effects, definition.OracleText);

        SelfAnimation.Animation? AnimationFrom(Match match, string? keywords = null)
        {
            if (!int.TryParse(match.Groups["p"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var power)
                || !int.TryParse(match.Groups["t"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var toughness)) return null;
            IReadOnlyList<string> colors = [];
            if (match.Groups["color"].Success)
                colors = [char.ToUpperInvariant(match.Groups["color"].Value[0]) + match.Groups["color"].Value[1..]];
            var subtypes = new List<string>();
            if (match.Groups["subtype"].Success)
            {
                if (!CreatureTypes.All.Contains(match.Groups["subtype"].Value, StringComparer.OrdinalIgnoreCase)) return null;
                subtypes.Add(CreatureTypes.All.First(type => type.Equals(match.Groups["subtype"].Value, StringComparison.OrdinalIgnoreCase)));
            }
            if (match.Groups["subtypes"].Success)
                foreach (var word in match.Groups["subtypes"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!CreatureTypes.All.Contains(word, StringComparer.OrdinalIgnoreCase)) return null;
                    subtypes.Add(CreatureTypes.All.First(type => type.Equals(word, StringComparison.OrdinalIgnoreCase)));
                }
            IReadOnlyList<string> parsedKeywords = [];
            var keywordText = keywords ?? (match.Groups["kw"].Success ? match.Groups["kw"].Value.Trim() : null);
            if (keywordText is not null
                && (parsedKeywords = KeywordGrants.Parse(keywordText) ?? []).Count == 0) return null;
            return new SelfAnimation.Animation(power, toughness, colors, subtypes, false, parsedKeywords)
            {
                LosesAllAbilities = true,
            };
        }

        if (Batch47LoseAbilitiesWithBaseStats().Match(text) is { Success: true } withBase
            && AnimationFrom(withBase) is { } withBaseAnimation)
        {
            var effects = new List<IEffect> { new AnimateSelfEffect(withBaseAnimation, target: true) };
            if (text.EndsWith(" Draw a card.", StringComparison.Ordinal)) effects.Add(new DrawCardsEffect(1));
            ability = Program([MagicTargets.Creature], [.. effects]);
            return true;
        }
        if (Batch47LoseAbilitiesLegacy().Match(text) is { Success: true } legacy
            && AnimationFrom(legacy) is { } legacyAnimation)
        {
            var effects = new List<IEffect> { new AnimateSelfEffect(legacyAnimation, target: true) };
            if (text.EndsWith(" Draw a card.", StringComparison.Ordinal)) effects.Add(new DrawCardsEffect(1));
            ability = Program([MagicTargets.Creature], [.. effects]);
            return true;
        }
        if (Batch47MassLoseAbilities().Match(text) is { Success: true } mass
            && AnimationFrom(mass) is { } massAnimation)
        {
            ability = Program([new PlayerTargetSpec()], [new AnimateTargetPlayerCreaturesEffect(massAnimation)]);
            return true;
        }
        if (Batch47ControlledLoseAbilities().Match(text) is { Success: true } controlled
            && AnimationFrom(controlled) is { } controlledAnimation)
        {
            ability = Program([MagicTargets.CreatureYouControl], [new AnimateSelfEffect(controlledAnimation, target: true)]);
            return true;
        }
        return false;
    }
}

/// <summary>"Until end of turn, each creature target player controls loses all abilities and becomes ..." (Polymorphist's Jest):
/// every creature that player controls as the spell resolves is animated for the turn.</summary>
internal sealed class AnimateTargetPlayerCreaturesEffect(SelfAnimation.Animation animation) : EffectComponent
{
    internal SelfAnimation.Animation Animation { get; } = animation;
    public override string Id => "animate-target-player-creatures:" + Animation.Kind;
    public override string Describe() => $"each creature target player controls becomes {Animation.Power}/{Animation.Toughness} and loses all abilities until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var creatures = context.State.Battlefields
            .Where(card => card.Controller == target.Id
                && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .ToArray();
        foreach (var creature in creatures) SelfAnimation.ApplyTo(creature, context.State, Animation);
        context.Log($"{creatures.Length} creature(s) controlled by {target.Id} become {Animation.Power}/{Animation.Toughness} creatures until end of turn.");
    }
}
