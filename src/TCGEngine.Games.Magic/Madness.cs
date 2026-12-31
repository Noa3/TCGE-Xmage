// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Madness {cost} (CR 702.35a): a discarded madness card is discarded into exile instead (MagicRules.ReplaceDestination), and
/// its trigger ("when you do, you may cast it by paying {cost} rather than its mana cost; if you don't, put it into your
/// graveyard") is bound as the card arrives in exile. The answer is a validated resolution choice; a cast goes through
/// CastCard with the magic.madness mode (SpellCostFor charges the madness cost), and a declined payment sends the card to the
/// graveyard.
/// </summary>
internal static partial class Madness
{
    internal const string Choice = "magic.madness";
    internal const string Tag = "magic.madness-discarded";

    [GeneratedRegex(@"\AMadness (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match) return Parse(match.Groups["cost"].Value);
        return null;
    }

    private static MagicMana.ManaCost Parse(string text)
    {
        var generic = 0;
        var colors = new List<MagicColors>();
        foreach (Match symbol in Regex.Matches(text, @"\{(\d{1,2}|[WUBRG])\}"))
        {
            var value = symbol.Groups[1].Value;
            if (char.IsDigit(value[0])) generic += int.Parse(value, CultureInfo.InvariantCulture);
            else colors.Add(value[0] switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
            });
        }
        return new MagicMana.ManaCost(generic, colors);
    }

    internal static TriggeredAbility Ability(string cardId, string text) =>
        new($"{cardId}:madness", "Madness", TriggerType.OnDiscard, [], [], [new MadnessEffect()], text, [new SelfCastOnlyCondition()],
            needsOnBattlefield: false, step: "");

    internal static bool IsMadness(TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnDiscard, Effects: [MadnessEffect], Conditions: [SelfCastOnlyCondition], Targets.Count: 0 };

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        IsMadness(ability) && CostOf(definition) is not null && TriggerOncePerTurn.IsPrinted(definition.OracleText, ability.Text);

    internal static bool Has(CardDefinition definition) => definition.OracleText.Split('$').Any(IsLine);
}

internal sealed class MadnessEffect : ResolutionChoiceEffect
{
    public override string Id => "madness";
    public override string Describe() => "you may cast it by paying its madness cost; if you don't, put it into your graveyard";
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) => "Madness: cast this card for its madness cost?";

    internal static CardInstance? Exiled(MatchState state, CardInstanceId source) =>
        state.Cards.TryGet(source) is { Zone.Kind: ZoneKind.Exile } card && card.Tags.Contains(Madness.Tag) ? card : null;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        if (Exiled(state, source) is not { } card || card.Owner != controller) return [];
        var definition = state.Cards.GetDefinition(source);
        var options = new List<DecisionOption>();
        if (!SilenceOpponentsThisTurnEffect.Bars(state, controller)
            && Madness.CostOf(definition) is { } cost && MagicMana.CanPay(state, controller, cost) is null && !AuraAttachment.IsAura(definition))
        {
            var specs = definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery)
                ? SpellInterpreter.Read(definition, new MagicMana.ManaCost(0, Array.Empty<MagicColors>()))?.Targets
                : Array.Empty<ITargetSpec>();
            switch (specs)
            {
                case []: options.Add(new DecisionOption("cast", $"Cast {definition.Name}", source)); break;
                case [var spec]:
                    foreach (var target in spec.GetLegalTargets(state, controller))
                        options.Add(new DecisionOption(FormattableString.Invariant($"cast:card:{target.Value}"),
                            $"Cast {definition.Name} targeting {state.Cards.GetDefinition(target).Name}", source));
                    var players = spec switch
                    {
                        DamageTargetSpec damage => damage.GetLegalPlayerTargets(state, controller),
                        PlayerTargetSpec player => player.GetLegalPlayerTargets(state, controller),
                        _ => [],
                    };
                    foreach (var player in players)
                        options.Add(new DecisionOption(FormattableString.Invariant($"cast:player:{player.Value}"),
                            $"Cast {definition.Name} targeting {player}", source));
                    break;
            }
        }
        options.Add(new DecisionOption("graveyard", "Put it into your graveyard", source));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not ["graveyard"]) return;
        foreach (var card in state.Cards.InZone(ZoneId.Of(ZoneKind.Exile, controller)).Where(card => card.Tags.Contains(Madness.Tag)).ToArray())
        {
            card.Tags.Remove(Madness.Tag);
            runtime.MoveCard(card.Id, ZoneId.Of(ZoneKind.Graveyard, card.Owner));
        }
    }

    internal static (IReadOnlyList<CardInstanceId> Targets, IReadOnlyList<PlayerId> Players)? CastOf(IReadOnlyList<string> selected)
    {
        if (selected is not [var option] || !option.StartsWith("cast", StringComparison.Ordinal)) return null;
        if (option == "cast") return ([], []);
        var parts = option.Split(':');
        if (parts.Length != 3 || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
        return parts[1] == "player" ? ([], [new PlayerId((int)value)]) : ([new CardInstanceId(value)], []);
    }
}

public sealed partial class MagicRules
{
    // CR 702.35a: discarded into exile, then the madness trigger exists.
    private void BindMadness(MatchState state, CardInstanceId card, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind != ZoneKind.Hand || to.Kind != ZoneKind.Exile || state.Cards.TryGet(card) is not { } exiled
            || !exiled.Tags.Contains(Madness.Tag)) return;
        foreach (var ability in _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Where(Madness.IsMadness))
        {
            _waitingTriggers.Add(new TriggerEngine.Pending
            {
                Id = FormattableString.Invariant($"{ability.Trigger}:{card}:{_triggers.NextSequence++}"),
                Ability = ability, Source = card, Controller = exiled.Owner, Reason = "a madness card was discarded",
            });
            runtime.Log($"{exiled.Owner} has a waiting trigger: Madness");
        }
    }

    private void CastMadnessChoice(MatchState state, DecisionRequest request, StackEntry entry, IReadOnlyList<string> selected, IEffectRuntime runtime)
    {
        if (MadnessEffect.CastOf(selected) is not var (targets, players) || MadnessEffect.Exiled(state, entry.Resolution.Source) is not { } card) return;
        var definition = state.Cards.GetDefinition(card.Id);
        var play = new PlayCardAction { Player = request.Player, Card = card.Id, Targets = targets, PlayerTargets = players, ChosenModes = [Madness.Choice] };
        if (!ValidateTargets(state, _pool.GetTargetSpecs(definition), play.Targets, [], request.Player, play.PlayerTargets).Accepted) return;
        CastCard(state, play, runtime);
    }
}
