// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Which printed ability of a scheme an instruction runs.</summary>
internal enum SchemePart
{
    /// <summary>"When you set this scheme in motion, ..." (CR 701.32, 904.9).</summary>
    Motion,

    /// <summary>"At the beginning of your end step, ..."</summary>
    YourEndStep,

    /// <summary>"At the beginning of your opponents' end step, ..."</summary>
    OpponentsEndStep,

    /// <summary>"When a creature you control dies, abandon this scheme."</summary>
    CreatureYouControlDies,

    /// <summary>A static ability of a face-up scheme (CR 314.4, 904.8).</summary>
    Static,

    /// <summary>"At the beginning of your upkeep, ..."</summary>
    YourUpkeep,

    /// <summary>A scheme's second "When you set this scheme in motion" ability (two triggers from one event, CR 603.3b).</summary>
    SecondMotion,
}

/// <summary>
/// The program of one scheme ability: run by <see cref="MagicRules"/> when the ability resolves, never a
/// card-local listener (the same shape as the module's other rule instructions).
/// </summary>
internal sealed record SchemeInstruction(string Scheme, SchemePart Part) : IEffect
{
    public string Id => $"{ArchenemySchemes.DefinitionPrefix}{Scheme}:{Part}";
    public string Describe() => $"{Scheme}: {Part}";
}

/// <summary>A static ability of a face-up scheme, read where the module computes characteristics.</summary>
internal sealed record SchemeStaticEffect(string Scheme) : IEffect
{
    public string Id => $"{ArchenemySchemes.DefinitionPrefix}{Scheme}:static";
    public string Describe() => $"{Scheme}: static ability";
}

/// <summary>
/// The schemes the rules can run (CR 314, 904), each with the printed abilities it has, and the
/// definitions that put them into a match.
/// </summary>
/// <remarks>
/// <para>
/// <b>The list is code, never data.</b> A scheme is in <see cref="Implemented"/> only when every printed
/// ability of it runs exactly as its Oracle text says and a test proves it; the catalogue
/// (<see cref="SchemeCatalogue"/>) carries the text of all 102 printed schemes and makes none of them
/// playable by itself.
/// </para>
/// <para>
/// A scheme is a card in the command zone (CR 314.2) with no mana cost, colour or characteristics a
/// permanent has. Its definition is registered like a runtime token (present in the match's card
/// registry, never offered by deck lookup or catalogue search) and certified with the match's domain,
/// so a snapshot can restore a scheme and re-read its abilities by id and printed text.
/// </para>
/// </remarks>
internal static class ArchenemySchemes
{
    internal const string DefinitionPrefix = "magic.scheme:";
    internal const string SchemeType = "Scheme";
    internal const string OngoingSupertype = "Ongoing";

    /// <summary>The reminder paragraph ongoing schemes print; it is not an ability (CR 207.2).</summary>
    private static readonly string[] ReminderParagraphs =
    [
        "(An ongoing scheme remains face up until it's abandoned.)",
        "(An ongoing scheme remains face up.)",
    ];

    // Each implemented scheme and the parts of its printed abilities, in printed order. A scheme whose
    // abilities are not all listed here is not implemented. Behold the Power of Destruction and Running Is
    // Useless destroy their groups as one event (IEffectRuntime.DestroyPermanentsTogether, CR 701.8a, 603.10a).
    private static readonly Dictionary<string, SchemePart[]> Parts = new(StringComparer.Ordinal)
    {
        ["Feed the Machine"] = [SchemePart.Motion],
        ["Make Yourself Useful"] = [SchemePart.Motion],
        ["May Civilization Collapse"] = [SchemePart.Motion],
        ["My Forces Are Innumerable"] = [SchemePart.YourEndStep, SchemePart.OpponentsEndStep],
        ["No One Will Hear Your Cries"] = [SchemePart.Motion],
        ["Only Blood Ends Your Nightmares"] = [SchemePart.Motion],
        ["Pay Tribute to Me"] = [SchemePart.Motion],
        ["Surrender Your Thoughts"] = [SchemePart.Motion],
        ["The Fate of the Flammable"] = [SchemePart.Motion],
        ["Your Will Is Not Your Own"] = [SchemePart.Motion],
        ["Embrace My Diabolical Vision"] = [SchemePart.Motion],
        ["Evil Comes to Fruition"] = [SchemePart.Motion],
        ["I Delight in Your Convulsions"] = [SchemePart.Motion],
        ["Know Naught but Fire"] = [SchemePart.Motion],
        ["Look Skyward and Despair"] = [SchemePart.Motion],
        ["Mortal Flesh Is Weak"] = [SchemePart.Motion],
        ["Roots of All Evil"] = [SchemePart.Motion],
        ["The Iron Guardian Stirs"] = [SchemePart.Motion],
        ["The Mighty Will Fall"] = [SchemePart.Motion],
        ["This World Belongs to Me"] = [SchemePart.Motion],
        ["Your Fate Is Thrice Sealed"] = [SchemePart.Motion],
        ["Your Inescapable Doom"] = [SchemePart.YourEndStep],
        ["Your Puny Minds Cannot Fathom"] = [SchemePart.Motion],
        // Added with the second scheme round (MagicRules.SchemePrograms.cs).
        ["Behold the Power of Destruction"] = [SchemePart.Motion],
        ["Running Is Useless"] = [SchemePart.Motion],
        ["Every Dream a Nightmare"] = [SchemePart.Motion],
        ["Every Hope Shall Vanish"] = [SchemePart.Motion],
        ["Your Nightmares Are Delicious"] = [SchemePart.Motion],
        ["You Are Unworthy of Mercy"] = [SchemePart.Motion],
        ["My Wealth Will Bury You"] = [SchemePart.Motion],
        ["Rot Like the Scum You Are"] = [SchemePart.Motion],
        ["My Followers Ascend"] = [SchemePart.Motion],
        ["There Is No Refuge"] = [SchemePart.Motion],
        ["Realms Befitting My Majesty"] = [SchemePart.Motion],
        ["Perhaps You've Met My Cohort"] = [SchemePart.Motion],
        ["I Call on the Ancient Magics"] = [SchemePart.Motion],
        ["A Reckoning Approaches"] = [SchemePart.Motion],
        ["Dance, Pathetic Marionette"] = [SchemePart.Motion],
        ["Drench the Soil in Their Blood"] = [SchemePart.Motion],
        ["Behold My Grandeur"] = [SchemePart.Motion, SchemePart.SecondMotion],
        ["The Very Soil Shall Shake"] = [SchemePart.Static, SchemePart.CreatureYouControlDies],
        ["Fear My Authority"] = [SchemePart.Static, SchemePart.YourUpkeep],
        ["My Tendrils Run Deep"] = [SchemePart.Static, SchemePart.YourEndStep],
        ["Tooth, Claw, and Tail"] = [SchemePart.Motion],
        ["All Shall Smolder in My Wake"] = [SchemePart.Motion],
        ["Into the Earthen Maw"] = [SchemePart.Motion],
        ["Kneel Before My Legions"] = [SchemePart.Motion],
        ["Introductions Are in Order"] = [SchemePart.Motion],
        ["All in Good Time"] = [SchemePart.Motion],
        ["Time Bends to My Will"] = [SchemePart.Motion],
        ["Delight in the Hunt"] = [SchemePart.Motion],
        ["Nature Demands an Offering"] = [SchemePart.Motion],
        ["Your Plans Mean Nothing"] = [SchemePart.Motion],
    };

    // Targets chosen as the ability is put on the stack (CR 601.2c by way of 603.3d), by scheme.
    // "an opponent" is every other player for an archenemy: the archenemy is alone on their team (CR 904.2a)
    // and Supervillain Rumble is a free-for-all (904.12a), so "controlled by another player" is exact here.
    private static readonly Dictionary<string, Func<ITargetSpec[]>> MotionTargets = new(StringComparer.Ordinal)
    {
        ["Feed the Machine"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        ["May Civilization Collapse"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        ["Surrender Your Thoughts"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        ["The Fate of the Flammable"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        ["Make Yourself Useful"] = () => [OpponentCreature("target creature an opponent controls")],
        ["Your Will Is Not Your Own"] = () => [OpponentCreature("target creature an opponent controls")],
        ["Nature Demands an Offering"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        ["Your Plans Mean Nothing"] = () => [new SchemeTargetSlots([new SchemeTargetSlot("any number of target players", int.MaxValue,
            Player: new PlayerTargetSpec())])],
        ["Behold the Power of Destruction"] = () => [new PlayerTargetSpec(opponentsOnly: true)],
        // "up to one target creature": no target is a legal choice (CR 601.2c, 115.1d).
        ["There Is No Refuge"] = () => [UpToOneTarget.Mark(new TargetSpec("up to one target creature", (state, _, id) =>
            state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)))],
        // Several or "up to N" target words, chosen together (SchemeTargetSlots).
        ["Tooth, Claw, and Tail"] = () => [new SchemeTargetSlots([
            new SchemeTargetSlot("up to three target nonland permanents", 3, (state, id) => !IsType(state, id, MagicCardTypes.Land)),
        ])],
        ["All Shall Smolder in My Wake"] = () => [new SchemeTargetSlots([
            new SchemeTargetSlot("up to one target artifact", 1, (state, id) => IsType(state, id, MagicCardTypes.Artifact)),
            new SchemeTargetSlot("up to one target enchantment", 1, (state, id) => IsType(state, id, MagicCardTypes.Enchantment)),
            new SchemeTargetSlot("up to one target nonbasic land", 1, (state, id) => IsType(state, id, MagicCardTypes.Land)
                && !MagicRules.HasCurrentSupertype(state, id, "Basic")),
        ])],
        ["Into the Earthen Maw"] = () => [new SchemeTargetSlots([
            new SchemeTargetSlot("up to one target creature with flying", 1, (state, id) => IsType(state, id, MagicCardTypes.Creature)
                && MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Flying)),
            new SchemeTargetSlot("up to one target creature without flying", 1, (state, id) => IsType(state, id, MagicCardTypes.Creature)
                && !MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Flying)),
            new SchemeTargetSlot("up to one target opponent", 1, Player: new PlayerTargetSpec(opponentsOnly: true)),
        ])],
    };

    private static bool IsType(MatchState state, CardInstanceId id, string type) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } && MagicRules.HasCurrentType(state, id, type);

    private static TargetSpec OpponentCreature(string description) => new(description, (state, chooser, id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card && card.Controller != chooser
        && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature));

    /// <summary>The scheme names the rules can run, in catalogue order.</summary>
    internal static IReadOnlyList<string> Implemented { get; } = BuildImplemented();

    private static IReadOnlyList<string> BuildImplemented()
    {
        foreach (var name in Parts.Keys)
            if (SchemeCatalogue.Find(name) is null)
                throw new InvalidOperationException($"Implemented scheme {name} is not in the scheme catalogue.");
        return SchemeCatalogue.All.Where(card => Parts.ContainsKey(card.Name)).Select(card => card.Name).ToArray();
    }

    // ---------------------------------------------------------------------------------------- tokens

    /// <summary>The tokens implemented schemes create, read from their printed token phrases (CR 111.4).</summary>
    internal static readonly TokenDefinitionSpec Dragon = Token("create a 5/5 red Dragon creature token with flying");
    internal static readonly TokenDefinitionSpec Saproling = Token("create five 1/1 green Saproling creature tokens");
    internal static readonly TokenDefinitionSpec Golem = Token("create a 4/6 colorless Golem artifact creature token");
    internal static readonly TokenDefinitionSpec Plant = Token("create seven 0/1 green Plant creature tokens");
    internal static readonly TokenDefinitionSpec Elemental = Token("create seven 3/3 green Elemental creature tokens");
    internal static readonly TokenDefinitionSpec Horror = Token("create a 3/3 black Horror creature token");
    internal static readonly TokenDefinitionSpec Ooze = Token("create a 2/2 green Ooze creature token");
    internal static readonly TokenDefinitionSpec Scarecrow = Token("create a 4/4 colorless Scarecrow artifact creature token with vigilance");
    internal static TokenDefinitionSpec Treasure => TreasureSpellRecipe.Treasure;

    internal static IReadOnlyList<TokenDefinitionSpec> Tokens { get; } =
        [Dragon, Saproling, Golem, Plant, Elemental, Horror, Ooze, Scarecrow, TreasureSpellRecipe.Treasure];

    private static TokenDefinitionSpec Token(string sentence) =>
        TokenDefinitionReader.Read(sentence) ?? throw new InvalidOperationException($"The token phrase '{sentence}' does not read.");

    // ---------------------------------------------------------------------------------------- definitions

    internal static string Slug(string name) =>
        new string(name.ToLowerInvariant().Select(character => char.IsLetterOrDigit(character) ? character : '-').ToArray()).Trim('-');

    internal static string DefinitionId(string name) => DefinitionPrefix + Slug(name);

    internal static bool IsSchemeDefinitionId(string? definitionId) =>
        definitionId?.StartsWith(DefinitionPrefix, StringComparison.Ordinal) == true;

    /// <summary>The printed ability paragraphs of a scheme, without the ongoing reminder text.</summary>
    internal static IReadOnlyList<string> AbilityParagraphs(SchemeCard card)
    {
        var paragraphs = new List<string>();
        foreach (var line in card.OracleText.Split('\n'))
        {
            if (ReminderParagraphs.Contains(line, StringComparer.Ordinal)) continue;
            // A bulleted mode belongs to the modal ability printed above it (CR 700.2).
            if (line.StartsWith(ModeBullet, StringComparison.Ordinal) && paragraphs.Count > 0) paragraphs[^1] += "\n" + line;
            else paragraphs.Add(line);
        }
        return paragraphs;
    }

    private const string ModeBullet = "\u2022 ";

    /// <summary>The printed modes of a modal ability paragraph, without their bullets.</summary>
    internal static IReadOnlyList<string> ModesOf(string paragraph) =>
        paragraph.Split('\n').Where(line => line.StartsWith(ModeBullet, StringComparison.Ordinal)).Select(line => line[ModeBullet.Length..]).ToArray();

    // "When you set this scheme in motion, choose one —" (CR 700.2): the mode is chosen as the ability is put on the stack.
    private static readonly HashSet<string> ModalSchemes = new(StringComparer.Ordinal)
    {
        "Kneel Before My Legions", "Introductions Are in Order",
    };

    private static readonly Lazy<IReadOnlyDictionary<string, CardDefinition>> Definitions = new(BuildDefinitions);

    /// <summary>The definition of an implemented scheme, by printed name.</summary>
    internal static CardDefinition DefinitionOf(string name) =>
        Definitions.Value.TryGetValue(name, out var definition)
            ? definition
            : throw new InvalidOperationException($"The scheme '{name}' is not implemented.");

    private static IReadOnlyDictionary<string, CardDefinition> BuildDefinitions()
    {
        var result = new Dictionary<string, CardDefinition>(StringComparer.Ordinal);
        foreach (var name in Implemented)
        {
            var card = SchemeCatalogue.Find(name)!;
            var paragraphs = AbilityParagraphs(card);
            var parts = Parts[name];
            // The printed text and the program have to agree ability by ability: a paragraph without a
            // program would be a printed ability that silently never happens.
            if (paragraphs.Count != parts.Length)
                throw new InvalidOperationException(
                    $"The scheme {name} prints {paragraphs.Count} abilities but {parts.Length} are implemented.");
            var slug = Slug(name);
            var abilities = new List<ICardAbility>();
            for (var index = 0; index < parts.Length; index++)
                abilities.Add(Ability(slug, parts[index], paragraphs[index], name));
            result[name] = new CardDefinition
            {
                Id = DefinitionPrefix + slug,
                Name = card.Name,
                OracleText = card.OracleText,
                RulesText = card.OracleText,
                Types = card.IsOngoing ? [OngoingSupertype, SchemeType] : [SchemeType],
                Abilities = abilities,
                SetCode = card.Set,
                CollectorNumber = card.CollectorNumber,
                Tags = ["scheme"],
            };
        }
        return result;
    }

    private static ICardAbility Ability(string slug, SchemePart part, string text, string name)
    {
        var id = $"{DefinitionPrefix}{slug}:{part}";
        var instruction = new SchemeInstruction(slug, part);
        return part switch
        {
            SchemePart.Motion or SchemePart.SecondMotion => new TriggeredAbility(id, name, TriggerType.OnPlayerAction, [],
                part != SchemePart.Motion ? []
                    : ModalSchemes.Contains(name) ? [SchemeTargetSlots.ForModes(ModesOf(text))]
                    : MotionTargets.TryGetValue(name, out var targets) ? targets() : [], [instruction], text,
                needsOnBattlefield: false),
            SchemePart.YourEndStep or SchemePart.OpponentsEndStep => new TriggeredAbility(id, name, TriggerType.OnTurnEnd, [], [],
                [instruction], text, needsOnBattlefield: false, step: nameof(MagicPhase.End)),
            SchemePart.YourUpkeep => new TriggeredAbility(id, name, TriggerType.OnTurnStart, [], [],
                [instruction], text, needsOnBattlefield: false, step: nameof(MagicPhase.Upkeep)),
            SchemePart.CreatureYouControlDies => new TriggeredAbility(id, name, TriggerType.OnCreatureDied, [], [], [instruction], text,
                needsOnBattlefield: false),
            SchemePart.Static => new StaticAbility(id, name, [new SchemeStaticEffect(slug)], text),
            _ => throw new ArgumentOutOfRangeException(nameof(part)),
        };
    }

    /// <summary>
    /// Registers every implemented scheme and the tokens they create into a match's domain, where
    /// admission certifies them with the other runtime definitions.
    /// </summary>
    internal static void Register(MagicCardPool pool)
    {
        foreach (var name in Implemented)
            pool.RegisterRuntimeToken(DefinitionOf(name));
        foreach (var token in Tokens)
            pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(token));
    }

    /// <summary>Whether this is one of a scheme's own triggered abilities (the automatic placement path places it).</summary>
    internal static bool SupportsTrigger(CardDefinition definition, TriggeredAbility ability) =>
        IsSchemeDefinitionId(definition.Id) && definition.Abilities.Contains(ability)
        && ability.Effects is [SchemeInstruction];

    /// <summary>Whether a scheme's trigger chooses targets as it is put on the stack.</summary>
    internal static bool IsTargetedTrigger(TriggeredAbility ability) =>
        ability.Effects is [SchemeInstruction { Part: SchemePart.Motion }] && ability.Targets.Count > 0;

    internal static TriggeredAbility? AbilityOf(CardDefinition definition, SchemePart part) =>
        definition.Abilities.OfType<TriggeredAbility>().FirstOrDefault(ability => ability.Effects is [SchemeInstruction { } instruction]
            && instruction.Part == part);

    internal static bool IsOngoing(CardDefinition definition) => definition.Types.Contains(OngoingSupertype, StringComparer.Ordinal);
}
