// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    // "Its controller draws a card.", "Its owner gains 4 life.", "That creature's controller creates a 1/1 ... token.": an
    // instruction for the removed permanent's controller (or owner), right after the single-target removal it follows.
    [GeneratedRegex(@"\A(?<who>Its controller|Its owner|That creature's controller|That permanent's controller|That creature's owner|That permanent's owner) (?<verb>draws|discards|loses|gains|creates|mills|puts) (?<rest>[^.$]+)\.", RegexOptions.CultureInvariant)]
    private static partial Regex TargetPlayerFollowUp();

    // "You gain life equal to its converted mana cost." / "... its mana value." / "... its power."
    [GeneratedRegex(@"\AYou gain life equal to (?:its|that (?:creature|permanent|artifact|enchantment)'s) (?<stat>converted mana cost|mana value|power)\.", RegexOptions.CultureInvariant)]
    private static partial Regex LifeFromTargetFollowUp();

    /// <summary>The follow-up sentence about the one removed target at the start of the text, its effects and length, or null.</summary>
    private static (IReadOnlyList<IEffect> Effects, int Length)? ReadTargetFollowUp(string rest, string name)
    {
        if (LifeFromTargetFollowUp().Match(rest) is { Success: true } life)
            return ([new ChangeLifeEffect(life.Groups["stat"].Value == "power" ? new TargetPower(0) : new TargetManaValueAmount(0))], life.Length);
        if (TargetPlayerFollowUp().Match(rest) is not { Success: true } follow
            // "Its controller loses 2 life and you gain 2 life": "you" is the caster, not the proxied player.
            || Regex.IsMatch(follow.Groups["rest"].Value, @"\byou\b|\byour\b")) return null;
        var verb = follow.Groups["verb"].Value[..^1];
        var clause = verb + " " + follow.Groups["rest"].Value.Replace(" their ", " your ", StringComparison.Ordinal) + ".";
        if (ExactTriggerBody.Read(clause, name) is not { Count: > 0 } read
            || !read.All(effect => effect is DrawCardsEffect { Who: null } or DiscardEffect { Whom: null } or ChangeLifeEffect { Who: null }
                or CreateTokenEffect or MillSelfEffect)) return null;
        return ([new TargetPlayerProxyEffect(follow.Groups["who"].Value.EndsWith("owner", StringComparison.Ordinal), read)], follow.Length);
    }
}

/// <summary>
/// Instructions for the controller (or owner) of the resolution's first target, as that player's own: "Its controller draws a
/// card." The permanent is read as it is now (after a destroy or exile it is a card whose controller is its owner).
/// </summary>
internal sealed class TargetPlayerProxyEffect(bool owner, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal bool Owner { get; } = owner;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => (Owner ? "target-owner:" : "target-controller:") + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => (Owner ? "its owner: " : "its controller: ") + string.Join(" and ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (context.Resolution.Targets is not [var target, ..] || !target.IsValid || context.Resolution.IsLostTarget(target) || context.State.Cards.TryGet(target) is not { } card) return;
        var player = Owner ? card.Owner : card.Controller;
        if (!context.State.TryGetPlayer(player, out var state) || state.HasLost) return;
        var resolution = context.Resolution;
        var theirs = new AbilityResolution(resolution.Id, resolution.Ability, resolution.Source, player, [], resolution.ChosenModes, [], [])
        {
            TriggerObject = resolution.TriggerObject, EventController = resolution.EventController,
        };
        var each = new EffectContext(context.State, player, theirs, context.Runtime);
        foreach (var effect in Inner) EffectExecutor.Execute(effect, each);
        foreach (var line in theirs.Log) context.Log(line);
    }
}

/// <summary>The mana value of the card at a target slot (a destroyed or exiled permanent's card keeps its printed mana value).</summary>
internal sealed record TargetManaValueAmount(int Slot) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) =>
        Slot >= 0 && Slot < resolution.Targets.Count && state.Cards.TryGet(resolution.Targets[Slot]) is { } card
            ? card.Zone.Kind == ZoneKind.Battlefield ? checked((int)MagicPermanentManaValue.Of(state, card)) : state.Cards.GetDefinition(card.Id).ManaValue
            : 0;

    public string Describe() => "its mana value";
}
