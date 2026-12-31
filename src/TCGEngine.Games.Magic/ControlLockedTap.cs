// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "tap up to four target creatures. Those creatures don't untap during their controllers' untap steps for as long as you
/// control Shipbreaker Kraken." (and the one-target form "tap target creature. It doesn't untap during its controller's untap
/// step for as long as you control ~."): each target is tapped and marked with the source's id and the player who controlled
/// the ability. The mark is a continuous restriction (CR 502.3) checked in MagicRules.UntapAll. It ends for good (CR 611.2b)
/// when the source leaves the battlefield (the move hook drops it, so a source that returns is a new object, CR 400.7) or when
/// that player stops controlling it (the state check drops it).
/// </summary>
internal static partial class ControlLockedTap
{
    internal const string Kind = "magic.frozen-while-source-controlled";

    [GeneratedRegex(@"\. (?:Those creatures don't untap during their controllers' untap steps|It doesn't untap during its controller's untap step) for as long as you control (?<who>[^.]+?)\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Closing();

    private static bool IsSelf(string who, string name) =>
        who == name || who is "this creature" or "this permanent" || name.Contains(',') && who == name[..name.IndexOf(',')];

    /// <summary>The body without its closing restriction sentence, or null when it has none naming the source.</summary>
    internal static string? StripClosing(string body, string cardName) =>
        Closing().Match(body.Trim()) is { Success: true } match && IsSelf(match.Groups["who"].Value, cardName)
            ? body.Trim()[..match.Index] : null;

    private static (int Source, int Controller)? Link(TurnBoundEffect effect)
    {
        if (effect.Kind != Kind || effect.Keyword?.Split(':') is not [var source, var controller]) return null;
        return int.TryParse(source, NumberStyles.None, CultureInfo.InvariantCulture, out var s)
            && int.TryParse(controller, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var c) ? (s, c) : null;
    }

    private static bool Holds(MatchState state, TurnBoundEffect effect) => Link(effect) is var (source, controller)
        && state.Cards.TryGet(new CardInstanceId(source)) is { Zone.Kind: ZoneKind.Battlefield } holder && holder.Controller.Value == controller;

    internal static void Mark(CardInstance target, CardInstanceId source, PlayerId controller)
    {
        var mark = new TurnBoundEffect(Kind, FormattableString.Invariant($"{source.Value}:{controller.Value}"), null);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }

    /// <summary>Whether this permanent is kept tapped by a source its marker's player still controls.</summary>
    internal static bool IsLocked(MatchState state, CardInstance card) =>
        card.TurnBound.Count != 0 && card.TurnBound.Any(effect => effect.Kind == Kind && Holds(state, effect));

    /// <summary>State check: marks whose source left or changed controller end and are removed.</summary>
    internal static void Sweep(MatchState state)
    {
        foreach (var card in state.Battlefields)
            if (card.TurnBound.Count != 0 && card.TurnBound.Any(effect => effect.Kind == Kind))
                card.TurnBound.RemoveAll(effect => effect.Kind == Kind && !Holds(state, effect));
    }

    /// <summary>The source is leaving the battlefield: every lock it holds ends now.</summary>
    internal static void Forget(MatchState state, CardInstanceId source)
    {
        var prefix = source.Value.ToString(CultureInfo.InvariantCulture) + ":";
        foreach (var card in state.Battlefields)
            if (card.TurnBound.Count != 0)
                card.TurnBound.RemoveAll(effect => effect.Kind == Kind && effect.Keyword is { } key && key.StartsWith(prefix, StringComparison.Ordinal));
    }
}

internal sealed class TapLockedWhileSourceControlledEffect : EffectComponent
{
    public override string Id => "tap-locked-while-source-controlled";

    public override string Describe() => "tap target; it doesn't untap during its controller's untap step for as long as you control this";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        context.Runtime.Tap(target.Id);
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source || source.Controller != context.Controller) return;
        ControlLockedTap.Mark(target, source.Id, context.Controller);
        context.Log($"Tap {MagicCardNames.Name(context, target)}; it doesn't untap for as long as {context.Controller} controls {MagicCardNames.Name(context, source)}.");
    }
}
