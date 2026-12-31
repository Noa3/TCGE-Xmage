// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Create a 0/0 green and blue Fractal creature token and put X +1/+1 counters on
/// it, where X is the number of cards you've drawn this turn." (Fractal Anomaly): one token
/// enters with that many counters (CreateTokenEffect's counter placement).</summary>
internal static class FractalAnomalyRecipe
{
    internal static readonly TokenDefinitionSpec FractalToken =
        TokenDefinitionReader.Read("Create a 0/0 green and blue Fractal creature token.")
        ?? throw new InvalidOperationException("The printed Fractal token could not be read.");

    internal const string Text =
        "Create a 0/0 green and blue Fractal creature token and put X +1/+1 counters on it, where X is the number of cards you've drawn this turn.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Fractal Anomaly"
        && definition.OracleText.Contains(Text, StringComparison.Ordinal);
}
