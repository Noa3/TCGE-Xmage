// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Each opponent loses X life, where X is your devotion to black. You gain life equal to the life
/// lost this way." (Gray Merchant of Asphodel; CR 700.5): devotion counts mana symbols of the color
/// in the printed mana costs of permanents the controller controls (hybrid and phyrexian symbols
/// count once for the color). The gain is the life actually lost by the opponents.
/// </summary>
internal sealed class DevotionDrainEffect(string colorWord) : EffectComponent
{
    internal string ColorWord { get; } = colorWord;
    public override string Id => $"devotion-drain:{ColorWord}";
    public override string Describe() => $"each opponent loses X life, where X is your devotion to {ColorWord}; gain that much life";

    internal static int DevotionOf(MatchState state, PlayerId controller, string colorWord)
    {
        var letter = colorWord switch { "white" => 'W', "blue" => 'U', "black" => 'B', "red" => 'R', "green" => 'G', _ => '\0' };
        if (letter == '\0') return 0;
        var devotion = 0;
        foreach (var permanent in state.Battlefields.Where(card => card.Controller == controller))
        {
            var cost = state.Cards.GetDefinition(permanent.Id).PrintedManaCost ?? "";
            foreach (Match symbol in Regex.Matches(cost, @"\{([^}]+)\}"))
                if (symbol.Groups[1].Value.Split('/').Contains(letter.ToString()))
                    devotion++;
        }
        return devotion;
    }

    public override void Resolve(EffectContext ctx)
    {
        var amount = DevotionOf(ctx.State, ctx.Controller, ColorWord);
        var lost = 0;
        foreach (var opponent in ctx.Runtime.OpponentsOf(ctx.Controller))
        {
            if (!ctx.State.TryGetPlayer(opponent, out var seat) || seat.HasLost) continue;
            var before = seat.Life;
            ctx.Runtime.LoseLife(opponent, amount);
            lost += Math.Max(0, before - ctx.State.Player(opponent).Life);
        }
        if (lost > 0)
        {
            ctx.Runtime.GainLife(ctx.Controller, lost);
            ctx.Log($"{ctx.Controller} gains {lost} life.");
        }
    }
}
