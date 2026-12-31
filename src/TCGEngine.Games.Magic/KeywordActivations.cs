// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activate only once." (and Exhaust, CR 702.177a): the ability can be activated only once per object. Each activation leaves a
/// card tag on its source; the tag is part of the saved match and is cleared when the permanent leaves (a new object, CR 400.7).
/// </summary>
internal sealed class ActivateOnlyOnce(string printedAbility) : ICondition
{
    internal const string Prefix = "magic.activated-once:";
    internal string Tag { get; } = Prefix + printedAbility;

    public bool IsMet(EffectContext context) =>
        context.State.Cards.TryGet(context.Resolution.Source) is { } source && !source.Tags.Contains(Tag);

    public string Describe() => "it has not been activated before";

    internal static void Record(CardInstance source, ActivatedAbility ability)
    {
        foreach (var once in ability.Activation.OfType<ActivateOnlyOnce>()) source.Tags.Add(once.Tag);
    }

    internal static void Forget(CardInstance card) => card.Tags.RemoveWhere(tag => tag.StartsWith(Prefix, StringComparison.Ordinal));

    private static readonly string[] Suffixes = [" Activate only once.", " Activate this ability only once."];

    /// <summary>The ability text without its printed once-only limit; null when it prints none.</summary>
    internal static string? Split(string text)
    {
        foreach (var suffix in Suffixes)
            if (text.EndsWith(suffix, StringComparison.Ordinal)) return text[..^suffix.Length];
        return null;
    }
}

/// <summary>
/// Keyword lines that are activated abilities with a fixed shape, rewritten to their full ability text for the ordinary readers:
/// Outlast N (CR 702.107a) and Exhaust (CR 702.177a). Scavenge (CR 702.97a) is built here because its count is the exiled
/// card's power.
/// </summary>
internal static partial class KeywordActivations
{
    [GeneratedRegex(@"\AOutlast (?<cost>(?:\{[^}]+\})+)(?:\s*(?:<i>)?\(.*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Outlast();

    [GeneratedRegex(@"\AScavenge (?<cost>(?:\{[^}]+\})+)(?:\s*(?:<i>)?\(.*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Scavenge();

    [GeneratedRegex(@"\AExhaust ?(?:--|-|\u2014|\u2013|\uFFFD) (?<rest>.+?)(?:\s*(?:<i>)?\(Activate each exhaust ability only once\.\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Exhaust();

    [GeneratedRegex(@"\A(?<word>Power-up|Boast) ?(?:--|-|\u2014|\u2013|\uFFFD) (?<rest>.+?)(?:\s*(?:<i>)?\((?:Activate|You may activate)[^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex PowerUpOrBoast();

    /// <summary>"Power-up — cost: effect" / "Boast — cost: effect": the keyword and the ability after its dash.</summary>
    internal static (bool PowerUp, string Body)? PowerUpOrBoastBody(string line) =>
        PowerUpOrBoast().Match(line.Trim()) is { Success: true } match ? (match.Groups["word"].Value == "Power-up", match.Groups["rest"].Value) : null;

    /// <summary>The full ability text an Outlast line stands for; null for any other line.</summary>
    internal static string? Expand(XmageCard card, string line) =>
        Outlast().Match(line.Trim()) is { Success: true } outlast
            ? $"{outlast.Groups["cost"].Value}, {{T}}: Put a +1/+1 counter on {card.Name}. Activate only as a sorcery."
            : null;

    /// <summary>The ability after "Exhaust —", to be read and then limited to one activation.</summary>
    internal static string? ExhaustBody(string line) => Exhaust().Match(line.Trim()) is { Success: true } exhaust ? exhaust.Groups["rest"].Value : null;

    internal static string? ScavengeCost(string line) => Scavenge().Match(line.Trim()) is { Success: true } scavenge ? scavenge.Groups["cost"].Value : null;

    // Embalm (CR 702.128a), Eternalize (CR 702.129a) and Encore (CR 702.141a): "{cost}, Exile this card from your graveyard: create a
    // token copy of it ...", activated only as a sorcery.
    [GeneratedRegex(@"\A(?<word>Embalm|Eternalize|Encore) (?<cost>(?:\{[^}]+\})+)(?:\s*(?:<i>)?\(.*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardTokenCopy();

    internal static (string Mode, string Cost)? GraveyardTokenCopyOf(string line) => GraveyardTokenCopy().Match(line.Trim()) is { Success: true } match
        ? (match.Groups["word"].Value.ToLowerInvariant(), match.Groups["cost"].Value) : null;
}

/// <summary>
/// The token copy of a card exiled from its owner's graveyard: Embalm (white Zombie in addition, no mana cost), Eternalize (a 4/4
/// black Zombie), Encore (for each opponent: haste, attacks that player this turn if able, sacrificed at the next end step; under
/// the attack multiple players option each token carries its own opponent, <see cref="EncoreAttacks"/>). The exceptions are a
/// lasting SelfAnimation record on the token (colors, added subtype, base power and toughness); the missing mana cost is not modelled.
/// </summary>
internal sealed class GraveyardTokenCopyEffect(string mode) : EffectComponent
{
    internal const string AttacksPrefix = "magic.attacks-if-able:";
    internal const string SacrificePrefix = "magic.sacrifice-at-end-step:";
    internal string Mode { get; } = mode;
    public override string Id => "graveyard-token-copy:" + Mode;
    public override string Describe() => Mode switch
    {
        "embalm" => "create a token that's a copy of this card, except it's a white Zombie",
        "eternalize" => "create a token that's a copy of this card, except it's a 4/4 black Zombie",
        _ => "for each opponent, create a token copy of this card that attacks that opponent this turn if able; sacrifice them at the next end step",
    };

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { IsToken: false } source) return;
        var definition = ctx.State.Cards.GetDefinition(source.Id);
        // CR 702.141a / 802.3a: with the attack multiple players option each token attacks its own opponent if able
        // (EncoreAttacks); a duel's one token attacks the one opponent if able, as before. With shared team turns each
        // attacking creature attacks one defending player too (CR 805.10b), and "each opponent" is the other team (CR 102.3):
        // a teammate gets no token.
        var perOpponent = Mode == "encore" && (MagicRules.AttacksMultiplePlayers(ctx.State) || ctx.State.TurnTeams is not null)
            ? ctx.Runtime.OpponentsOf(ctx.Controller).Where(player => ctx.State.TryGetPlayer(player, out var seat) && !seat.HasLost)
                .OrderBy(player => player.Value).ToArray()
            : null;
        var count = perOpponent?.Length ?? (Mode == "encore" ? Math.Max(1, ctx.State.OpponentsOf(ctx.Controller).Count()) : 1);
        for (var i = 0; i < count; i++)
        {
            var token = ctx.Runtime.CreateToken(source.DefinitionId, ctx.Controller, ZoneId.Battlefield);
            switch (Mode)
            {
                case "embalm":
                    token.TurnBound.Add(new TurnBoundEffect(new SelfAnimation.Animation(definition.Stats.Power, definition.Stats.Toughness,
                        ["White"], ["Zombie"], false, []) { Lasting = true }.Kind, null, null));
                    break;
                case "eternalize":
                    token.TurnBound.Add(new TurnBoundEffect(new SelfAnimation.Animation(4, 4, ["Black"], ["Zombie"], false, []) { Lasting = true }.Kind, null, null));
                    break;
                default:
                    token.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
                    token.Tags.Add(perOpponent is null ? AttacksPrefix + ctx.State.TurnNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)
                        : EncoreAttacks.Tag(ctx.State.TurnNumber, perOpponent[i]));
                    token.Tags.Add(SacrificePrefix + (ctx.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup)
                        ? ctx.State.TurnNumber + 1 : ctx.State.TurnNumber).ToString(System.Globalization.CultureInfo.InvariantCulture));
                    break;
            }
            ctx.Log($"Create a token that's a copy of {definition.Name}.");
        }
    }

    internal static bool MustAttack(MatchState state, CardInstance creature) =>
        creature.Tags.Contains(AttacksPrefix + state.TurnNumber.ToString(System.Globalization.CultureInfo.InvariantCulture));

    internal static int? SacrificeTurn(CardInstance card) => card.Tags.FirstOrDefault(tag => tag.StartsWith(SacrificePrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[SacrificePrefix.Length..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var turn) ? turn : null;
}

public sealed partial class MagicRules
{
    // Encore tokens are sacrificed when the end step they were due on begins (applied directly, like Unearth's exile).
    private static void SacrificeDueTokens(MatchState state, IEffectRuntime runtime)
    {
        var due = state.Battlefields.Where(card => GraveyardTokenCopyEffect.SacrificeTurn(card) is { } turn && turn <= state.TurnNumber)
            .Select(card => card.Id).ToArray();
        if (due.Length > 0) Sacrifices.Together(runtime, due);
    }
}

/// <summary>Scavenge: put +1/+1 counters equal to the exiled card's printed power on target creature (CR 702.97a).</summary>
internal sealed class ScavengeCountersEffect : EffectComponent
{
    public override string Id => "scavenge-counters";
    public override string Describe() => "put +1/+1 counters equal to the exiled card's power on target creature";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.TargetOrNull(0) is not { } target) return;
        var power = ctx.State.Cards.GetDefinition(ctx.Resolution.Source).Stats.Power;
        if (power <= 0) return;
        ctx.Runtime.AddCounter(target.Id, MagicCounters.PlusOnePlusOne, power);
        ctx.Log($"Put {power} +1/+1 counter(s) on {MagicCardNames.Name(ctx, target)} (scavenge).");
    }
}

/// <summary>
/// Power-up (CR 702.193): activate only once, and while the permanent entered this turn the cost is reduced by its mana cost
/// (generic by generic, each colored symbol by the same color and any excess by generic). MagicRules.GetCurrentActivatedAbilities
/// offers the reduced ability, so validation, payment and replay all see one cost.
/// </summary>
internal sealed class PowerUpCostReduction : ICondition
{
    internal static readonly PowerUpCostReduction Instance = new();
    internal const string EnteredThisTurn = "magic.entered-this-turn";
    public bool IsMet(EffectContext context) => true;
    public string Describe() => "its cost is reduced by this permanent's mana cost if it entered this turn";

    internal static bool Entered(MatchState state, CardInstance card) =>
        card.TurnBound.Any(effect => effect.Kind == EnteredThisTurn && effect.ExpiresOnTurn == state.TurnNumber);

    internal static ActivatedAbility Reduce(ActivatedAbility ability, MagicMana.ManaCost permanent)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (var cost in ability.Costs)
            switch (cost)
            {
                case MagicManaCost mana: generic += mana.Cost.Value; colors.AddRange(mana.Cost.Colors); break;
                case ResourceCost { ResourceType: "mana" } resource: generic += resource.Amount; break;
            }
        var excess = 0;
        foreach (var color in permanent.Colors)
            if (!colors.Remove(color)) excess++;
        generic = Math.Max(0, generic - permanent.Value - excess);
        var others = ability.Costs.Where(cost => cost is not (MagicManaCost or ResourceCost { ResourceType: "mana" })).ToList();
        ICost price = colors.Count > 0 ? new MagicManaCost(new(generic, colors)) : new ResourceCost("mana", generic);
        return new ActivatedAbility(ability.Id, ability.Name, [price, .. others], ability.Targets, ability.Effects, ability.Text,
            ability.CanActivateOnSelf, ability.Activation, ability.IsManaAbility);
    }
}

/// <summary>Boast (CR 702.142a): activate only if this creature attacked this turn (and only once each turn).</summary>
internal sealed class AttackedThisTurnCondition : ICondition
{
    internal static readonly AttackedThisTurnCondition Instance = new();
    internal const string Kind = "magic.attacked-this-turn";
    public bool IsMet(EffectContext context) => context.State.Cards.TryGet(context.Resolution.Source) is { } source
        && source.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == context.State.TurnNumber);
    public string Describe() => "this creature attacked this turn";
}

/// <summary>
/// "This ability costs {1} less to activate for each legendary creature you control." (Boseiju, Who Endures and the other
/// Kamigawa channel lands): a reduction of the generic part of this ability's own cost, counted as the cost is determined
/// (CR 601.2f via 602.2b); it never reduces colored symbols. Held in the ability's activation conditions, which it always meets.
/// </summary>
internal sealed partial class ActivationCostReductionForEach(int each, string counted, ForEachCount.Count count) : ICondition
{
    internal int Each { get; } = each;
    internal string Counted { get; } = counted;
    public bool IsMet(EffectContext context) => true;
    public string Describe() => $"it costs {{{Each}}} less for each {Counted}";

    [System.Text.RegularExpressions.GeneratedRegex(@"\A(?<body>.+\.) This ability costs \{(?<n>[1-9])\} less to activate for each (?<what>[^.]+)\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex Sentence();

    /// <summary>The ability text without its closing reduction sentence, and the reduction; null when there is none or it is unread.</summary>
    internal static (string Body, ActivationCostReductionForEach Reduction)? Read(string text, string cardName) =>
        Sentence().Match(text.Trim()) is { Success: true } match
        && ForEachCount.Read(match.Groups["what"].Value, cardName, onBattlefield: false) is { } count
            ? (match.Groups["body"].Value, new ActivationCostReductionForEach(match.Groups["n"].Value[0] - '0', match.Groups["what"].Value, count))
            : null;

    internal static MagicMana.ManaCost Reduced(MatchState state, CardInstance source, ActivatedAbility ability, MagicMana.ManaCost cost)
    {
        var reduction = 0;
        foreach (var condition in ability.Activation.OfType<ActivationCostReductionForEach>())
            reduction += condition.Each * Math.Max(0, condition.Count(state, source));
        reduction = Math.Min(reduction, cost.Value);
        return reduction <= 0 ? cost : new MagicMana.ManaCost(cost.Value - reduction, cost.Colors);
    }

    private ForEachCount.Count Count { get; } = count;
}
