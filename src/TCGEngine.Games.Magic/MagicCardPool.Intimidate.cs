// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private readonly HashSet<string> _incompleteImportedIntimidateText = new(StringComparer.Ordinal);

    internal void RecordImportedIntimidateAvailability(CardDefinition definition, OracleInterpreter.Result read)
    {
        if (definition.HasKeyword(MagicKeywords.Intimidate) && read.Unreadable.Count != 0)
            _incompleteImportedIntimidateText.Add(definition.Id);
        else
            _incompleteImportedIntimidateText.Remove(definition.Id);
    }

    // Recognizing one new combat keyword must not certify the rest of a partial imported card.
    internal bool HasUnavailableImportedIntimidateText(CardDefinition definition) =>
        _incompleteImportedIntimidateText.Contains(definition.Id)
        || (_inherited?.HasUnavailableImportedIntimidateText(definition) ?? false);
}
