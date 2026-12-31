// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Client.Presentation;

// Magic's reading of a district: lands, snow, colourless producers and the archetypes a table dresses for.
internal readonly partial record struct DistrictSignals
{

    private static bool Has(CardView c, string token) => c.Types.Any(group =>
        group.Equals(token,StringComparison.OrdinalIgnoreCase) ||
        (group.Contains(' ') && group.Split(' ',StringSplitOptions.RemoveEmptyEntries).Contains(token,StringComparer.OrdinalIgnoreCase)));

    private static readonly char[] AbilityBreaks = ['$', '\n', '\r'];
    private static string[] PrintedAbilities(CardView c) => c.OracleText.Split(AbilityBreaks,StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    private static bool AddsColourless(string ability)
    {
        // Read the production clause, never a cost, granted ability or card colour. Further
        // sentences (e.g. Ancient Tomb's damage) do not change what the first one produces.
        var line = ability.AsSpan();
        int colon = line.IndexOf(':');
        if (colon < 0) return false;
        var tap = line[..colon].Trim();
        if (!tap.Equals("{T}",StringComparison.OrdinalIgnoreCase) && !tap.Equals("{tap}",StringComparison.OrdinalIgnoreCase)) return false;
        var output = line[(colon+1)..].TrimStart();
        if (!output.StartsWith("Add ",StringComparison.OrdinalIgnoreCase)) return false;
        output = output[4..];
        if (!output.StartsWith("{C}",StringComparison.OrdinalIgnoreCase)) return false;
        do { output = output[3..]; } while (output.StartsWith("{C}",StringComparison.OrdinalIgnoreCase));
        return !output.IsEmpty && output[0]=='.';
    }
    private static bool Face(CardView c, string keyword) => c.Keywords.Contains(keyword,StringComparer.OrdinalIgnoreCase)
        || (c.OracleText.Contains(keyword,StringComparison.OrdinalIgnoreCase) && PrintedAbilities(c).Any(line =>
            line.Equals(keyword,StringComparison.OrdinalIgnoreCase) || line.StartsWith(keyword+" (",StringComparison.OrdinalIgnoreCase)));

    static partial void GameNight(IReadOnlyList<CardView> cards, ref bool night) =>
        night = cards.Any(c=>Face(c,"Nightbound")) && !cards.Any(c=>Face(c,"Daybound"));

    static partial void ReadGame(IReadOnlyList<CardView> cards, PlayerId seat, EnvironmentWeights colours, bool night, ref DistrictSignals district)
    {
        Span<int> signals=stackalloc int[10]; signals.Clear();
        int snow=0, tron=0, lands=0, colourlessLands=0;
        foreach(var c in cards)
        {
            if(c.Controller!=seat) continue;
            bool land=Has(c,"Land"), creature=Has(c,"Creature");
            if(Has(c,"Snow") || (land && c.Name is ("Snow-Covered Plains" or "Snow-Covered Island" or "Snow-Covered Swamp" or "Snow-Covered Mountain" or "Snow-Covered Forest" or "Snow-Covered Wastes"))) snow++;
            if(land)
            {
                lands++;
                if(Has(c,"Plains") || c.Name is "Plains" or "Snow-Covered Plains") signals[1]++;
                tron |= c.Name switch { "Urza's Mine"=>1,"Urza's Power Plant"=>2,"Urza's Tower"=>4,_=>0 };
            }
            // Being an artifact, having no colour or costing generic mana does not produce {C}.
            if((land && c.Name is ("Wastes" or "Snow-Covered Wastes" or "Eldrazi Temple" or "Urza's Mine" or "Urza's Power Plant" or "Urza's Tower")) ||
                (c.OracleText.Contains("{C}",StringComparison.OrdinalIgnoreCase) && PrintedAbilities(c).Any(AddsColourless))) {
                signals[2]++; if (land) colourlessLands++;
            }
            if(creature && Has(c,"Sliver")) signals[3]++;
            if(creature && Has(c,"Werewolf")) signals[4]++;
            if(Has(c,"Artifact") && (c.Keywords.Any(k=>k.StartsWith("Affinity for artifacts",StringComparison.OrdinalIgnoreCase)) || c.Name is "Cranial Plating" or "Thought Monitor" or "Frogmite" or "Myr Enforcer" or "Sojourner's Companion")) signals[6]++;
            if(c.Name is "Guide of Souls" or "Galvanic Discharge" or "Amped Raptor" or "Aether Hub" or "Static Prison" or "Aetherworks Marvel" or "Volatile Stormdrake" || c.OracleText.Contains("{E}",StringComparison.OrdinalIgnoreCase)) signals[7]++;
            if(c.Name=="Amulet of Vigor") signals[8]++;
            if(creature && Has(c,"Eldrazi")) signals[9]++;
        }
        // Two distinct Urza pieces read as a works; a pile of duplicate Mines is not Tron.
        int parts=System.Numerics.BitOperations.PopCount((uint)tron);
        if(parts>=2) signals[5]=parts;
        int chosen=0, best=0;
        foreach(int id in new[]{9,5,8,7,6,4,3}) if(signals[id]>best){best=signals[id];chosen=id;}
        if(chosen==0) chosen=signals[2]>signals[1]?2:signals[1]>0?1:0;
        float mix=chosen switch {
            0=>0, 1=>Math.Clamp(.58f+.095f*signals[1],.58f,1)*signals[1]/Math.Max(1f,lands),
            2=>Math.Clamp(.64f+.10f*signals[2]-.25f*colours.Total,.38f,1f),
            _=>Math.Clamp(.64f+.095f*signals[chosen],.64f,.96f) };
        district = new(chosen,mix,Math.Clamp(snow*.24f+(snow>0?.23f:0),0,1),chosen==4 && night,signals[3]>0) { ColourlessLands=colourlessLands };
    }
}
