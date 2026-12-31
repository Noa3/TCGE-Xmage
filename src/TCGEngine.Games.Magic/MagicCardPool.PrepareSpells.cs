// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, string> _prepareSpells = new(StringComparer.Ordinal);

    internal void RegisterPrepareSpell(string definitionId, string prepareDefinitionId) =>
        _prepareSpells[definitionId] = prepareDefinitionId;

    /// <summary>The prepare spell definition a permanent's definition carries, or null.</summary>
    internal CardDefinition? PrepareDefinitionOf(string definitionId) =>
        _prepareSpells.TryGetValue(definitionId, out var prepareId) ? DefinitionEntry(prepareId) : _inherited?.PrepareDefinitionOf(definitionId);
}
