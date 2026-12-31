// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// A permanent's own printed prevention shield (CR 615), enforced where damage to a permanent is applied:
/// "Prevent all damage that would be dealt to ~." (Dawn Elemental) and the Phantom wording "If damage would be dealt to ~,
/// prevent that damage. Remove a +1/+1 counter from ~." (Phantom Centaur; MagicRules.PreventsAllPermanentDamage, the counter in
/// OnPermanentDamagePrevented), and "Prevent all combat damage that would be dealt to ~." (Guard Gomazoa; combat damage only,
/// MagicRules.DealSourceDamageToPermanent). Unpreventable damage still gets through (CR 615.12).
/// </summary>
internal static class SelfDamagePrevention
{
    internal enum Kind { None, All, Phantom, Combat }

    internal static Kind Of(string line, string name)
    {
        var text = ExactActivationBody.WithoutReminder(line.Trim()).Trim();
        foreach (var self in Selves(name))
        {
            if (text == $"Prevent all damage that would be dealt to {self}.") return Kind.All;
            if (text == $"If damage would be dealt to {self}, prevent that damage. Remove a +1/+1 counter from {self}.") return Kind.Phantom;
            if (text == $"Prevent all combat damage that would be dealt to {self}.") return Kind.Combat;
        }
        return Kind.None;
    }

    private static IEnumerable<string> Selves(string name)
    {
        yield return name;
        yield return "this creature";
        if (name.Contains(',')) yield return name[..name.IndexOf(',')];
    }

    internal static bool IsLine(string line, string name) => Of(line, name) != Kind.None;

    private static bool Prints(CardDefinition definition, Kind kind) => definition.OracleText.Split('$').Any(field => Of(field, definition.Name) == kind);

    /// <summary>Every preventable damage packet to it is prevented (the plain and the Phantom wording).</summary>
    internal static bool Prints(CardDefinition definition) => Prints(definition, Kind.All) || Prints(definition, Kind.Phantom);

    internal static bool PrintsPhantom(CardDefinition definition) => Prints(definition, Kind.Phantom);

    internal static bool PrintsCombat(CardDefinition definition) => Prints(definition, Kind.Combat);
}
