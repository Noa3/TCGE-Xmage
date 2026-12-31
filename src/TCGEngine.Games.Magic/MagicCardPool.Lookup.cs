// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicCardPool
{
    /// <summary>What each card's printed text asks the token registry for. Kept by the shared pool, for all its matches.</summary>
    private readonly ConcurrentDictionary<CardDefinition, TokenRegistry.Mentions> _tokensNamed = new();

    /// <summary>The card registered under exactly this id, or null.</summary>
    /// <remarks>
    /// For a caller that has an id. <see cref="Find"/> takes a name as well, and answers from an index over the whole
    /// pool that every registration throws away: asking it while the catalogue loads built that index again each time.
    /// </remarks>
    internal CardDefinition? DefinitionById(string id) => DefinitionEntry(id);

    /// <summary>The tokens and emblems this card's printed text names (<see cref="TokenRegistry.ReadMentions"/>).</summary>
    internal TokenRegistry.Mentions TokensNamedBy(CardDefinition definition) =>
        SharedPool._tokensNamed.GetOrAdd(definition, TokenRegistry.ReadMentions);

    internal bool HasReadTokensOf(CardDefinition definition) => SharedPool._tokensNamed.ContainsKey(definition);
}
