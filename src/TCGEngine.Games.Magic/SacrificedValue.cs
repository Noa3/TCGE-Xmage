// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "... equal to the sacrificed creature's power / toughness / mana value" in an activated ability whose cost sacrifices one selected
/// permanent (CR 608.2h: the last known information of the sacrificed permanent). The values are captured as the cost is paid and
/// kept on the activating player's resources under the resolution's id (so they survive a snapshot); the instruction reads them.
/// </summary>
internal static partial class SacrificedValue
{
    private const string Prefix = "magic.sacrificed:";

    internal static string Key(long resolution, string stat) => string.Create(CultureInfo.InvariantCulture, $"{Prefix}{resolution}:{stat}");

    internal static bool Uses(ICardAbility ability) => ability.Effects.Any(effect => effect is SacrificedValueEffect or SacrificedPumpEffect or SacrificedLegendaryDrawEffect
        || effect is DamageTargetEffect { Amount: SacrificedAmount }
        || effect is ScaledManaEffect { Amount: SacrificedAmount }
        || effect is RestrictedManaEffect { Inner: [ScaledManaEffect { Amount: SacrificedAmount }]});

    internal static void Capture(MatchState state, AbilityResolution resolution, CardInstance victim)
    {
        var resources = state.Player(resolution.Controller).Resources;
        resources.Set(Key(resolution.Id.Value, "power"), MagicRules.PowerOf(state, victim));
        resources.Set(Key(resolution.Id.Value, "toughness"), MagicRules.ToughnessOf(state, victim));
        resources.Set(Key(resolution.Id.Value, "mana value"), checked((int)MagicPermanentManaValue.Of(state, victim)));
        resources.Set(Key(resolution.Id.Value, "legendary"), state.Cards.GetDefinition(victim.Id).HasType("Legendary") ? 1 : 0);
    }

    internal static int Of(MatchState state, AbilityResolution resolution, string stat) =>
        state.TryGetPlayer(resolution.Controller, out var player) ? player.Resources[Key(resolution.Id.Value, stat)] : 0;

    [GeneratedRegex(@"\A(?:(?<verb>draw) cards|you (?<verb>gain) life|target player (?<verb>loses) life|each opponent (?<verb>loses) life|target player (?<verb>mills) cards) equal to the sacrificed (?:creature|artifact|permanent)'s (?<stat>power|toughness|mana value|converted mana cost)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static SacrificedValueEffect? Read(string clause) =>
        Clause().Match(clause) is { Success: true } match && match.Groups["verb"].Value is var verb && verb is not ("loses" or "mills")
            ? new SacrificedValueEffect(verb, Stat(match.Groups["stat"].Value)) : null;

    internal static string Stat(string printed) => printed == "converted mana cost" ? "mana value" : printed;

    [GeneratedRegex(@"\A(?<who>.+?) deals damage equal to the sacrificed (?:creature|artifact|permanent)'s (?<stat>power|toughness|mana value|converted mana cost) to ", RegexOptions.CultureInvariant)]
    internal static partial Regex DamageHead();
}

/// <summary>The captured value of the sacrificed permanent as an amount (for "deals damage equal to ...").</summary>
internal sealed record SacrificedAmount(string Stat) : IDynamicValue
{
    public int Amount(MatchState state, AbilityResolution resolution) => SacrificedValue.Of(state, resolution, Stat);
    public string Describe() => $"the sacrificed permanent's {Stat}";
}

/// <summary>"Target creature gets -X/-X until end of turn, where X is the sacrificed creature's
/// power" (Call for Blood): the captured sacrificed power scales the pump.</summary>
internal sealed class SacrificedPumpEffect(int powerPerX, int toughnessPerX, string stat) : EffectComponent
{
    public override string Id => string.Create(CultureInfo.InvariantCulture, $"sacrificed-pump:{powerPerX:+#;-#;0}/{toughnessPerX:+#;-#;0}:{stat}");
    public override string Describe() => $"target creature gets -X/-X until end of turn, where X is the sacrificed creature's {stat}";

    public override void Resolve(EffectContext ctx)
    {
        var x = SacrificedValue.Of(ctx.State, ctx.Resolution, stat);
        if (x <= 0 || ctx.TargetOrNull(0) is not { } target) return;
        new ModifyStatsEffect(x * powerPerX, x * toughnessPerX, "until end of turn").ApplyTo(ctx, target);
    }
}

/// <summary>Draw cards / gain life equal to the sacrificed permanent's power, toughness or mana value.</summary>
internal sealed class SacrificedValueEffect(string verb, string stat) : EffectComponent
{
    internal string Verb { get; } = verb;
    internal string Stat { get; } = stat;
    public override string Id => $"sacrificed-value:{Verb}:{Stat}";
    public override string Describe() => Verb == "draw" ? $"draw cards equal to the sacrificed permanent's {Stat}" : $"gain life equal to the sacrificed permanent's {Stat}";

    public override void Resolve(EffectContext ctx)
    {
        var amount = SacrificedValue.Of(ctx.State, ctx.Resolution, Stat);
        if (amount <= 0) return;
        if (Verb == "draw") ctx.Runtime.DrawCard(ctx.Controller, amount);
        else ctx.Runtime.GainLife(ctx.Controller, amount);
    }
}

/// <summary>"Draw two cards. If the sacrificed creature was legendary, draw three cards instead."
/// (Nasty End): the captured legendary flag of the sacrificed permanent sets the amount.</summary>
internal sealed class SacrificedLegendaryDrawEffect : EffectComponent
{
    public override string Id => "sacrificed-legendary-draw";
    public override string Describe() => "draw two cards (three if the sacrificed creature was legendary)";

    public override void Resolve(EffectContext ctx)
    {
        var legendary = SacrificedValue.Of(ctx.State, ctx.Resolution, "legendary") > 0;
        ctx.Runtime.DrawCard(ctx.Controller, legendary ? 3 : 2);
    }
}
