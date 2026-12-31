// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "That Mount or Vehicle gains flying / gets +2/+0 and gains trample until end of turn" for the
/// permanent this creature saddled or crewed in the main phase (Canyon Vaulter, Reckless
/// Velocitaur): crew payments stamp the crewed Vehicle on the rider (MagicCardPool).
/// </summary>
internal sealed class CrewedVehicleGrantEffect(int power, int toughness, IReadOnlyList<string> keywords) : EffectComponent
{
    public override string Id => FormattableString.Invariant($"crewed-vehicle-grant:{power}/{toughness}:{string.Join("+", keywords)}");

    public override string Describe() => "that Mount or Vehicle gains flying until end of turn";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } rider) return;
        CardInstanceId? vehicle = null;
        foreach (var mark in rider.TurnBound)
            if (mark.Kind.StartsWith(CrewedVehicleMark.Prefix, StringComparison.Ordinal)
                && mark.ExpiresOnTurn == context.State.TurnNumber
                && long.TryParse(mark.Kind.AsSpan(CrewedVehicleMark.Prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                vehicle = new CardInstanceId(value);
        if (vehicle is not { } crewed || context.State.Cards.TryGet(crewed) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (power != 0 || toughness != 0)
            new ModifyStatsEffect(power, toughness, "until end of turn").ApplyTo(context, target);
        foreach (var keyword in keywords)
            GrantKeywordUntilEndOfTurnEffect.TryGrant(target, keyword, context.State.TurnNumber);
    }
}

/// <summary>The crewed-Vehicle stamp a rider carries for the turn ("magic.crewed-vehicle:&lt;id&gt;").</summary>
internal static class CrewedVehicleMark
{
    internal const string Prefix = "magic.crewed-vehicle:";

    internal static TurnBoundEffect For(CardInstanceId vehicle, int turn) => new(Prefix + vehicle.Value.ToString(CultureInfo.InvariantCulture), null, turn);
}
