// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Registers the token definitions a pool's cards actually mention.
/// </summary>
/// <remarks>
/// <para>
/// A token is a card the rules manufacture, so it needs a definition in the pool like any other -
/// and the definition has to be there before the effect runs, or
/// <see cref="IEffectRuntime.CreateToken"/> throws on an unknown id.
/// </para>
/// <para>
/// <b>Derived from what the interpreter read, not from a hand-written list.</b> A list of tokens is
/// a list that is wrong the moment a card prints a token nobody wrote down, and the failure is
/// silent: the effect resolves, the token is created, and it has no power. Scanning the pool's own
/// parsed text means a token exists exactly when a card asks for it, and the scan is the same code
/// that read the sentence, so the two cannot disagree.
/// </para>
/// <para>
/// <b>Registered once, keyed by the derived id.</b> Two cards that both print "a 2/2 white Cat
/// creature token" produce the same id and therefore the same definition, which is what makes them
/// the same token - see <see cref="TokenDefinitionSpec.DefinitionId"/> for why the id is derived
/// rather than assigned.
/// </para>
/// </remarks>
public static class TokenRegistry
{
    private const string ClueRulesText = "{2}, Sacrifice this token: Draw a card.";
    private const string BloodRulesText = "{1}, {T}, Discard a card, Sacrifice this artifact: Draw a card.";
    private const string TreasureRulesText = "{T}, Sacrifice this token: Add one mana of any color.";

    /// <summary>
    /// Registers every token definition this pool's cards mention, and returns how many.
    /// </summary>
    /// <param name="pool">The pool to add to. Already-registered ids are left alone.</param>
    /// <remarks>
    /// Scans the printed text rather than the read abilities, because a card may print a token in a
    /// chapter the interpreter cannot read yet - and registering the definition anyway costs nothing
    /// and means the token is there the moment the chapter becomes readable. What it must not do is
    /// the opposite: a token registered without a card that asks for it would be a permanent the
    /// rules can create but no card ever makes.
    /// </remarks>
    public static int RegisterAll(MagicCardPool pool)
    {
        ArgumentNullException.ThrowIfNull(pool);

        var specs = new Dictionary<string, TokenDefinitionSpec>(StringComparer.Ordinal);
        var definitions = pool.GetAllDefinitions();
        var registered = definitions.Select(definition => definition.Id).ToHashSet(StringComparer.Ordinal);

        // A text is read once for the shared pool, on several threads when a whole catalogue is new; a match only looks it up.
        var unread = definitions.Where(definition => !pool.HasReadTokensOf(definition)).ToArray();
        foreach (var _ in OrderedWork.Run(unread.Length, index => pool.TokensNamedBy(unread[index]))) { }

        foreach (var definition in definitions)
        {
            var mentions = pool.TokensNamedBy(definition);
            foreach (var emblemText in mentions.Emblems)
                Emblems.EnsureRegistered(pool, emblemText);
            foreach (var spec in mentions.Tokens)
                specs.TryAdd(spec.DefinitionId, spec);
            foreach (var spec in mentions.Sized)
                pool.RegisterSizedToken(spec);
        }

        // Every token a registered program names (also inside "you may", payments, modes): the one this reader produced for it,
        // when the sentence scan above did not see the sentence the same way the clause readers did.
        foreach (var definition in definitions)
            foreach (var effect in pool.ProgramEffects(definition.Id).SelectMany(effect => NestedEffects.Deep(effect)))
                if (effect is IDeclaresCardDependency declares)
                    foreach (var id in declares.DefinitionIds)
                        if (!registered.Contains(id) && !specs.ContainsKey(id) && TokenDefinitionReader.Seen.TryGetValue(id, out var named))
                            specs.TryAdd(id, named);
        // Modal spell modes are not part of ProgramEffects (the card's registered spell only announces the mode);
        // include their declared token dependencies too.
        foreach (var definition in definitions)
            if (pool.SharedPool.ModalSpellModes(definition) is { } modalModes) // read once for all matches, not once per domain
                foreach (var effect in modalModes.SelectMany(mode => mode.Ability.Effects).SelectMany(effect => NestedEffects.Deep(effect)))
                    if (effect is IDeclaresCardDependency declares)
                        foreach (var id in declares.DefinitionIds)
                            if (!registered.Contains(id) && !specs.ContainsKey(id) && TokenDefinitionReader.Seen.TryGetValue(id, out var named))
                                specs.TryAdd(id, named);

        // A quoted ability may itself create a token (Mitotic Slime's Oozes): those tokens are registered too.
        var pending = new Queue<TokenDefinitionSpec>(specs.Values.Where(spec => spec.QuotedText.Length > 0));
        while (pending.Count > 0)
            foreach (var sentence in Sentences(pending.Dequeue().QuotedText.Replace('$', '.')))
                if (TokenDefinitionReader.Read(sentence) is { } inner && specs.TryAdd(inner.DefinitionId, inner) && inner.QuotedText.Length > 0)
                    pending.Enqueue(inner);

        foreach (var spec in specs.Values)
        {
            if (!registered.Add(spec.DefinitionId))
                continue;

            // Keep token dependencies out of the deck catalogue and ordinary name lookup.
            pool.RegisterRuntimeToken(DefinitionOf(spec));
        }

        return specs.Count;
    }

    /// <summary>What one card's printed text asks the registry for, in the order it is printed.</summary>
    /// <param name="Emblems">The texts of the emblems it grants.</param>
    /// <param name="Tokens">The tokens it creates.</param>
    /// <param name="Sized">Those of them printed as X/X, read for X = 2: the match has to know them in every size.</param>
    internal sealed record Mentions(IReadOnlyList<string> Emblems, IReadOnlyList<TokenDefinitionSpec> Tokens, IReadOnlyList<TokenDefinitionSpec> Sized)
    {
        internal static readonly Mentions None = new([], [], []);
    }

    /// <summary>Reads the tokens and emblems one card's text names; a pure function of the definition.</summary>
    /// <remarks>Asked through <see cref="MagicCardPool.TokensNamedBy"/>, which keeps the answer: a match registers the tokens of the whole pool.</remarks>
    internal static Mentions ReadMentions(CardDefinition definition)
    {
        var emblems = new List<string>();
        var specs = new Dictionary<string, TokenDefinitionSpec>(StringComparer.Ordinal);
        var sized = new List<TokenDefinitionSpec>();
        // Emblems quoted anywhere in the text get their synthetic command-zone definition.
        foreach (var emblemText in Emblems.TextsIn(definition.OracleText))
            emblems.Add(emblemText);
        // Investigate names a predefined token instead of spelling out a Create instruction.
        if (InvestigateRecipe.NeedsClue(definition))
            specs.TryAdd(InvestigateRecipe.Clue.DefinitionId, InvestigateRecipe.Clue);
        if (EntryTokenLandRecipe.TokenOf(definition) is { } landToken)
            specs.TryAdd(landToken.DefinitionId, landToken);
        if (FlyingTokenLandRecipe.TokenOf(definition) is { } flying)
            specs.TryAdd(flying.DefinitionId, flying);
        if (CreatureEntryCountDrawRecipe.TokenOf(definition) is { } creatureToken)
            specs.TryAdd(creatureToken.DefinitionId, creatureToken);
        if (TheHiveRecipe.TokenOf(definition) is { } wasp)
            specs.TryAdd(wasp.DefinitionId, wasp);
        if (FixedTokenLandRecipe.TokenOf(definition) is { } fixedToken)
            specs.TryAdd(fixedToken.DefinitionId, fixedToken);
        if (RemovalTokenSpellRecipe.TokenOf(definition) is { } removalToken)
            specs.TryAdd(removalToken.DefinitionId, removalToken);
        if (SpellRestrictionRecipe.CounterFollowupTokenOf(definition) is { } counterToken)
            specs.TryAdd(counterToken.DefinitionId, counterToken);
        // Explicit recipes may recognize an instruction the generic sentence scanner cannot.
        if (definition.Name == GoblinGatheringRecipe.Name && GoblinGatheringRecipe.TokenOf(definition) is { } goblin)
            specs.TryAdd(goblin.DefinitionId, goblin);
        if (definition.Name == ConfrontTheAssaultRecipe.Name && ConfrontTheAssaultRecipe.TokenOf(definition) is { } spirit)
            specs.TryAdd(spirit.DefinitionId, spirit);
        if (definition.Name == FlurryOfWingsRecipe.Name && FlurryOfWingsRecipe.TokenOf(definition) is { } birdSoldier)
            specs.TryAdd(birdSoldier.DefinitionId, birdSoldier);
        if (FixedEntryTokenRecipe.SingleTokenOf(definition) is { } entryToken)
            specs.TryAdd(entryToken.DefinitionId, entryToken);
        foreach (var groupToken in FixedEntryTokenRecipe.MixedTokensOf(definition))
            specs.TryAdd(groupToken.DefinitionId, groupToken);
        if (BrackishBlunderRecipe.CreatesMap(definition) || AdditionalSacrificeDrawRecipe.CreatesMap(definition))
            specs.TryAdd(MapTokenRecipe.Token.DefinitionId, MapTokenRecipe.Token);
        if (DivertDisasterRecipe.CreatesLander(definition))
            specs.TryAdd(DivertDisasterRecipe.Lander.DefinitionId, DivertDisasterRecipe.Lander);
        foreach (var keywordToken in LivingWeapon.TokensOf(definition))
            specs.TryAdd(keywordToken.DefinitionId, keywordToken);
        foreach (var keywordToken in JobSelect.TokensOf(definition))
            specs.TryAdd(keywordToken.DefinitionId, keywordToken);
        foreach (var targetedToken in TargetedTriggerBody.TargetPlayerTokensOf(definition))
            specs.TryAdd(targetedToken.DefinitionId, targetedToken);
        // Afterlife N spells its Spirit token only in the keyword's reminder text.
        if (ExactTriggerFallback.AfterlifeToken(definition) is { } afterlifeSpirit)
            specs.TryAdd(afterlifeSpirit.DefinitionId, afterlifeSpirit);
        if (ZoneChangeReplacements.DeathTokenOf(definition) is { } deathReplacementToken)
            specs.TryAdd(deathReplacementToken.DefinitionId, deathReplacementToken);
        if (FixedDeathTokenRecipe.TokenOf(definition) is { } deathToken)
            specs.TryAdd(deathToken.DefinitionId, deathToken);
        if (SpellCastGrowthRecipe.TokenOf(definition) is { } castToken)
            specs.TryAdd(castToken.DefinitionId, castToken);
        if (BattleCryRecipe.TokenOf(definition) is { } entryDeathToken)
            specs.TryAdd(entryDeathToken.DefinitionId, entryDeathToken);
        if (RaidEntryRecipe.TokenOf(definition) is { } raidToken)
            specs.TryAdd(raidToken.DefinitionId, raidToken);
        if (OmenEnchantmentRecipe.TokenOf(definition) is { } omenToken)
            specs.TryAdd(omenToken.DefinitionId, omenToken);
        if (HangarbackWalkerRecipe.TokenOf(definition) is { } thopter)
            specs.TryAdd(thopter.DefinitionId, thopter);
        if (ChasmSkulkerTriggers.TokenOf(definition) is { } squid)
            specs.TryAdd(squid.DefinitionId, squid);
        if (PublicDiscardActivationRecipe.TokenOf(definition) is { } saproling)
            specs.TryAdd(saproling.DefinitionId, saproling);
        if (definition.Id == MyrIncubatorRecipe.Printing && MyrIncubatorRecipe.Matches(definition))
            specs.TryAdd(MyrIncubatorRecipe.Token.DefinitionId, MyrIncubatorRecipe.Token);
        // Fisher's Talent creates its Fish conditionally and replaces it twice; neither sentence
        // is a plain create instruction the scan below can register.
        foreach (var fisherToken in TokenReplacement.TokensOf(definition))
            specs.TryAdd(fisherToken.DefinitionId, fisherToken);
        // Curse of the Swine's Boar token is put onto the battlefield by each exiled
        // creature's controller, never spelled as a create instruction.
        if (CurseOfTheSwineRecipe.Matches(definition))
            specs.TryAdd(CurseOfTheSwineEffect.BoarToken.DefinitionId, CurseOfTheSwineEffect.BoarToken);
        // Crib Swap's Shapeshifter token is created by the exiled creature's controller.
        if (CribSwapRecipe.Matches(definition))
            specs.TryAdd(CribSwapEffect.ShapeshifterToken.DefinitionId, CribSwapEffect.ShapeshifterToken);
        // Terastodon's Elephant token is created by its controller, never spelled as a create instruction.
        if (definition.OracleText.Contains("puts a 3/3 green Elephant creature token onto the battlefield", StringComparison.Ordinal)
            && TokenDefinitionReader.Read("Create a 3/3 green Elephant creature token.") is { } elephant)
            specs.TryAdd(elephant.DefinitionId, elephant);
        // "Incubate N" names the Incubator token without spelling its create instruction.
        if (System.Text.RegularExpressions.Regex.IsMatch(definition.OracleText, @"\bincubate (?:\d|X)\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            specs.TryAdd(IncubateToken.Token.DefinitionId, IncubateToken.Token);
        // "Each player creates a Food token" (Party Dude) and a Food created inside a death
        // sentence (Scavenger's Talent) never spell a plain create instruction either.
        if (definition.OracleText.Contains("creates a Food token", StringComparison.Ordinal)
            || definition.OracleText.Contains("create a Food token", StringComparison.Ordinal)
            && definition.OracleText.Contains("die, create a Food token", StringComparison.Ordinal))
            specs.TryAdd(FoodTokenRecipe.Token.DefinitionId, FoodTokenRecipe.Token);

        // Old explicit quoted abilities contain periods that the generic sentence scan splits.
        if (TreasureSpellRecipe.CreatesPredefinedTreasure(definition)
            || AdditionalDiscardTreasureRecipe.CreatesPredefinedTreasure(definition)
            || definition.Name == VariableEntryCreatureFollowups.Goldvein && VariableEntryCreatureRecipe.Matches(definition))
        {
            var treasure = TokenDefinitionReader.Read("Create a Treasure token.")!;
            specs.TryAdd(treasure.DefinitionId, treasure);
        }

        // Amass (CR 701.47a) creates a 0/0 black [type] Army token when its controller has no Army (AmassEffect).
        foreach (System.Text.RegularExpressions.Match amass in System.Text.RegularExpressions.Regex.Matches(definition.OracleText,
                     @"\b[Aa]mass(?:es)? (?:(?<type>[A-Z][a-z]+) )?(?:\d+|X)\b"))
        {
            var type = amass.Groups["type"].Success ? amass.Groups["type"].Value : "Zombies";
            type = type.EndsWith("ves", StringComparison.Ordinal) ? type[..^3] + "f" : type.TrimEnd('s');
            if (TokenDefinitionReader.Read($"Create a 0/0 black {type} Army creature token.") is { } army)
                specs.TryAdd(army.DefinitionId, army);
        }

        foreach (var sentence in Sentences(TokenDefinitionReader.WithQuotedAbilities(definition.OracleText)))
        {
            // A counted or announced amount ("create X ... tokens", "create a ... token for each ...") makes the same token.
            // "create a 1/1 white Soldier creature token, then attach ~ to it" makes the token the sentence without its attachment.
            foreach (var candidate in Counted(sentence).Prepend(sentence)
                         .Append(System.Text.RegularExpressions.Regex.Replace(sentence, @",? (?:then|and) attach [^.$]+? to it(?=\.|\$|\z)", "")))
            {
                if (TokenDefinitionReader.Read(candidate) is not { } spec)
                    continue;

                specs.TryAdd(spec.DefinitionId, spec);
                if (sentence.Contains(" X/X ", StringComparison.Ordinal) && spec is { Power: 2, Toughness: 2 }) sized.Add(spec);
                break;
            }
        }
        return emblems.Count == 0 && specs.Count == 0 ? Mentions.None : new Mentions(emblems, specs.Values.ToArray(), sized);
    }

    /// <summary>The text split on full stops outside double quotes: a quoted token ability keeps its own periods.</summary>
    internal static IEnumerable<string> Sentences(string text)
    {
        var start = 0;
        var quoted = false;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '"') quoted = !quoted;
            else if (text[index] == '.' && !quoted)
            {
                yield return text[start..index];
                start = index + 1;
            }
        }
        if (start < text.Length) yield return text[start..];
    }

    /// <summary>The tokens with quoted abilities this card's text creates (their abilities must be supported too).</summary>
    internal static IEnumerable<TokenDefinitionSpec> QuotedTokensOf(CardDefinition definition)
    {
        if (!definition.OracleText.Contains('"')) yield break;
        foreach (var sentence in Sentences(TokenDefinitionReader.WithQuotedAbilities(definition.OracleText)))
            foreach (var candidate in Counted(sentence).Prepend(sentence))
                if (TokenDefinitionReader.Read(candidate) is { QuotedText.Length: > 0 } spec)
                {
                    yield return spec;
                    break;
                }
    }

    private static IEnumerable<string> Counted(string sentence)
    {
        var template = sentence.Contains(" for each ", StringComparison.Ordinal) || sentence.Contains("where X is", StringComparison.Ordinal)
            ? CountedAmount.TemplateOf(sentence.Trim() + ".")?.TrimEnd('.') : null;
        // Any other "where X is ..." (your life total, the greatest power among ...) counts the same token too.
        var text = template ?? AnnouncedXSpell.WithoutWhereX(sentence);
        return text.Contains('X') ? AnnouncedXSpell.TextsFor(text, 2) : template is null ? [] : [template];
    }

    /// <summary>
    /// The card definition a token spec describes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A real definition and not a synthetic one, because everything downstream reads definitions:
    /// power comes from the stats, colour from the type line, keywords from the keyword list. A token
    /// that carries its power in a field only the token code reads is a permanent the rest of the
    /// engine cannot see.
    /// </para>
    /// <para>
    /// The type line is the printed one, and that is what makes "Artifact Creature" work: a rule
    /// that counts artifacts has to see a token that says it is one. The type name is also in the
    /// list, because the creature type is what "a 2/2 white Cat" means and a rule about Cats has to
    /// find it.
    /// </para>
    /// </remarks>
    // A token printed "with prowess" carries the keyword; its trigger is the cast-trigger rewrite of
    // the printed prowess line (ExactTriggerFallback), hung on this token's own definition id.
    private static ICardAbility[] WithProwess(TokenDefinitionSpec spec, List<string> types, ICardAbility[] abilities)
    {
        if (!spec.Keywords.Contains(MagicKeywords.Prowess, StringComparer.OrdinalIgnoreCase)) return abilities;
        var synth = new XmageCard
        {
            Name = spec.IsCreature && spec.UseDefaultCreatureName ? spec.Name + " Token" : spec.Name,
            Types = types.ToArray(),
        };
        if (ExactTriggerFallback.Read(synth, "Prowess", 0) is not { } prowess) return abilities;
        return [.. abilities, new TriggeredAbility($"{spec.DefinitionId}:prowess", prowess.Name, prowess.Trigger, prowess.Costs,
            prowess.Targets, prowess.Effects, prowess.Text, prowess.Conditions, prowess.NeedsOnBattlefield, prowess.Step)];
    }

    public static CardDefinition DefinitionOf(TokenDefinitionSpec spec)
    {
        var typen = new List<string>(spec.Types);

        // A declared name is not a subtype. The plain-token reader already supplies its subtypes.

        var stats = spec.Power is { } power
            ? new CardStats(power, spec.Toughness ?? power)
            : CardStats.Empty;

        var quotedRead = TokenDefinitionReader.ReadQuoted(spec);
        var quotedAbilities = quotedRead?.Abilities;
        var quotedKeywords = quotedRead?.Keywords;
        var rulesText = new List<string>();
        if (spec.Toxic is { } toxic) rulesText.Add("Toxic " + toxic.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (quotedAbilities is not null) rulesText.Add(spec.QuotedText);
        var oracleText = spec.IsPredefinedClue ? ClueRulesText : spec.IsPredefinedTreasure ? TreasureRulesText
            : spec.IsPredefinedLander ? LanderTokenRecipe.Text
            : spec.IsPredefinedFood ? FoodTokenRecipe.Text
            : spec.IsPredefinedMap ? MapTokenRecipe.Text
            : spec.IsPredefinedBlood ? BloodRulesText
            : rulesText.Count > 0 ? string.Join("$", rulesText) : spec.Describe();
        // An Equipment token's printed equip cost rides in its rules text so the ordinary equipment
        // reader finds it ("Equipped creature gets +1/+1.$Equip {2}"). The quoted stat line is the
        // base even when the generic reader could not read it as card text (it is equipment text).
        if (spec.EquipCost is not null)
        {
            if (spec.QuotedText.Length > 0 && !oracleText.Contains(spec.QuotedText, StringComparison.Ordinal))
                oracleText = spec.QuotedText;
            oracleText += (oracleText.EndsWith('.') ? "" : ".") + "$Equip " + spec.EquipCost;
        }
        ICardAbility[] abilities = spec.IsPredefinedClue
                ? new ICardAbility[] { new ActivatedAbility(spec.DefinitionId + ":draw", "Sacrifice Clue",
                    [new ResourceCost("mana", 2), new SacrificeCost(1)], Array.Empty<ITargetSpec>(),
                    [new DrawCardsEffect(1)], ClueRulesText) }
                : spec.IsPredefinedTreasure
                ? new ICardAbility[] { new ActivatedAbility(spec.DefinitionId + ":mana", "Sacrifice Treasure",
                    [new TapCost(), new SacrificeCost(1)], Array.Empty<ITargetSpec>(),
                    [new AddAnyManaEffect()], TreasureRulesText, isManaAbility: true) }
                : spec.IsPredefinedLander ? [LanderTokenRecipe.Ability(spec.DefinitionId)]
                : spec.IsPredefinedFood ? [FoodTokenRecipe.Ability()]
                : spec.IsPredefinedMap ? [MapTokenRecipe.Ability()]
                : spec.IsPredefinedBlood
                ? new ICardAbility[] { new ActivatedAbility(spec.DefinitionId + ":rummage", "Sacrifice Blood",
                    [new ResourceCost("mana", 1), new TapCost(), new SelectedCardsCost(false, "card", 1) { Mode = SelectedCardsMode.Discard },
                        new SacrificeCost(1)], Array.Empty<ITargetSpec>(), [new DrawCardsEffect(1)], BloodRulesText) }
                : WithProwess(spec, typen, quotedAbilities is not null ? quotedAbilities.ToArray() : []);
        var tokenName = spec.IsCreature && spec.UseDefaultCreatureName ? spec.Name + " Token" : spec.Name;
        if (spec.EquipCost is not null)
        {
            var interim = new CardDefinition
            {
                Id = spec.DefinitionId, Name = tokenName, OracleText = oracleText, Types = typen,
            };
            if (EquipmentAttachment.ReadAbility(interim) is { } equipAbility
                && abilities.All(ability => ability.Id != equipAbility.Id))
                abilities = [.. abilities, equipAbility];
        }
        return new CardDefinition
        {
            Id = spec.DefinitionId,
            Name = tokenName,
            OracleText = oracleText,

            Types = typen,
            Keywords = quotedKeywords is null ? spec.Keywords : spec.Keywords.Concat(quotedKeywords).Distinct(StringComparer.Ordinal).ToArray(),
            Abilities = abilities,
            Stats = stats,
            ManaColors = spec.Colours.Where(color => !string.Equals(color, "colorless", StringComparison.OrdinalIgnoreCase))
                .Select(color => Enum.TryParse<MagicColors>(color, true, out var parsed) ? parsed.ToString() : color).ToArray(),
            ManaValue = 0,
            PrintedManaCost = string.Empty,
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
            {
                ["token"] = System.Text.Json.JsonSerializer.SerializeToElement("true"),
                ["printedPower"] = System.Text.Json.JsonSerializer.SerializeToElement((spec.Power ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
                ["printedToughness"] = System.Text.Json.JsonSerializer.SerializeToElement((spec.Toughness ?? 0).ToString(System.Globalization.CultureInfo.InvariantCulture)),
            },
        };
    }
}
