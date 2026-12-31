// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "~ deals damage to each opponent equal to the number of lands that player controls." (Treacherous Terrain): one damage event per
/// opponent, each sized by what that opponent controls (CR 120.3, 608.2h: the count is read as the effect resolves).
/// </summary>
internal sealed partial class DamageEachOpponentByOwnCountEffect(string kind) : EffectComponent
{
    [GeneratedRegex(@"\A(?<who>.+?) deals damage to each opponent equal to the number of (?<kind>lands|creatures|artifacts|enchantments) that player controls\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    internal string Kind { get; } = kind;
    public override string Id => "damage-each-opponent-by-own-count:" + Kind;
    public override string Describe() => $"deal damage to each opponent equal to the number of {Kind} that player controls";

    private static string TypeOf(string kind) => kind switch
    {
        "lands" => MagicCardTypes.Land, "creatures" => MagicCardTypes.Creature,
        "artifacts" => MagicCardTypes.Artifact, _ => MagicCardTypes.Enchantment,
    };

    internal static IReadOnlyList<IEffect>? Read(string body, string cardName)
    {
        if (Sentence().Match(body.Trim()) is not { Success: true } match) return null;
        var who = match.Groups["who"].Value;
        var shortName = cardName.Contains(',') ? cardName[..cardName.IndexOf(',')] : cardName;
        return who == cardName || who == shortName || who is "it" or "~"
            ? [new DamageEachOpponentByOwnCountEffect(match.Groups["kind"].Value)] : null;
    }

    public override void Resolve(EffectContext context)
    {
        var type = TypeOf(Kind);
        foreach (var opponent in context.State.OpponentsOf(context.Controller).Where(player => !player.HasLost).Select(player => player.Id).ToArray())
        {
            var amount = context.State.Battlefields.Count(card => card.Controller == opponent && MagicRules.HasCurrentType(context.State, card.Id, type));
            if (amount <= 0) continue;
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, opponent, amount));
            context.Log($"{context.State.Player(opponent).DisplayName} is dealt {amount} damage, one for each {Kind[..^1]} they control.");
        }
    }
}
