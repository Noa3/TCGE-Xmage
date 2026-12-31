// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As an additional cost to cast Induce Despair, reveal a creature card from your hand.": the
/// revealed card stays in hand; its mana value is captured on the resolution when the cost is
/// paid (RevealManaValue), the way a sacrifice captures its victim's values. Offers announce the
/// reveal choice beside the cast (magic.reveal-cost).
/// </summary>
internal static partial class RevealCastCost
{
    internal const string Choice = "magic.reveal-cost";
    private const string Prefix = "magic.revealed:";

    internal static string Key(long resolution) => string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolution}");

    [GeneratedRegex(@"\AAs an additional cost to cast (?<who>this spell|.+?), reveal a creature card from your hand\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex LineRegex();

    internal static bool IsLine(string line, string name)
    {
        var trimmed = line.Trim();
        return LineRegex().Match(trimmed) is { Success: true } match
            && (match.Groups["who"].Value == "this spell" || match.Groups["who"].Value == name);
    }

    internal static bool IsChosen(IReadOnlyList<string>? choices) =>
        choices is not null && choices.Contains(Choice);

    /// <summary>Whether this hand card can be revealed for the cost (a creature card in your hand).</summary>
    internal static bool IsEligible(MatchState state, PlayerId player, CardInstanceId source, CardInstanceId id) =>
        id != source && state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Hand } card && card.Controller == player
        && state.Cards.GetDefinition(id).HasType(MagicCardTypes.Creature);

    /// <summary>The mana value captured for the revealed card on this resolution (0 when none).</summary>
    internal static int RevealedManaValue(MatchState state, AbilityResolution resolution) =>
        state.TryGetPlayer(resolution.Controller, out var player) ? player.Resources[Key(resolution.Id.Value)] : 0;

    /// <summary>Captures the revealed card's mana value on the cast's resolution.</summary>
    internal static void Capture(MatchState state, AbilityResolution resolution, CardInstance revealed) =>
        state.Player(resolution.Controller).Resources.Set(Key(resolution.Id.Value),
            checked((int)MagicPermanentManaValue.Of(state, revealed)));
}

/// <summary>"Target creature gets -X/-X until end of turn, where X is the revealed card's mana value"
/// (Induce Despair).</summary>
internal sealed class RevealedPumpEffect(int powerPerX, int toughnessPerX) : EffectComponent
{
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"revealed-pump:{powerPerX:+#;-#;0}/{toughnessPerX:+#;-#;0}");
    public override string Describe() => "target creature gets -X/-X until end of turn, where X is the revealed card's mana value";

    public override void Resolve(EffectContext ctx)
    {
        var x = RevealCastCost.RevealedManaValue(ctx.State, ctx.Resolution);
        if (x <= 0 || ctx.TargetOrNull(0) is not { } target) return;
        new ModifyStatsEffect(x * powerPerX, x * toughnessPerX, "until end of turn").ApplyTo(ctx, target);
    }
}

public sealed partial class MagicRules
{
    private string? RevealCostError(MatchState state, PlayerId player, CardInstanceId source, IReadOnlyList<CardInstanceId> chosen) =>
        chosen.Count == 1 && RevealCastCost.IsEligible(state, player, source, chosen[0])
            ? null : "Reveal a creature card from your hand as the additional cost.";
}
