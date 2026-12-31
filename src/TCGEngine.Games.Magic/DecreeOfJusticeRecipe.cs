// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Create X 4/4 white Angel creature tokens with flying." (older printings: "Put X
/// ... onto the battlefield.") at {X}{X}{2}{W}{W}: the announced X is the token count,
/// charged twice per X (VariableEntryCreatureRecipe.XSymbols counts the printed symbols);
/// this gate joins the printed-cost support and RequiresX.</summary>
internal static class DecreeOfJusticeRecipe
{
    internal static readonly TokenDefinitionSpec AngelToken =
        TokenDefinitionReader.Read("Create a 4/4 white Angel creature token with flying.")
        ?? throw new InvalidOperationException("The printed Angel token could not be read.");

    internal const string CreateText = "Create X 4/4 white Angel creature tokens with flying.";
    internal const string PutText = "Put X 4/4 white Angel creature tokens with flying onto the battlefield.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "Decree of Justice"
        && (definition.OracleText.Contains(CreateText, StringComparison.Ordinal)
            || definition.OracleText.Contains(PutText, StringComparison.Ordinal));
}
