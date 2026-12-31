// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ deals X damage divided as you choose among any number of target
/// creatures and/or players." (Rolling Thunder; Hail of Arrows: attacking
/// creatures; Rock Slide: attacking or blocking creatures without flying):
/// X is announced and paid at cast; the division is chosen on resolution (a
/// moment later than CR 601.2d puts it, with the same recipients and shares),
/// because a fixed divided-damage spec cannot express an X-sized division.
/// The announced-X machinery cannot own it (its program wrapper cannot
/// suspend for this choice), so the recipe admits the cost in the shared
/// gates instead. Every legal division up to a bounded option count is
/// offered as one question, like a divided-damage trigger's choices.
/// </summary>
internal enum DividedXSubject
{
    AnyCreatureOrPlayer,
    AttackingCreatures,
    AttackingOrBlockingCreaturesWithoutFlying,
    CreaturesOnly,
}

/// <summary>Where the total X comes from: announced in the cost ({X} spells), or counted
/// from the battlefield by the "where X is ..." clause (Jaws of Stone, Volcanic Wind,
/// Monstrous Onslaught — counted when the division is chosen, a moment after casting
/// fixes it in a paper game; the board cannot change while the choice is pending).</summary>
internal enum DividedXAmount
{
    Announced,
    AnnouncedPlusOne,
    MountainsYouControl,
    CreaturesOnBattlefield,
    GreatestPowerYouControl,
}

internal static partial class DividedXRecipe
{
    internal const string Text =
        "Rolling Thunder deals X damage divided as you choose among any number of target creatures and/or players.";

    [GeneratedRegex(@"\A(?<who>.+?) deals (?<amount>X(?: plus 1)?) damage divided as you choose among any number of (?<subject>target creatures and/or players|target attacking creatures|target attacking or blocking creatures without flying|target creatures)(?:, where X is (?<count>the number of Mountains you control|the number of creatures on the battlefield|the greatest power among creatures you control) as you cast (?<who2>.+?))?\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static (DividedXSubject Subject, DividedXAmount Amount, string Sentence)? Read(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Sentence().Match(field.Trim()) is not { Success: true } match) continue;
            var who = match.Groups["who"].Value;
            if (who != definition.Name && !(definition.Name.Contains(',') && who == definition.Name[..definition.Name.IndexOf(',')])) return null;
            if (match.Groups["who2"].Success && match.Groups["who2"].Value != who && match.Groups["who2"].Value != "this spell") return null;
            return (match.Groups["subject"].Value switch
            {
                "target attacking creatures" => DividedXSubject.AttackingCreatures,
                "target attacking or blocking creatures without flying" => DividedXSubject.AttackingOrBlockingCreaturesWithoutFlying,
                "target creatures" => DividedXSubject.CreaturesOnly,
                _ => DividedXSubject.AnyCreatureOrPlayer,
            }, match.Groups["count"].Value switch
            {
                "the number of Mountains you control" => DividedXAmount.MountainsYouControl,
                "the number of creatures on the battlefield" => DividedXAmount.CreaturesOnBattlefield,
                "the greatest power among creatures you control" => DividedXAmount.GreatestPowerYouControl,
                _ => match.Groups["amount"].Value == "X plus 1" ? DividedXAmount.AnnouncedPlusOne : DividedXAmount.Announced,
            }, field.Trim());
        }
        return null;
    }

    internal static bool Matches(CardDefinition definition) =>
        Read(definition) is { } read
        && (read.Amount is not (DividedXAmount.Announced or DividedXAmount.AnnouncedPlusOne)
            || definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true
            // Fire Covenant: X is paid in life ("pay X life"), not in the mana cost; the
            // ToxicDeluge additional-cost machinery announces and collects it.
            || ToxicDeluge.IsAdditionalXLife(definition));

    /// <summary>Whether X is announced in the cost (the counted and pay-X-life spells'
    /// costs carry no {X}; their X must not be added to the generic mana cost).</summary>
    internal static bool IsAnnounced(CardDefinition definition) =>
        Read(definition) is { Amount: DividedXAmount.Announced or DividedXAmount.AnnouncedPlusOne }
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;

    internal static int CountAmount(MatchState state, PlayerId controller, DividedXAmount amount) => amount switch
    {
        DividedXAmount.MountainsYouControl => state.Battlefields.Count(card => card.Controller == controller
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land)
            && MagicRules.HasCurrentSubtype(state, card.Id, MagicBasicLands.Mountain)),
        DividedXAmount.CreaturesOnBattlefield => state.Battlefields.Count(card =>
            MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)),
        DividedXAmount.GreatestPowerYouControl => state.Battlefields
            .Where(card => card.Controller == controller && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .Select(card => MagicRules.PowerOf(state, card)).DefaultIfEmpty(0).Max(),
        _ => 0,
    };
}

internal sealed class DividedXEffect(
    DividedXSubject subject = DividedXSubject.AnyCreatureOrPlayer,
    DividedXAmount amount = DividedXAmount.Announced) : EffectComponent
{
    internal DividedXSubject Subject { get; } = subject;
    internal DividedXAmount AmountKind { get; } = amount;

    public override string Id => $"divided-x:choose-division:{Subject}:{AmountKind}";
    public override string Describe() =>
        "deals X damage divided as you choose among the targets";

    internal int Amount(MatchState state, PlayerId controller, AbilityResolution resolution) =>
        AmountKind is DividedXAmount.Announced or DividedXAmount.AnnouncedPlusOne
            ? (XValue.TryRead(resolution.ChosenModes, out var announced) ? announced : 0)
                + (AmountKind == DividedXAmount.AnnouncedPlusOne ? 1 : 0)
            : DividedXRecipe.CountAmount(state, controller, AmountKind);

    public override void Resolve(EffectContext context)
    {
        var sourceName = context.State.Cards.TryGet(context.Resolution.Source) is { } sourceCard
            ? context.State.Cards.GetDefinition(sourceCard.Id).Name : "This spell";
        var x = Amount(context.State, context.Controller, context.Resolution);
        if (x <= 0)
        {
            context.Log(FormattableString.Invariant($"{sourceName} deals no damage."));
            return;
        }
        var options = DividedXProcess.Options(context.State, context.Controller, x, Subject);
        if (options.Length == 0)
        {
            context.Log(FormattableString.Invariant($"{sourceName} has no legal targets."));
            return;
        }
        DividedXProcess.Ask(context.State, context.Runtime, context.Resolution.Id, context.Controller, sourceName, options);
    }
}

internal static class DividedXProcess
{
    internal const string Prefix = "magic.divided-x:";
    private const int MaxOptions = 1024;

    internal static string PromptText(string sourceName) => $"Divide {sourceName}'s damage among targets.";

    internal static string KeyPrefix(AbilityInstanceId resolution) =>
        FormattableString.Invariant($"{Prefix}{resolution.Value}:");

    internal static bool IsChoice(DecisionRequest request) =>
        request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    internal static DecisionOption[] Options(MatchState state, PlayerId chooser, int x, DividedXSubject subject)
    {
        var cards = new DamageTargetSpec().GetLegalTargets(state, chooser)
            .Where(id => subject switch
            {
                DividedXSubject.AttackingCreatures => state.Cards.Get(id).IsAttacking,
                DividedXSubject.AttackingOrBlockingCreaturesWithoutFlying =>
                    (state.Cards.Get(id).IsAttacking
                        || state.PhaseContext is MagicCombatContext combat && combat.BlockingCreatures?.Contains(id) == true)
                    && !MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Flying),
                _ => true,
            });
        var recipients = cards
            .Select(id => (Card: (CardInstanceId?)id, Player: (PlayerId?)null, Label: state.Cards.GetDefinition(id).Name))
            .Concat(subject == DividedXSubject.AnyCreatureOrPlayer
                ? new PlayerTargetSpec().GetLegalPlayerTargets(state, chooser)
                    .Select(player => ((CardInstanceId?)null, (PlayerId?)player, state.Player(player).DisplayName))
                : [])
            .ToArray();
        var options = new List<DecisionOption>();
        for (var size = 1; size <= Math.Min(x, recipients.Length) && options.Count < MaxOptions; size++)
        foreach (var chosen in Combinations(recipients.Length, size))
        foreach (var shares in Compositions(x, size))
        {
            if (options.Count >= MaxOptions) break;
            // One entry per point, like a fixed divided-damage cast carries.
            var entries = new List<string>();
            var label = new List<string>();
            for (var i = 0; i < size; i++)
            {
                var (card, player, name) = recipients[chosen[i]];
                label.Add(FormattableString.Invariant($"{name} {shares[i]}"));
                for (var n = 0; n < shares[i]; n++)
                    entries.Add(card is { } id
                        ? FormattableString.Invariant($"c{id.Value}")
                        : FormattableString.Invariant($"p{player!.Value.Value}"));
            }
            options.Add(new DecisionOption(string.Join(",", entries), string.Join(", ", label)));
        }
        return options.ToArray();
    }

    internal static void Ask(MatchState state, IEffectRuntime runtime, AbilityInstanceId resolution,
        PlayerId chooser, string sourceName, DecisionOption[] options)
    {
        var seat = state.Players.ToList().IndexOf(state.Player(chooser));
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), chooser, DecisionKind.ChooseCard,
            PromptText(sourceName), options, 1, 1,
            FormattableString.Invariant($"{Prefix}{resolution.Value}:{seat}")));
    }

    private static IEnumerable<int[]> Combinations(int count, int size)
    {
        var indices = Enumerable.Range(0, size).ToArray();
        while (true)
        {
            yield return (int[])indices.Clone();
            var i = size - 1;
            while (i >= 0 && indices[i] == count - size + i) i--;
            if (i < 0) yield break;
            indices[i]++;
            for (var j = i + 1; j < size; j++) indices[j] = indices[j - 1] + 1;
        }
    }

    private static IEnumerable<int[]> Compositions(int amount, int parts)
    {
        if (parts == 1) { yield return [amount]; yield break; }
        for (var first = 1; first <= amount - parts + 1; first++)
            foreach (var rest in Compositions(amount - first, parts - 1))
                yield return [first, .. rest];
    }
}

public sealed partial class MagicRules
{
    private DecisionValidation ApplyDividedX(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        const string unavailable = "That division is no longer available.";
        var entry = state.Stack.LastOrDefault();
        if (entry is null) return DecisionValidation.Fail(unavailable);
        var key = request.AbilityId!.Substring(DividedXProcess.Prefix.Length).Split(':');
        if (key.Length != 2
            || !long.TryParse(key[0], NumberStyles.None, CultureInfo.InvariantCulture, out var resolutionId)
            || !int.TryParse(key[1], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)
            || entry.Resolution.Id.Value != resolutionId
            || seat < 0 || seat >= state.Players.Count
            || request.Player != state.Players[seat].Id)
            return DecisionValidation.Fail(unavailable);
        var validation = DecisionValidator.Validate(request, answer);
        if (!validation.Success) return validation;

        var effect = entry.Resolution.Ability.Effects.OfType<DividedXEffect>().FirstOrDefault();
        var x = effect?.Amount(state, request.Player, entry.Resolution) ?? 0;
        var subject = effect?.Subject ?? DividedXSubject.AnyCreatureOrPlayer;
        var sourceName = state.Cards.GetDefinition(entry.SourceCard).Name;
        var options = DividedXProcess.Options(state, request.Player, x, subject);
        if (request.Kind != DecisionKind.ChooseCard || request.Prompt != DividedXProcess.PromptText(sourceName)
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || !request.Options.SequenceEqual(options))
            return DecisionValidation.Fail(unavailable);

        state.RemovePendingDecision(request.Id);
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        foreach (var group in answer.SelectedOptionIds[0].Split(',').GroupBy(entryText => entryText))
        {
            var share = group.Count();
            if (group.Key.StartsWith("c", StringComparison.Ordinal)
                && long.TryParse(group.Key[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var cardValue))
            {
                var target = new CardInstanceId(cardValue);
                if (state.Cards.TryGet(target) is { Zone.Kind: ZoneKind.Battlefield })
                    DealSourceDamageToPermanent(state, runtime, entry.SourceCard, target, share, sourceName);
            }
            else if (group.Key.StartsWith("p", StringComparison.Ordinal)
                && int.TryParse(group.Key[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var playerValue))
            {
                var player = new PlayerId(playerValue);
                if (state.TryGetPlayer(player, out var seatRecord) && !seatRecord.HasLost)
                    runtime.DealDamageToPlayer(new PlayerDamage(entry.SourceCard, entry.Controller, player, share));
            }
        }

        state.PopStack();
        var program = entry.Resolution.Ability.Effects;
        var index = -1;
        for (var i = 0; i < program.Count; i++)
            if (program[i] is DividedXEffect) { index = i; break; }
        var remaining = index >= 0 ? program.Skip(index + 1).ToArray() : [];
        if (remaining.Length > 0)
            ExecuteResolutionEffects(remaining, new EffectContext(state, entry.Controller, entry.Resolution, runtime), entry);
        else
            CompleteResolution(state, entry, runtime);
        return DecisionValidation.Ok;
    }
}
