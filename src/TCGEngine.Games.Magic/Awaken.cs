// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Awaken N—{cost} (CR 702.113): an alternative cost. Casting the spell for the awaken cost also
/// puts N +1/+1 counters on a target land you control and makes it a 0/0 Elemental creature with
/// haste (still a land, indefinitely). The awakened cast is the choice
/// <c>ChosenModes = ["magic.awakened"]</c> with the land appended after the spell's own targets;
/// MagicRules rejects a non-land there (ValidatePlayCard augments the target specs) and
/// SpellCostFor substitutes the awaken cost. The base program is read with the awaken line taken
/// off (SpellInterpreter.WithAwakenSpells) and closed by <see cref="AwakenLandEffect"/>.
/// </summary>
internal static partial class Awaken
{
    internal const string Choice = "magic.awakened";

    internal sealed record Stimulus(int Counters, MagicMana.ManaCost Cost);

    [GeneratedRegex(@"\AAwaken (?<n>\d+)\s*(?:—|–|-|�)?\s*(?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)", RegexOptions.CultureInvariant)]
    private static partial Regex Header();

    internal static bool IsLine(string line) => Header().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>The counters and alternative cost printed on the awaken line, or null.</summary>
    internal static Stimulus? Read(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return null;
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Header().Match(field.Trim()) is not { Success: true } match) continue;
            var generic = 0;
            var colors = new List<MagicColors>();
            foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
            {
                var text = symbol.Groups[1].Value;
                if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                else colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                });
            }
            return new Stimulus(int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture),
                new MagicMana.ManaCost(generic, colors));
        }
        return null;
    }

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition) => Read(definition)?.Cost;

    /// <summary>"target land you control" for the awakened cast's appended slot.</summary>
    internal static readonly TargetSpec LandTarget = new("target land you control",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
            && card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land));
}

/// <summary>The awaken rider: for an awakened cast, the last card target (the appended land) gets
/// the printed counters and becomes a lasting 0/0 Elemental with haste. An unawakened cast (or a
/// land that left play) does nothing.</summary>
internal sealed class AwakenLandEffect(int counters) : EffectComponent
{
    internal int Counters { get; } = counters;
    public override string Id => FormattableString.Invariant($"awaken-land:{Counters}");
    public override string Describe() => $"if this spell was cast for its awaken cost, put {Counters} +1/+1 counter(s) on target land you control and it becomes a 0/0 Elemental creature with haste (it's still a land)";

    public override void Resolve(EffectContext context)
    {
        if (!Awaken.IsChosen(context.Resolution.ChosenModes) || context.Targets.Count == 0) return;
        if (context.TargetOrNull(context.Targets.Count - 1) is not { } land) return;
        if (land.Controller != context.Controller || !MagicRules.HasCurrentType(context.State, land.Id, MagicCardTypes.Land)) return;
        context.Runtime.AddCounter(land.Id, MagicCounters.PlusOnePlusOne, Counters);
        var animation = new SelfAnimation.Animation(0, 0, [], ["Elemental"], false, [MagicKeywords.Haste]) { Lasting = true };
        land.TurnBound.Add(new TurnBoundEffect(animation.Kind, null, null));
        land.TurnBound.Add(new TurnBoundEffect(GrantKeywordUntilEndOfTurnEffect.KindFor(MagicKeywords.Haste), MagicKeywords.Haste, null));
        context.Log($"{MagicCardNames.Name(context, land)} becomes a 0/0 Elemental creature with haste (it's still a land).");
    }
}

public sealed partial class MagicRules
{
    // An awakened variant beside every plain cast offer of an awaken spell, one per land controlled.
    private IEnumerable<LegalAction> WithAwakenOffers(MatchState state, IEnumerable<LegalAction> offers)
    {
        foreach (var offer in offers)
        {
            yield return offer;
            if (offer.Action is not PlayCardAction { ChosenModes.Count: 0 } play || state.Cards.TryGet(play.Card) is null) continue;
            var definition = state.Cards.GetDefinition(play.Card);
            if (Awaken.Read(definition) is not { } awaken) continue;
            foreach (var land in state.Battlefields.Where(card => card.Controller == play.Player
                         && HasCurrentType(state, card.Id, MagicCardTypes.Land)).ToArray())
            {
                var awakened = play with
                {
                    ChosenModes = [Awaken.Choice],
                    Targets = play.Targets.Concat([land.Id]).ToArray(),
                };
                if (Validate(state, awakened).Accepted)
                    yield return offer with { Action = awakened, Label = $"{offer.Label} (awaken {awaken.Counters})" };
            }
        }
    }
}
