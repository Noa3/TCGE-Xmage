// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Exile Nezahal. Return it to the battlefield tapped under its owner's control at the beginning of the next end step." (also
/// untapped, and "under your control": Fleeting Spirit, Ghost Council of Orzhova, Argent Sphinx): an activation that exiles its
/// own source and returns that card at the beginning of the next end step (CR 603.7, a delayed triggered ability; CR 400.7, it
/// returns as a new object). The card waits in exile with Flicker's return tag; MagicRules.ReturnFlickered puts it back, tapped
/// and under the activating player's control when the line says so. A token does not return (CR 111.7).
/// </summary>
internal static partial class SelfDelayedFlicker
{
    internal const string TappedTag = "magic.return-at-end-step-tapped";
    internal const string ControllerPrefix = "magic.return-at-end-step-under:";

    [GeneratedRegex(@"\AExile (?<who>[^.]+)\. +Return (?:it|that card) to the battlefield(?<tapped> tapped)? under (?<whose>its owner's|your) control at the beginning of the next end step\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    private static bool IsSelf(string who, string name) =>
        who == name || who is "this creature" or "this permanent" or "this artifact"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    internal static SelfDelayedFlickerEffect? Read(string name, string body) =>
        Body().Match(body.Trim()) is { Success: true } match && IsSelf(match.Groups["who"].Value, name)
            ? new SelfDelayedFlickerEffect(match.Groups["tapped"].Success, match.Groups["whose"].Value == "your")
            : null;

    internal static PlayerId? ReturnController(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(ControllerPrefix, StringComparison.Ordinal)) is { } tag
        && int.TryParse(tag[ControllerPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var player)
            ? new PlayerId(player) : null;

    /// <summary>Clears the return details together with Flicker's return tag.</summary>
    internal static void Clear(CardInstance card) =>
        card.Tags.RemoveWhere(tag => tag == TappedTag || tag.StartsWith(ControllerPrefix, StringComparison.Ordinal));
}

internal sealed class SelfDelayedFlickerEffect(bool tapped, bool yourControl) : EffectComponent
{
    internal bool Tapped { get; } = tapped;
    internal bool YourControl { get; } = yourControl;

    public override string Id => $"flicker-self:next-end-step{(Tapped ? ":tapped" : "")}{(YourControl ? ":yours" : "")}";

    public override string Describe() =>
        $"exile this permanent; return it{(Tapped ? " tapped" : "")} under {(YourControl ? "your" : "its owner's")} control at the beginning of the next end step";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        var id = source.Id;
        var exile = ZoneId.Of(ZoneKind.Exile, source.Owner);
        context.Runtime.MoveCard(id, exile);
        if (context.State.Cards.TryGet(id) is not { } card || card.Zone != exile || !Flicker.CanReturn(context.State, card)) return;
        var due = context.State.Phase is nameof(MagicPhase.End) or nameof(MagicPhase.Cleanup) ? checked(context.State.TurnNumber + 1) : context.State.TurnNumber;
        card.Tags.Add(Flicker.Return(due));
        if (Tapped) card.Tags.Add(SelfDelayedFlicker.TappedTag);
        if (YourControl) card.Tags.Add(SelfDelayedFlicker.ControllerPrefix + context.Controller.Value.ToString(CultureInfo.InvariantCulture));
    }
}
