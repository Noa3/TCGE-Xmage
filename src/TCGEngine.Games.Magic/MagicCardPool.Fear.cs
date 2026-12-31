// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private readonly HashSet<string> _incompleteImportedFearText = new(StringComparer.Ordinal);

    internal void RecordImportedFearAvailability(CardDefinition definition, OracleInterpreter.Result read)
    {
        if (definition.HasKeyword(MagicKeywords.Fear) && read.Unreadable.Count != 0)
            _incompleteImportedFearText.Add(definition.Id);
        else
            _incompleteImportedFearText.Remove(definition.Id);
    }

    // A recognized evasion keyword is not support for an unread threshold, evoke or other clause.
    internal bool HasUnavailableImportedFearText(CardDefinition definition) =>
        _incompleteImportedFearText.Contains(definition.Id)
        || (_inherited?.HasUnavailableImportedFearText(definition) ?? false);
}
