// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete printed removal spells with a fixed token instruction.</summary>
internal static partial class RemovalTokenSpellRecipe
{
    private sealed record Program(string Mana, MagicMana.ManaCost Price, IReadOnlyList<string> Types,
        TokenDefinitionSpec Token, IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects,
        IReadOnlyList<Printing> Printings);
    private sealed record Printing(string Set, string Number, string Text, string IdSuffix = "", string? Rarity = null);

    private const string AnyPermanent = "permanent";
    private const string Creature = "creature";
    private const string Nonland = "nonland permanent";
    private const string CreatureOrWalker = "creature or planeswalker";
    private const string ArtifactOrCreature = "artifact or creature";
    private const string ArtifactCreatureOrEnchantment = "artifact, creature, or enchantment";
    private const string CreatureEnchantmentOrWalker = "creature, enchantment, or planeswalker";

    private static readonly Dictionary<string, Program> ExilePrograms = new(StringComparer.Ordinal)
    {
        ["Angelic Ascension"] = Create("{1}{W}", 1, [MagicColors.White], [MagicCardTypes.Instant], CreatureOrWalker,
            "a 4/4 white Angel creature token with flying", ("Core Set 2021", "3")),
        ["Secure the Scene"] = Create("{4}{W}", 4, [MagicColors.White], [MagicCardTypes.Sorcery], Nonland,
            "a 1/1 white Soldier creature token", ("Core Set 2021", "35")),
        ["Reduce to Memory"] = Create("{1}{W}{W}", 1, [MagicColors.White, MagicColors.White], [MagicCardTypes.Sorcery, "Lesson"], Nonland,
            "a 3/2 red and white Spirit creature token", ("Strixhaven: School of Mages", "25")),
        ["Resculpt"] = Create("{1}{U}", 1, [MagicColors.Blue], [MagicCardTypes.Instant], ArtifactOrCreature,
            "a 4/4 blue and red Elemental creature token", ("Strixhaven: School of Mages", "51"), ("Commander Masters", "115"),
            ("Secrets of Strixhaven Commander", "201")),
        ["Buy Your Silence"] = Create("{4}{W}", 4, [MagicColors.White], [MagicCardTypes.Sorcery], Nonland,
            "a Treasure token", ("Streets of New Capenna", "6")),
        ["Zuko's Exile"] = Create("{5}", 5, [], [MagicCardTypes.Instant, "Lesson"], ArtifactCreatureOrEnchantment,
            "a Clue token", ("Avatar: The Last Airbender", "3")),
    };

    private static Program Create(string mana, int generic, MagicColors[] colors, string[] types, string target, string tokenText,
        params (string Set, string Number)[] printings) => Build(mana, generic, colors, types, target, tokenText,
            printings.Select(p => new Printing(p.Set, p.Number, $"Exile target {target}. Its controller creates {tokenText}.")).ToArray());

    private static Program Build(string mana, int generic, MagicColors[] colors, string[] types, string target, string tokenText,
        Printing[] printings, DestroyEffect? destroy = null, TokenDefinitionSpec? predefined = null, int tokenCount = 1,
        bool tokenForCaster = false)
    {
        var token = predefined ?? TokenDefinitionReader.Read("Create " + tokenText + ".")
            ?? throw new InvalidOperationException("A removal spell's printed token descriptor is unavailable.");
        IEffect[] effects = tokenForCaster
            ? [destroy ?? throw new ArgumentException("Caster token creation requires a destroy instruction.", nameof(destroy)), new CreateTokenEffect(token.DefinitionId, tokenCount)]
            : [new RemoveWithControllerTokenEffect(token.DefinitionId, tokenText, destroy, tokenCount)];
        return new Program(mana, new MagicMana.ManaCost(generic, Array.AsReadOnly(colors)), types, token,
            Array.AsReadOnly<ITargetSpec>([new TargetSpec("target " + target, (state, id) => MatchesTarget(state, id, target))]),
            Array.AsReadOnly(effects), printings);
    }

    private static bool MatchesTarget(MatchState state, CardInstanceId id, string target)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }) return false;
        bool Has(string type) => MagicRules.HasCurrentType(state, id, type);
        return target switch
        {
            AnyPermanent => true,
            Creature => Has(MagicCardTypes.Creature),
            Nonland => !Has(MagicCardTypes.Land),
            CreatureOrWalker => Has(MagicCardTypes.Creature) || Has(MagicCardTypes.Planeswalker),
            ArtifactOrCreature => Has(MagicCardTypes.Artifact) || Has(MagicCardTypes.Creature),
            ArtifactCreatureOrEnchantment => Has(MagicCardTypes.Artifact) || Has(MagicCardTypes.Creature) || Has(MagicCardTypes.Enchantment),
            CreatureEnchantmentOrWalker => Has(MagicCardTypes.Creature) || Has(MagicCardTypes.Enchantment) || Has(MagicCardTypes.Planeswalker),
            _ => false,
        };
    }

    internal static bool Knows(string name) => ExilePrograms.ContainsKey(name) || DestructionPrograms.ContainsKey(name);

    private static Program? Match(CardDefinition def) =>
        (ExilePrograms.TryGetValue(def.Name, out var program) || DestructionPrograms.TryGetValue(def.Name, out program))
        && def.Types.SequenceEqual(program.Types) && def.Keywords.Count == 0
        && def.PrintedManaCost == program.Mana && def.ManaValue == program.Price.Value
        && def.ManaColors.Count == program.Price.Colors.Count && def.ManaColors.Zip(program.Price.Colors).All(pair =>
            pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        && def.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && def.OracleText == def.RulesText
        && program.Printings.Any(p => p.Set == def.SetCode && p.Number == def.CollectorNumber && p.Text == def.OracleText
            && (p.Rarity is null || p.Rarity == def.Rarity)
            && def.Id == XmageCard.Slug(def.Name) + "|" + XmageCard.Slug(def.SetCode) + p.IdSuffix) ? program : null;

    internal static TokenDefinitionSpec? TokenOf(CardDefinition def) => Match(def)?.Token;

    internal static ICardAbility? ReadSpell(CardDefinition def) => Match(def) is { } program
        ? new ActivatedAbility(def.Id + ":spell", "Cast " + def.Name,
            [new MagicManaCost(program.Price)], program.Targets, program.Effects, def.OracleText) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition def) => Match(def) is { } program
        && IsProgram(def, pool.SpellEntryOf(def.Id), program)
        && pool.GetTargetSpecs(def).SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && SamePrice(pool.GetManaCost(def), program.Price)
        && pool.GetAbilities(def).Count == 0 && MagicCardPool.StaticEffectsOf(def).Count == 0;

    internal static bool IsRegisteredProgram(CardDefinition def, ICardAbility? ability) =>
        Match(def) is { } program && IsProgram(def, ability, program);

    private static bool IsProgram(CardDefinition def, ICardAbility? ability, Program program) =>
        ability is ActivatedAbility { IsManaAbility: false, Activation.Count: 0 } spell
        && spell.Id == def.Id + ":spell" && spell.Text == def.OracleText
        && spell.Targets.SequenceEqual(program.Targets, ReferenceEqualityComparer.Instance)
        && spell.Effects.SequenceEqual(program.Effects, ReferenceEqualityComparer.Instance)
        && spell.Costs is [MagicManaCost mana] && SamePrice(mana.Cost, program.Price);

    private static bool SamePrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);

    private sealed class RemoveWithControllerTokenEffect(string tokenId, string tokenText, DestroyEffect? destroy, int tokenCount)
        : EffectComponent, IDeclaresCardDependency
    {
        public override string Id => $"{destroy?.Id ?? "exile"}_with_controller_token:{tokenId}";
        public override string Describe() => $"{destroy?.Describe() ?? "exile target"}; its controller creates {tokenText}";
        public IEnumerable<string> DefinitionIds { get { yield return tokenId; } }

        public override void Resolve(EffectContext ctx)
        {
            if (ctx.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
            // Capture before removal clears the old controller. The token instruction doesn't require
            // destruction to succeed; regeneration and indestructible don't stop it (CR 608.2c, 609.3).
            var recipient = target.Controller;
            if (destroy is null) ctx.Runtime.ExileCardsTogether([target.Id]);
            else destroy.Resolve(ctx);
            for (var i = 0; i < tokenCount; i++)
                ctx.Runtime.CreateToken(tokenId, recipient, ZoneId.Battlefield);
        }
    }
}
