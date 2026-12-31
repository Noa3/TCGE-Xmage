// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Myriad (CR 702.116a): "Whenever this creature attacks, for each opponent other than defending player, you may create a token
/// that's a copy of this creature that's tapped and attacking that player or a planeswalker they control. If one or more tokens
/// are created this way, exile the tokens at end of combat."
/// </summary>
/// <remarks>
/// <para>
/// The defending player is the one this creature attacks (CR 802.2a; with one opponent there is no other and nothing happens).
/// For each other opponent still in the game, in APNAP order, its controller is asked once: a token copy attacking that player,
/// one attacking a planeswalker that player controls, or no token (Commander 2015 release notes: the choice is made as each
/// token is created). The answers are kept on the source as <c>magic.myriad:&lt;resolution&gt;</c> tags; after the last one every
/// chosen token is created - a copy of the creature's card as printed (the engine's token-copy convention,
/// <see cref="CreateTokenCopyEffect"/>), also when the creature has left the battlefield - tapped and attacking its target
/// (<see cref="MagicRules.PutOntoBattlefieldAttacking"/>; never declared, so no attack triggers and no attack costs), and
/// one delayed triggered ability exiles them as the end of combat step begins (<see cref="EndOfCombatDelayed"/>, CR 511.2: it
/// uses the stack).
/// </para>
/// </remarks>
internal static partial class Myriad
{
    [GeneratedRegex(@"\AMyriad(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static TriggeredAbility? Read(XmageCard card, string line, int index) =>
        IsLine(line) && card.Types.Contains(MagicCardTypes.Creature)
        && ExactTriggerFallback.Read(card, $"Whenever {card.Name} attacks, draw a card.", index)
            is TriggeredAbility { Trigger: TriggerType.OnAttacks, Targets.Count: 0 } shape
            ? new TriggeredAbility(shape.Id, "Myriad", shape.Trigger, shape.Costs, [], [new MyriadEffect()], line.Trim(), shape.Conditions,
                shape.NeedsOnBattlefield, shape.Step)
            : null;

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnAttacks, Targets.Count: 0, Costs.Count: 0, Effects: [MyriadEffect] }
        && definition.OracleText.Split('$').Any(field => field.Trim() == ability.Text && IsLine(field));
}

internal sealed class MyriadEffect : ResolutionChoiceEffect
{
    /// <summary>Source tag: the opponents still to be asked, <c>magic.myriad:&lt;resolution&gt;:ask:&lt;seat&gt;.&lt;seat&gt;</c>.</summary>
    internal const string Prefix = "magic.myriad:";

    public override string Id => "myriad";
    public override string Describe() =>
        "for each opponent other than defending player, you may create a token copy of this creature tapped and attacking that player or a planeswalker they control; exile the tokens at end of combat";

    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose the player or planeswalker a myriad token copy attacks, or create no token for that player.";
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];

    private static string Key(AbilityResolution resolution, string part) =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolution.Id.Value}:{part}:");

    private static string? TagOf(CardInstance card, string key) => card.Tags.FirstOrDefault(tag => tag.StartsWith(key, StringComparison.Ordinal));

    /// <summary>The opponents still to be asked (APNAP order) for this resolution.</summary>
    private static int[] Remaining(CardInstance source, AbilityResolution resolution) =>
        TagOf(source, Key(resolution, "ask")) is { } tag
            ? tag[Key(resolution, "ask").Length..].Split('.', StringSplitOptions.RemoveEmptyEntries)
                .Select(seat => int.Parse(seat, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray()
            : [];

    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser)
    {
        if (state.Cards.TryGet(resolution.Source) is not { } source || Remaining(source, resolution) is not [var next, ..]) return [];
        var player = new PlayerId(next);
        var name = state.TryGetPlayer(player, out var seat) ? seat.DisplayName : player.ToString();
        var prefix = string.Create(CultureInfo.InvariantCulture, $"{source.Id.Value}:{resolution.Id.Value}:");
        return
        [
            new DecisionOption(string.Create(CultureInfo.InvariantCulture, $"{prefix}p:{next}"), name),
            .. state.Battlefields.Where(card => card.Controller == player && !card.IsFaceDown
                    && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Planeswalker)).OrderBy(card => card.Id.Value)
                .Select(walker => new DecisionOption(string.Create(CultureInfo.InvariantCulture, $"{prefix}w:{walker.Id.Value}"),
                    state.Cards.GetDefinition(walker.Id).Name, walker.Id)),
            new DecisionOption(string.Create(CultureInfo.InvariantCulture, $"{prefix}none:{next}"), "Create no token"),
        ];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || option.Split(':') is not [var sourceId, var resolutionId, var kind, var target]
            || !long.TryParse(sourceId, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            || state.Cards.TryGet(new CardInstanceId(id)) is not { } source)
            return;
        var ask = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolutionId}:ask:");
        var chosen = string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolutionId}:chosen:");
        var remaining = TagOf(source, ask) is { } tag ? tag[ask.Length..].Split('.', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToArray() : [];
        source.Tags.RemoveWhere(existing => existing.StartsWith(ask, StringComparison.Ordinal));
        if (remaining.Length > 0) source.Tags.Add(ask + string.Join('.', remaining));
        if (kind == "none") return;
        var before = TagOf(source, chosen);
        source.Tags.RemoveWhere(existing => existing.StartsWith(chosen, StringComparison.Ordinal));
        source.Tags.Add((before ?? chosen) + (before is null || before.Length == chosen.Length ? "" : ".") + kind + target);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) => [new MyriadNext(this)];

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { IsFaceDown: false } source
            || ctx.State.PhaseContext is not MagicCombatContext combat || !combat.OnAttackingSide(ctx.Controller)) return;
        var defending = combat.DefenderOf(source.Id);
        var others = MagicRules.DefendingPlayersOf(ctx.State, combat, ctx.Runtime).Where(player => player != defending).ToArray();
        if (others.Length == 0) return;
        source.Tags.Add(Key(ctx.Resolution, "ask") + string.Join('.', others.Select(player => player.Value.ToString(CultureInfo.InvariantCulture))));
        base.Resolve(ctx);
    }

    /// <summary>
    /// After the last answer: every chosen token is created, tapped and attacking its player or planeswalker, and the delayed
    /// ability that exiles them at end of combat is created (CR 702.116a, 603.7).
    /// </summary>
    internal void CreateChosen(EffectContext ctx)
    {
        if (ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source) return;
        var chosen = Key(ctx.Resolution, "chosen");
        var choices = TagOf(source, chosen) is { } tag ? tag[chosen.Length..].Split('.', StringSplitOptions.RemoveEmptyEntries) : [];
        source.Tags.RemoveWhere(existing => existing.StartsWith(Prefix + ctx.Resolution.Id.Value.ToString(CultureInfo.InvariantCulture) + ":",
            StringComparison.Ordinal));
        var name = ctx.State.Cards.GetDefinition(source.Id).Name;
        var tokens = new List<CardInstance>();
        foreach (var choice in choices)
        {
            AttackTarget? target = choice[0] == 'w' && long.TryParse(choice[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var walker)
                ? new AttackTarget(ctx.State.Cards.TryGet(new CardInstanceId(walker))?.Controller ?? PlayerId.None, new CardInstanceId(walker))
                : choice[0] == 'p' && int.TryParse(choice[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
                    ? new AttackTarget(new PlayerId(seat)) : null;
            if (target is not { } aimed) continue;
            var token = ctx.Runtime.CreateToken(source.DefinitionId, ctx.Controller, ZoneId.Battlefield);
            ctx.Runtime.Tap(token.Id);
            tokens.Add(token);
            MagicRules.PutOntoBattlefieldAttacking(ctx.State, token, aimed, ctx.Runtime);
            ctx.Log($"Create a token that's a copy of {name}.");
        }
        // "If one or more tokens are created this way, exile the tokens at end of combat": one delayed ability (CR 603.7).
        if (tokens.Count > 0) EndOfCombatDelayed.Schedule(ctx, EndOfCombatDelayed.ExileTokens, tokens);
    }
}

/// <summary>Myriad's next question, or - when every opponent has been asked - the tokens (CR 702.116a).</summary>
internal sealed class MyriadNext(MyriadEffect owner) : ResolutionChoiceEffect
{
    public override string Id => "myriad:next";
    public override string Describe() => owner.Describe();
    internal override DecisionKind Kind => owner.Kind;
    internal override string Prompt(MatchState state, PlayerId controller) => owner.Prompt(state, controller);
    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) => [];
    internal override DecisionOption[] Options(MatchState state, AbilityResolution resolution, PlayerId chooser) =>
        owner.Options(state, resolution, chooser);
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) =>
        owner.Apply(state, runtime, controller, selected);
    internal override void NoOptions(EffectContext context) => owner.CreateChosen(context);
}
