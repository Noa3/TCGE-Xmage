// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Spend this mana only to cast creature spells or activate abilities of artifacts." (CR 106.6): what restricted mana may pay
/// for. The restriction text is the key of the pool the mana sits in (MagicMana); this reads which spells and which
/// abilities' sources it allows.
/// </summary>
internal static partial class ManaRestriction
{
    [GeneratedRegex(@"\Ato cast (?:(?:a|an) )?(?<kind>[A-Za-z -]+?) spells?\z|\Ato cast spells\z", RegexOptions.CultureInvariant)]
    private static partial Regex SpellPart();

    [GeneratedRegex(@"\A(?:to )?activate (?:abilities of (?<kind>[A-Za-z -]+?)|an ability of (?:a|an) (?<kind>[A-Za-z -]+?)(?: source)?)\z|\Ato activate abilities\z", RegexOptions.CultureInvariant)]
    private static partial Regex AbilityPart();

    private sealed record Rule(Func<CardDefinition, bool>? Spell, Func<CardDefinition, bool>? Ability);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Rule?> Rules = new(StringComparer.Ordinal);

    /// <summary>True when the text is a restriction this reader knows ("to cast creature spells").</summary>
    internal static bool IsKnown(string restriction) => RuleOf(restriction) is not null;

    internal static bool AllowsSpell(string restriction, CardDefinition spell) => RuleOf(restriction)?.Spell?.Invoke(spell) == true;

    internal static bool AllowsAbility(string restriction, CardDefinition source) => RuleOf(restriction)?.Ability?.Invoke(source) == true;

    private static Rule? RuleOf(string restriction) => Rules.GetOrAdd(restriction, Parse);

    private static Rule? Parse(string text)
    {
        // Spend-rider marker pools (SpendManaRider): the mana itself is unrestricted; the rider is
        // read from the recorded restriction when the spell it paid for would be countered or arrives.
        if (text == SpendManaRider.Boseiju || text == SpendManaRider.Hall)
            return new Rule(_ => true, _ => true);
        // Path of Ancestry's source-tagged identity mana: likewise unrestricted, tagged by source.
        if (text.StartsWith(CommanderManaIdentity.SpentFromPrefix, StringComparison.Ordinal))
            return new Rule(_ => true, _ => true);

        if (text.EndsWith(SpendManaRider.UncounterableSuffix, StringComparison.Ordinal))
            text = text[..^SpendManaRider.UncounterableSuffix.Length];
        // "or to gain a Class level" (Sorcerer Class): the level-up activation of a Class source is
        // the ability this mana may pay for, beside whatever the rest of the restriction allows.
        var classLevel = text.EndsWith(" or to gain a Class level", StringComparison.Ordinal);
        if (classLevel) text = text[..^" or to gain a Class level".Length];
        var parts = text.Split(new[] { " or to activate ", " or activate ", " or to cast " }, StringSplitOptions.None);
        Func<CardDefinition, bool>? spell = null, ability = null;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = i == 0 ? parts[i] : (text.Contains(" or to cast " + parts[i], StringComparison.Ordinal) ? "to cast " : "to activate ") + parts[i];
            if (SpellPart().Match(part) is { Success: true } cast)
            {
                if (spell is not null) return null;
                if (!cast.Groups["kind"].Success) spell = _ => true;
                else if (KindOf(cast.Groups["kind"].Value) is { } kind) spell = kind;
                else return null;
            }
            else if (AbilityPart().Match(part) is { Success: true } activate)
            {
                if (ability is not null) return null;
                if (!activate.Groups["kind"].Success) ability = _ => true;
                else if (KindOf(activate.Groups["kind"].Value) is { } kind) ability = kind;
                else return null;
            }
            else return null;
        }
        if (spell is null && ability is null && !classLevel) return null;
        if (!classLevel) return new Rule(spell, ability);
        var granted = ability;
        return new Rule(spell, source => (granted?.Invoke(source) ?? false)
            || ClassEnchantment.Of(source.OracleText) is not null);
    }

    // "creature", "instant or sorcery", "artifact", "colorless", "multicolored", "legendary", "Dragon", "colorless Eldrazi",
    // plurals ("artifacts", "Dragons", "Elementals") included.
    private static Func<CardDefinition, bool>? KindOf(string phrase)
    {
        // "activate abilities of land sources" (Sunken Citadel): the source itself is a land.
        if (phrase == "land sources") return definition => definition.HasType(MagicCardTypes.Land);
        // "instant, sorcery, Demon, and Spirit", "Knight or Equipment": any of the listed kinds.
        var alternatives = System.Text.RegularExpressions.Regex.Split(phrase, @",? (?:and|or) |, ").Select(part => part.Trim()).ToArray();
        var tests = new List<Func<CardDefinition, bool>>();
        foreach (var alternative in alternatives)
        {
            var words = alternative.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length is 0 or > 2) return null;
            var all = new List<Func<CardDefinition, bool>>();
            foreach (var raw in words)
            {
                if (Word(raw) is not { } test) return null;
                all.Add(test);
            }
            tests.Add(definition => all.All(test => test(definition)));
        }
        return definition => tests.Any(test => test(definition));
    }

    private static Func<CardDefinition, bool>? Word(string word)
    {
        var singular = word.EndsWith("ies", StringComparison.Ordinal) ? word[..^3] + "y"
            : word.EndsWith('s') && word.Length > 3 && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
        switch (singular)
        {
            case "creature": case "instant": case "sorcery": case "artifact": case "enchantment": case "planeswalker": case "land":
                var type = char.ToUpperInvariant(singular[0]) + singular[1..];
                return definition => definition.HasType(type);
            // "Spend this mana only to cast noncreature spells." (Immortus)
            case "noncreature": return definition => !definition.HasType(MagicCardTypes.Creature);
            case "nonland": return definition => !definition.HasType(MagicCardTypes.Land);
            case "legendary": return definition => definition.HasType("Legendary");
            case "colorless": return definition => definition.ManaColors.Count == 0;
            case "multicolored": return definition => definition.ManaColors.Distinct().Count() > 1;
            case "monocolored": return definition => definition.ManaColors.Distinct().Count() == 1;
        }
        // A subtype ("Dragon", "Equipment", "Chandra"); a changeling has every creature type.
        if (singular.Length > 1 && char.IsUpper(singular[0]) && singular.All(char.IsLetter))
        {
            var creatureType = CreatureTypes.All.Contains(singular);
            return definition => definition.Types.Any(type => type == singular) || creatureType && definition.HasKeyword(MagicKeywords.Changeling);
        }
        return null;
    }
}

/// <summary>"{T}: Add {C}{C}. Spend this mana only to cast ...": the mana the inner instructions add is restricted (MagicMana).</summary>
internal sealed class RestrictedManaEffect(string restriction, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal string Restriction { get; } = restriction;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => $"mana-only:{Restriction}:" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => string.Join(", ", Inner.Select(effect => effect.Describe())) + "; spend this mana only " + Restriction;

    /// <summary>The ability as its inner mana instructions (for the color choices those offer, DualManaChoices).</summary>
    internal static ActivatedAbility Unwrap(ActivatedAbility ability) =>
        ability.Effects is [RestrictedManaEffect restricted]
            ? new ActivatedAbility(ability.Id, ability.Name, ability.Costs, ability.Targets, restricted.Inner, ability.Text,
                ability.CanActivateOnSelf, ability.Activation, ability.IsManaAbility)
            : ability;

    public override void Resolve(EffectContext context)
    {
        using var restricted = MagicMana.Restricting(Restriction);
        foreach (var effect in Inner) EffectExecutor.Execute(effect, context);
    }
}
