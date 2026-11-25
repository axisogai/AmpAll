package io.github.zz9pa.amplifree.ui.graphic

/**
 * The real equipment each Amplifi model is based on, written "Brand - Model", from Line 6's public page
 * "Amplifi full list of amps and effects". Shown under each model name in the pickers and in the graphic editor.
 * Brand names belong to their owners and are used only to identify the modelled equipment.
 * Note: the upstream project's NOTICE.md covers display names only; this file is an addition of this fork.
 */
object Equivalences {
    private val AMPS = mapOf(
        "AngelPBall" to "ENGL - 2002 Powerball, channel 2 (Soft Lead)",
        "BlackfaceLux" to "Fender - Blackface Deluxe Reverb",
        "BlackfaceVibro" to "Fender - Vibroverb 6G16 2x10",
        "BomberUber" to "Bogner - 2002 Uberschall",
        "BomberXTC" to "Bogner - 2002 Ecstasy",
        "BritGain18" to "Marshall - 1974X",
        "BritGainJ2000" to "Marshall - OD2 channel of 2003 JCM 2000",
        "BritGainJ2000_2" to "Prescription Electronics - 2003 Marshall JCM2000 with front end driven by Germ pedal",
        "BritGainJ800" to "Marshall - 1990 JCM-800",
        "BritGainJ900Clean" to "Marshall - Clean channel of 1992 JCM-900",
        "BritGainJ900Dist" to "Marshall - Lead channel of 1992 JCM-900",
        "BritGainSilverJ" to "Marshall - Silver Jubilee",
        "BritJMPre" to "Marshall - JMP-1",
        "BritPlexi45" to "Marshall - JTM-45 'block logo' head",
        "BritPlexiBass100" to "Marshall - Input I of 1968 Super Bass Plexi head",
        "BritPlexiJumpLead" to "Marshall - 'Plexi' Super Lead (Channel I and II jumpered)",
        "BritPlexiLead100" to "Marshall - 'Plexi' Super Lead",
        "BritPlexiLead200" to "Marshall - Input I of 1969 Major",
        "BritPlexiVariac" to "Marshall - 100 watt Super Lead",
        "CaliCrunch" to "Mesa/Boogie - Drive channel of Mark II-C+",
        "CaliDiamondPlate" to "Mesa/Boogie - Channel 3 of 2001 Triple Rectifier Solo Head",
        "CitrusD30" to "Orange - 2005 AD30TC",
        "ClassA15" to "Vox - Channel 1 of AC-15",
        "ClassA30Fawn" to "Vox - Normal channel of Non Top Boost AC-30",
        "ClassA30TopBoost" to "Vox - AC-30 Top Boost",
        "Connor50" to "Cornford - 2003 mk50h",
        "DeityCrunch" to "Diezel - Channel 3 of 2003 VH4",
        "DeityLead" to "Diezel - Channel 4 of 2003 VH4",
        "DeitySon" to "Diezel - 2003 Herbert",
        "DoubleShow" to "Fender - Dual Showman",
        "DoubleVerb" to "Fender - Blackface Twin Reverb",
        "GibtoneExpo" to "Gibson - Model GA-18T Explorer",
        "Hiway100" to "Hiwatt - DR-103",
        "JazzClean" to "Roland - JC-120",
        "Line6BigBottom" to "Mesa/Boogie / Rivera - Triple Rectifier + Los Lobottom",
        "Line6Boutique1" to "Dumble - Clean channel of Overdrive Special",
        "Line6Fuzz" to "Arbiter - Fuzz Face",
        "Line6JTS_45" to "Marshall / Fender - JTM 45 (preamp) + '58 Tweed Bassman (power amp)",
        "Line6ModernHiGain" to "Soldano - X88R",
        "Line6Purge" to "Marshall - JMP-1 preamp",
        "Line6Sparkle" to "Fender - '58 Tweed Bassman (preamp) + Bandmaster (power amp)",
        "Line6Twang" to "Fender - '65 Blackface Deluxe Reverb (preamp) + '58 Bassman (power amp)",
        "MatchChief" to "Matchless - Chieftain",
        "MatchD30" to "Matchless - DC-30",
        "MiniDouble" to "Fender - Mini-Twin",
        "MississippiCriminal" to "Peavey - Lead channel of 2002 5150 MkII",
        "SilverfaceBass" to "Fender - Bassman Head with 2x15 closed back cab (JBL speakers)",
        "SmallTweed" to "Fender - \"Wide Panel\" Deluxe Reverb",
        "Solo100Head" to "Soldano - SLO-100",
        "SuperO" to "Supro - S6616",
        "SuperOThunder" to "Supro - Thunderbolt",
        "TinyTweed" to "Fender - Tweed Champ",
        "TreadplateDual" to "Mesa/Boogie - Channel 3 of Dual Rectifier Solo head",
        "TweedBMan" to "Fender - Bassman 4x10 Combo",
        "TwoTone" to "Gretsch - 6156",
        "WishbookSilver12" to "Silvertone - Twin Twelve head and cabinet combination",
        "ZenMaster" to "Budda - Twinmaster 2x12 combo",
    )

    private val EFFECTS = mapOf(
        "AnalogChorus" to "Boss - CE-1 Chorus Ensemble",
        "AnalogDelay" to "Boss - DM2",
        "AnalogDelay_Mod" to "Electro-Harmonix - Deluxe Memory Man",
        "AnalogSquareChorus" to "Boss - CE-1 Chorus Ensemble",
        "AutoWah" to "Mu-Tron - III envelope follower",
        "BassOverdrive" to "Tech 21 - Bass Sans Amp",
        "BiasTremolo" to "Vox - 1960 AC-15 Tremolo",
        "BlueComp" to "Boss - CS-1 Compression Sustainer, treble switch off",
        "BlueCompTreb" to "Boss - CS-1 Compression Sustainer, treble switch on",
        "ClassicDistortion" to "ProCo - Rat",
        "DingoTron" to "Mu-Tron - III, down switch on",
        "FacialFuzz" to "Arbiter - Fuzz Face",
        "FuzzPi" to "Electro-Harmonix - Big Muff Pi",
        "JetFlanger" to "A/DA - \"studio quiet\" Flanger",
        "KillerZ" to "Boss - Metal Zone",
        "Line6BronzeMaster" to "Maestro - Bass Brassmaster",
        "MultiHeadDelay" to "Roland - RE-101 Space Echo",
        "OctaveFuzz" to "Tycobrahe - Octavia",
        "OptoTremolo" to "Fender - Optical tremolo of blackface amps (e.g. '64 Deluxe Reverb)",
        "Phaser" to "MXR - Phase 90",
        "RedComp" to "MXR - Dyna Comp",
        "RotaryDrum" to "Fender - Vibratone",
        "RotaryDrum_Horn" to "Leslie - 145",
        "Screamer" to "Ibanez - Tube Screamer",
        "SynthAnalog" to "Moog / ARP - synth filter style",
        "SynthLead" to "Moog / ARP / Sequential Circuits - analog monophonic synth leads",
        "SynthString" to "ARP - Solina String Ensemble and Elka Synthex",
        "TapeEcho" to "Maestro - EP-3 Echoplex",
        "TubeDrive" to "Chandler - Tube Driver",
        "TubeEcho" to "Maestro - 1963 EP-1",
        "UVibe" to "Shin-ei - Uni-Vibe",
        "VettaComp" to "Line 6 - Vetta II",
        "VettaJuice" to "Line 6 - Vetta II",
    )

    private val WAHS = mapOf(
        "Chrome" to "Vox - V847 (reissue of 1967 Vox V846)",
        "ChromeCustom" to "Vox - Modded V847",
        "Colorful" to "Colorsound - Wah part of vintage Wah-Fuzz",
        "Conductor" to "Maestro - Boomerang",
        "Fassel" to "Jen Electronics - Cry Baby Super",
        "Line6Vetta" to "Line 6 - original PODxt / Vetta wah",
        "Throaty" to "RMC - Real McCoy 1",
        "Weeper" to "Arbiter - Cry Baby",
    )

    private val CABS = mapOf(
        "1x10Gibtone" to "Gibson - 1x10",
        "1x12Blackface" to "Fender - 1964 Blackface Deluxe",
        "1x12Cali" to "Mesa/Boogie - 1x12",
        "1x12ClassA" to "Vox - 1960 AC-15",
        "1x12Line6" to "Line 6 - 1x12",
        "1x12Tweed" to "Fender - 1953 Tweed Deluxe Reverb",
        "1x15Thunder" to "Supro - 1x15 '62 Thunderbolt",
        "1x6SuperO" to "Supro - S6616",
        "1x8TinyTweed" to "Fender - Tweed Champ",
        "2x12Blackface" to "Fender - 1965 Blackface Twin Reverb",
        "2x12ClassA" to "Vox - 1967 AC-30",
        "2x12ClassAFawn" to "Vox - Non Top Boost AC-30",
        "2x12Jazz" to "Roland - 1987 JC-120",
        "2x12Line6" to "Line 6 - 2x12",
        "2x12Match" to "Matchless - 1995 Chieftain",
        "2x12Wishbook" to "Silvertone - '67 Twin Twelve",
        "2x12ZenMaster" to "Budda - Twinmaster 2x12",
        "2x2MiniT" to "Fender - 2x2\" Mini Twin",
        "4x10Line6" to "Line 6 - 4x10",
        "4x10Tweed" to "Fender - 1959 Bassman",
        "4x10TweedBMan" to "Fender - 1959 Bassman",
        "4x12BritT75" to "Marshall - 1978 4x12 with stock 70s speakers",
        "4x12BritV30" to "Marshall - 1996 4x12 with Vintage 30s",
        "4x12Green20s" to "Marshall - 1967 4x12 Basketweave with Greenbacks",
        "4x12Green25s" to "Marshall - 1968 4x12 Basketweave with Greenbacks",
        "4x12Hiway100" to "Hiwatt - DR-103 4x12",
        "4x12Line6" to "Line 6 - 4x12",
        "4x12Solo100" to "Soldano - SLO-100 4x12",
        "4x12Treadplate" to "Mesa/Boogie - 4x12",
    )

    /** The original equipment behind [model] loaded in [block], as "Brand - Model", or null when Line 6 lists none. */
    fun original(block: String, model: String?): String? {
        if (model == null) return null
        return when {
            block == "Amp" -> AMPS[model]
            block == "Wah" -> WAHS[model]
            block.startsWith("FX") -> EFFECTS[model]
            block == "StudioCab" || block == "LiveCab" -> {
                val tag = if (block == "StudioCab") "Studio" else "Live"
                CABS.keys.filter { model.startsWith(it + tag) }.maxByOrNull { it.length }?.let { CABS[it] }
            }
            else -> null
        }
    }

    /** Web address of an image search for [original], to look at the real equipment in the browser. */
    fun imageSearchUrl(original: String): String =
        "https://www.google.com/search?tbm=isch&q=" + java.net.URLEncoder.encode(original, "UTF-8")
}
