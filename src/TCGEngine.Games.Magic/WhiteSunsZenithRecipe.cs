// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Create X 2/2 white Cat creature tokens. Shuffle White Sun's Zenith into its
/// owner's library." (older printings: "Put X ... onto the battlefield."): the announced X
/// is the token count (AnnouncedXValue over CreateTokenEffect); this gate joins the
/// printed-cost support and RequiresX.</summary>
internal static class WhiteSunsZenithRecipe
{
    internal static readonly TokenDefinitionSpec CatToken =
        TokenDefinitionReader.Read("Create a 2/2 white Cat creature token.")
        ?? throw new InvalidOperationException("The printed Cat token could not be read.");

    internal const string CreateText =
        "Create X 2/2 white Cat creature tokens. Shuffle White Sun's Zenith into its owner's library.";
    internal const string PutText =
        "Put X 2/2 white Cat creature tokens onto the battlefield. Shuffle White Sun's Zenith into its owner's library.";

    internal static bool Matches(CardDefinition definition) =>
        definition.Name == "White Sun's Zenith"
        && (definition.OracleText.Contains(CreateText, StringComparison.Ordinal)
            || definition.OracleText.Contains(PutText, StringComparison.Ordinal));
}
