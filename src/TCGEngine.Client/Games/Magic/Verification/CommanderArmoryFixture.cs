// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Security.Cryptography;
using System.Text;
using TCGEngine.Client.Presentation;

namespace TCGEngine.Client.Verification;

/// <summary>Names the actual packaged Armory example for private native-table uploads without changing its cards.</summary>
public static class CommanderArmoryFixture
{
    public static string Read(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['\r', '\n']) >= 0)
            throw new ArgumentException("A fixture deck name must be a single nonempty line.", nameof(name));
        var source = BundledMagicExampleDecks.Read(6);
        var end = source.IndexOf('\n');
        if (!source.StartsWith("NAME: ", StringComparison.Ordinal) || end < 0)
            throw new InvalidDataException("The packaged Armory example has no leading deck-name header.");
        return "NAME: " + name + source[end..];
    }

    public static string SourceSha256 => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(BundledMagicExampleDecks.Read(6)))).ToLowerInvariant();
}
