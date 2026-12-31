// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class UnityLibraryChoiceEffect : EffectComponent
{
    internal const int LookCount = 5;
    public override string Id => "unityLibraryChoice";
    public override string Describe() => "look at up to five cards, reveal up to one creature for hand, and randomize the rest on the bottom";

    public override void Resolve(EffectContext context)
    {
        var prefix = UnityLibraryChoice.PrefixOf(context.State, context.Controller);
        if (prefix.Length == 0) return;
        var request = new DecisionRequest(context.Runtime.NewDecisionId(), context.Controller, DecisionKind.ChooseOne,
            UnityLibraryChoice.LookPrompt, UnityLibraryChoice.LookOptions(prefix), abilityId: UnityLibraryChoice.LookKey(context.Resolution.Id.Value));
        context.Resolution.SuspendForDecision(request.Id);
        context.Runtime.CreateDecision(request);
    }
}

internal static class UnityLibraryChoice
{
    internal const string Prefix = "magic.unity-library:";
    internal const string LookPrompt = "You may reveal a creature card from these cards and put it into your hand. Put the rest on the bottom in a random order.";
    internal const string PassLabel = "Take no card";
    internal const string CommanderOption = "magic.commander.replace-hand";
    internal const string CommanderPrompt = "Put your commander into the command zone instead of your hand? (CR 903.9b)";
    internal readonly record struct Candidate(CardInstanceId Id, CardDefinition Definition)
    {
        internal bool IsCreature => Definition.HasType(MagicCardTypes.Creature);
    }

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    internal static string LookKey(long resolution) => FormattableString.Invariant($"{Prefix}{resolution}:look");
    internal static string PickId(int index) => FormattableString.Invariant($"unity:{index + 1}");
    internal static string CommanderKey(long resolution, IReadOnlyList<Candidate> prefix, CardInstanceId chosen) =>
        FormattableString.Invariant($"{Prefix}{resolution}:commander:{chosen.Value}:")
        + string.Join(",", prefix.Select(candidate => candidate.Id.Value.ToString(CultureInfo.InvariantCulture)));

    internal static Candidate[] PrefixOf(MatchState state, PlayerId player) => state.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
        .Take(UnityLibraryChoiceEffect.LookCount).Select(id => new Candidate(id, state.Cards.GetDefinition(id))).ToArray();

    internal static DecisionOption[] LookOptions(IReadOnlyList<Candidate> prefix) => prefix.Select((card, index) =>
        new DecisionOption(PickId(index), card.Definition.Name, card.Id, Enabled: card.IsCreature))
        .Append(new DecisionOption(DecisionOptions.Decline, PassLabel)).ToArray();

    internal static DecisionOption[] CommanderOptions(CardInstanceId chosen) =>
        [new(CommanderOption, "Put into command zone instead", chosen), new(DecisionOptions.Decline, "Put into owner's hand", chosen)];

    internal static bool Matches(long resolution, Candidate[] prefix, string? key, string? prompt, DecisionKind kind,
        IReadOnlyList<DecisionOption> options, Func<CardInstanceId, bool>? isCommander, out CardInstanceId? commander)
    {
        commander = null;
        if (prefix.Length == 0 || prefix.Select(candidate => candidate.Id).Distinct().Count() != prefix.Length) return false;
        if (kind == DecisionKind.ChooseOne)
            return key == LookKey(resolution) && prompt == LookPrompt && LookOptions(prefix).SequenceEqual(options);
        if (kind != DecisionKind.YesNo || prompt != CommanderPrompt || isCommander is null) return false;
        foreach (var candidate in prefix)
        {
            if (!candidate.IsCreature || !isCommander(candidate.Id) || key != CommanderKey(resolution, prefix, candidate.Id)
                || !CommanderOptions(candidate.Id).SequenceEqual(options)) continue;
            commander = candidate.Id;
            return true;
        }
        return false;
    }

    internal static bool MatchesEntry(StackItemKind kind, ICardAbility ability) => kind == StackItemKind.ActivatedAbility
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0 }
        && ability.Id.StartsWith("memorial-to-unity|", StringComparison.Ordinal)
        && ability.Id.EndsWith(":memorial_sacrifice", StringComparison.Ordinal)
        && ability.Costs is [MagicManaCost cost, TapCost, SacrificeCost { Count: 1 }]
        && cost.Cost.Value == 2 && cost.Cost.Colors is [MagicColors.Green]
        && ability.Effects is [UnityLibraryChoiceEffect];
}
