// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Activate only as a sorcery." / "Activate this ability only any time you could cast a sorcery." (CR 602.5d): a limit on
/// activating, checked before the costs are paid - the controller's own main phase with an empty stack.
/// </summary>
internal sealed class SorceryTimingCondition : ICondition
{
    internal static readonly SorceryTimingCondition Instance = new();

    public bool IsMet(EffectContext context) =>
        context.State.IsActivePlayer(context.Controller) && context.State.Stack.Count == 0 && context.State.PhaseContext is null
        && context.State.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain);

    public string Describe() => "it is your main phase and the stack is empty";

    private static readonly string[] Suffixes =
    [
        " Activate only as a sorcery.", " Activate this ability only any time you could cast a sorcery.",
        " Activate only any time you could cast a sorcery.", " Activate this ability only as a sorcery.",
    ];

    /// <summary>The ability text without its printed sorcery-timing limit; null when the text prints none.</summary>
    internal static string? Split(string text)
    {
        foreach (var suffix in Suffixes)
            if (text.EndsWith(suffix, StringComparison.Ordinal)) return text[..^suffix.Length];
        return null;
    }
}
