// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose a creature type. Target player draws X cards and loses X life, where X is the number of creatures they control of
/// the chosen type." (Pact of the Serpent): the spell's controller chooses the type while it resolves (CR 608.2c), then X is
/// counted (CR 608.2h) among the creatures the target player controls, and that player draws X cards and loses X life.
/// The whole printed sentence pair is required; any other wording stays unread.
/// </summary>
internal static partial class ChosenTypePlayerDrawSpell
{
    [GeneratedRegex(@"\AChoose a creature type\. Target player draws X cards and loses X life, where X is the number of creatures they control of the chosen type\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sentence();

    /// <summary>The program's targets and instructions, or null for any other text.</summary>
    internal static (ITargetSpec[] Targets, IEffect[] Effects)? Read(string text) =>
        Sentence().IsMatch(text.Trim())
            ? ([new PlayerTargetSpec(false)], [new ChooseSpellCreatureTypeEffect(0, TypeRanking.ControlledCreatures), new TargetPlayerDrawsAndLosesPerChosenTypeEffect()])
            : null;
}

/// <summary>The target player draws X cards and loses X life, X = the creatures of the chosen type they control.</summary>
internal sealed class TargetPlayerDrawsAndLosesPerChosenTypeEffect : EffectComponent
{
    public override string Id => "target-player-draws-loses-per-chosen-type";
    public override string Describe() =>
        "target player draws X cards and loses X life, where X is the number of creatures they control of the chosen type";

    public override void Resolve(EffectContext context)
    {
        var state = context.State;
        var type = ChosenCreatureTypeSpells.ChosenBy(state, context.Resolution, context.Controller);
        ChosenCreatureTypeSpells.Forget(state, context.Resolution);
        if (type is null || context.PlayerTargetOrNull(0) is not { HasLost: false } target) return;
        var count = state.Battlefields.Count(card => card.Controller == target.Id
            && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && MagicRules.HasCurrentSubtype(state, card.Id, type));
        context.Log($"{target.Id} controls {count} {type} creature(s).");
        if (count <= 0) return;
        context.Runtime.DrawCard(target.Id, count);
        context.Runtime.LoseLife(target.Id, count);
    }
}
