// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>
/// Older catalogue rows keep HTML entities in their rules text ("&amp;AElig;ther Vial", "Landfall &amp;mdash; ...") while the card
/// name is spelled in ASCII ("Aether Vial"). The generic readers fold the entities the same way, so a self-reference and an
/// ability-word dash read like on every other card.
/// </summary>
internal static class PrintedEntities
{
    private static readonly (string Entity, string Text)[] Folds =
    [
        ("&AElig;", "Ae"), ("&aelig;", "ae"), ("&acirc;", "a"), ("&aacute;", "a"), ("&agrave;", "a"), ("&ucirc;", "u"),
        ("&uacute;", "u"), ("&ouml;", "o"), ("&oacute;", "o"), ("&eacute;", "e"), ("&iacute;", "i"), ("&mdash;", "\u2014"),
        ("&amp;", "&"),
    ];

    internal static string Fold(string text)
    {
        if (!text.Contains('&', StringComparison.Ordinal)) return text;
        foreach (var (entity, replacement) in Folds) text = text.Replace(entity, replacement, StringComparison.Ordinal);
        return text;
    }
}
