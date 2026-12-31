// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Fireball deals X damage divided evenly, rounded down, among any number of target creatures
/// and/or players." (CR 601.2d): the recipients are chosen (any number, each once); the announced
/// X is split evenly among them at resolution. Distinct from DividedDamageAmongSpec, where the
/// division itself is announced by repetition.
/// </summary>
public sealed class EvenDivideTargetsSpec : ITargetSpec
{
    private readonly DamageTargetSpec _damage = new(creaturesOnly: true);

    public string Describe() => "any number of target creatures and/or players";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        _damage.GetLegalTargets(state, chooser);

    internal bool IsLegalPermanentTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        _damage.IsLegalPermanentTarget(state, id, chooser);

    public IReadOnlyList<PlayerId> GetLegalPlayerTargets(MatchState state, PlayerId chooser) =>
        _damage.GetLegalPlayerTargets(state, chooser);
}

/// <summary>"... costs {1} more to cast for each target beyond the first." (Fireball and kin):
/// extra generic mana per recipient past the first, both channels counted.</summary>
internal static partial class PerTargetExtraCost
{
    [GeneratedRegex(@"\A(?<who>.+?) costs \{(?<n>\d)\} more to cast for each target beyond the first\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal static long Extra(CardDefinition definition, int recipientCount)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Sentence().Match(field.Trim()) is not { Success: true } match) continue;
            var who = match.Groups["who"].Value;
            if (who != definition.Name && who != "This spell") continue;
            var each = int.Parse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
            return (long)each * Math.Max(0, recipientCount - 1);
        }
        return 0;
    }
}

/// <summary>Deals the announced X divided evenly (rounded down) among every chosen recipient.</summary>
internal sealed class EvenDivideEffect : EffectComponent
{
    public override string Id => "even-divide-damage";
    public override string Describe() => "deal X damage divided evenly among the targets";

    public override void Resolve(EffectContext context)
    {
        if (!XCostActivation.TryRead(context.Resolution.ChosenModes, out var x) || x <= 0) return;
        var recipients = context.Resolution.Targets.Count + context.Resolution.PlayerTargets.Count;
        if (recipients == 0) return;
        var each = x / recipients;
        if (each <= 0) return;
        if (context.Resolution.Ability.Targets is not [EvenDivideTargetsSpec spec]) return;
        foreach (var id in context.Resolution.Targets.Distinct())
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }
                || !spec.IsLegalPermanentTarget(context.State, id, context.Controller)) continue;
            MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, context.Resolution.Source, id, each, Describe());
        }
        foreach (var player in context.Resolution.PlayerTargets.Distinct())
        {
            if (!context.State.TryGetPlayer(player, out var target) || target.HasLost) continue;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, each));
        }
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateEvenDivideTargets(MatchState state, EvenDivideTargetsSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (stack.Count != 0 || cards.Count + players.Count == 0
            || cards.Distinct().Count() != cards.Count || players.Distinct().Count() != players.Count)
            return ActionResult.Rejected("Choose any number of target creatures and/or players.");
        if (cards.Any(id => state.Cards.TryGet(id) is null || !spec.IsLegalPermanentTarget(state, id, chooser)
            || !CanTargetByShroudAndHexproof(state, chooser, id, Teams)))
            return ActionResult.Rejected("A selected permanent is not a legal damage target.");
        var legalPlayers = spec.GetLegalPlayerTargets(state, chooser);
        return players.All(legalPlayers.Contains) ? ActionResult.AcceptedResult
            : ActionResult.Rejected("A selected player is not a legal damage target.");
    }

    // Every recipient subset, smallest first, within the offer budget.
    private IEnumerable<(IReadOnlyList<CardInstanceId> Cards, IReadOnlyList<StackItemId> Stack, IReadOnlyList<PlayerId> Players)>
        EnumerateEvenDivideOffers(MatchState state, EvenDivideTargetsSpec spec, CardInstanceId source, int budget,
            IReadOnlyList<string>? announcedColors, PlayerId? chosenBy = null)
    {
        var chooser = chosenBy ?? state.PriorityPlayer;
        var recipients = spec.GetLegalPlayerTargets(state, chooser).Select(player => ((CardInstanceId?)null, (PlayerId?)player))
            .Concat(spec.GetLegalTargets(state, chooser)
                .Where(id => CanTargetByShroudAndHexproof(state, chooser, id, Teams)
                    && (!source.IsValid || !HasColorProtectedSpellTarget(state, source, new[] { id }, announcedColors)))
                .Distinct().Select(id => ((CardInstanceId?)id, (PlayerId?)null)))
            .ToArray();
        var emitted = 0;
        for (var size = 1; size <= recipients.Length; size++)
            foreach (var chosen in DividedAmongCombinations(recipients.Length, size))
            {
                if (emitted++ >= budget) yield break;
                yield return (chosen.Select(i => recipients[i].Item1).Where(id => id is { }).Select(id => id!.Value).ToArray(),
                    Array.Empty<StackItemId>(),
                    chosen.Select(i => recipients[i].Item2).Where(player => player is { }).Select(player => player!.Value).ToArray());
            }
    }
}
