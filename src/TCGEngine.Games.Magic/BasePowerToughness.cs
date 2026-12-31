// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ has base power and toughness N/N until end of turn." / "Target creature becomes N/N until end of turn."
/// (CR 613.7b, layer 7b): the printed base power and toughness is replaced for the turn, before counters and
/// additive modifiers. The last such setting on a permanent wins.
/// </summary>
internal static class BasePowerToughness
{
    internal const string Prefix = "magic.base-pt:";

    internal static string Kind(int power, int toughness) =>
        Prefix + power.ToString(CultureInfo.InvariantCulture) + "/" + toughness.ToString(CultureInfo.InvariantCulture);

    internal static bool IsKind(string kind) => kind.StartsWith(Prefix, StringComparison.Ordinal);

    internal static void Apply(MatchState state, CardInstance card, int power, int toughness)
    {
        card.TurnBound.RemoveAll(effect => IsKind(effect.Kind));
        card.TurnBound.Add(new TurnBoundEffect(Kind(power, toughness), null, state.TurnNumber));
    }

    internal static (int Power, int Toughness)? Of(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield) return null;
        for (var i = card.TurnBound.Count - 1; i >= 0; i--)
        {
            var effect = card.TurnBound[i];
            if (effect.ExpiresOnTurn is { } turn && turn != state.TurnNumber) continue;
            if (!IsKind(effect.Kind)) continue;
            var parts = effect.Kind[Prefix.Length..].Split('/');
            if (parts.Length == 2
                && int.TryParse(parts[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var power)
                && int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var toughness))
                return (power, toughness);
        }
        return null;
    }
}

/// <summary>"~ has base power and toughness N/N until end of turn" / "Target creature becomes N/N until end of turn."</summary>
internal sealed class BasePowerToughnessEffect(int power, int toughness, bool target = false) : EffectComponent
{
    internal int Power { get; } = power;
    internal int Toughness { get; } = toughness;
    internal bool Target { get; } = target;

    public override string Id => $"{(Target ? "base-pt-target" : "base-pt-source")}:{Power}/{Toughness}:until-eot";
    public override string Describe() => $"{(Target ? "target creature" : "this creature")} has base power and toughness {Power}/{Toughness} until end of turn";

    public override void Resolve(EffectContext context)
    {
        if ((Target ? context.TargetOrNull(0) : context.State.Cards.TryGet(context.Resolution.Source)) is not { Zone.Kind: ZoneKind.Battlefield } card)
            return;
        BasePowerToughness.Apply(context.State, card, Power, Toughness);
        context.Log($"{MagicCardNames.Name(context, card)} has base power and toughness {Power}/{Toughness} until end of turn.");
    }
}
