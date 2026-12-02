package io.github.zz9pa.amplifree.ui.graphic

/**
 * Colours of the real equipment each Amplifi model is based on (faceplate, trim, knobs), so a model
 * is drawn in the colours of the amp or pedal it imitates. Original artwork: colours only, no logos.
 *
 * Only models whose original has a well known look are listed; every other model falls back to the
 * colours of its family (see [GearStyle.forBlock]).
 */
object ModelLooks {

    private fun gs(plate: Long, edge: Long, knob: Long, ring: Long, pointer: Long, label: Long) =
        GearStyle(plate, edge, knob, ring, pointer, label)

    // ---- amps ---------------------------------------------------------------
    private val BLACKFACE = gs(0xFF16181A, 0xFFB4BAC0, 0xFF202327, 0xFFD5D9DD, 0xFFFFFFFF, 0xFFE9ECEF)
    private val TWEED = gs(0xFFC8A96A, 0xFF6B4E2E, 0xFF2A2118, 0xFFE6D8B0, 0xFFF6EBCB, 0xFF2B2118)
    private val SILVERFACE = gs(0xFF9EA5AB, 0xFF3A3F46, 0xFF15171A, 0xFFC9CED4, 0xFFF2F2F2, 0xFF15171A)
    private val PLEXI = gs(0xFFC9A24A, 0xFF6B5420, 0xFF15130E, 0xFFE3C770, 0xFFF3E3B0, 0xFF1A1405)
    private val MARSHALL_BLACK = gs(0xFF121214, 0xFFB08D3C, 0xFF16181B, 0xFFD2B158, 0xFFF3E3B0, 0xFFD2B158)
    private val JUBILEE = gs(0xFFB5B8BB, 0xFF2A2A2A, 0xFF15171A, 0xFFD2B158, 0xFFF3E3B0, 0xFF1A1A1A)
    private val VOX = gs(0xFF1B1B1C, 0xFFB8B8B0, 0xFF2A2A2A, 0xFFD8D8CE, 0xFFF2F2F2, 0xFFE9ECEF)
    private val VOX_FAWN = gs(0xFFB89A6A, 0xFF5A4326, 0xFF1A1A1A, 0xFFD8D8CE, 0xFFF2F2F2, 0xFF1F170C)
    private val MESA = gs(0xFF121315, 0xFFC0C4C8, 0xFF1A1C1F, 0xFFC9CED4, 0xFFFFFFFF, 0xFFE9ECEF)
    private val TREADPLATE = gs(0xFF6A6F75, 0xFFE0E3E6, 0xFF15171A, 0xFFE0E3E6, 0xFFFFFFFF, 0xFFF4F6F8)
    private val ORANGE = gs(0xFFD9580F, 0xFF5A2205, 0xFF15130E, 0xFFFFD2B0, 0xFFFFFFFF, 0xFFFFF3E6)
    private val JAZZ = gs(0xFF9A9FA5, 0xFF2B2F34, 0xFF15171A, 0xFFC9CED4, 0xFFFFFFFF, 0xFF15171A)

    // ---- pedals and wahs -----------------------------------------------------
    private val GREEN_DRIVE = gs(0xFF2F7A33, 0xFFBFE0B0, 0xFF15171A, 0xFFD8EFC8, 0xFFFFFFFF, 0xFFF1FAEA)
    private val BLACK_PEDAL = gs(0xFF141414, 0xFFBBBBBB, 0xFF1F1F1F, 0xFFCFCFCF, 0xFFFFFFFF, 0xFFF2F2F2)
    private val BLUE_COMP = gs(0xFF2E6FBF, 0xFFBFD8F5, 0xFF15171A, 0xFFDDEBFA, 0xFFFFFFFF, 0xFFEAF3FF)
    private val ORANGE_PHASER = gs(0xFFE8731C, 0xFF6A2E05, 0xFF15130E, 0xFFFFD9B8, 0xFFFFFFFF, 0xFF1A0D03)
    private val RED_COMP = gs(0xFFC62828, 0xFFF3B5B5, 0xFF15171A, 0xFFFFD0D0, 0xFFFFFFFF, 0xFFFFF0F0)
    private val METAL_ZONE = gs(0xFF141414, 0xFF8A8F96, 0xFF222222, 0xFFB0B5BB, 0xFFFF6B4A, 0xFFE9ECEF)
    private val AQUA_DELAY = gs(0xFF2F8FB0, 0xFFBFE6F2, 0xFF15171A, 0xFFDDF3FA, 0xFFFFFFFF, 0xFFEAF8FC)
    private val SILVER_CHORUS = gs(0xFF9AA3AB, 0xFF3A3F46, 0xFF15171A, 0xFFD5D9DD, 0xFFFFFFFF, 0xFF15171A)
    private val WOOD = gs(0xFF6B4426, 0xFFC59A5A, 0xFF1A1208, 0xFFD9B27A, 0xFFF6E3C0, 0xFFF6E3C0)
    private val CHROME_WAH = gs(0xFFB9BEC4, 0xFF4A5057, 0xFF15171A, 0xFFE0E3E6, 0xFFFFFFFF, 0xFF15171A)

    private val AMPS: Map<String, GearStyle> = buildMap {
        for (m in listOf("BlackfaceLux", "BlackfaceVibro", "DoubleVerb", "DoubleShow", "MiniDouble", "Line6Twang")) put(m, BLACKFACE)
        for (m in listOf("SmallTweed", "TinyTweed", "TweedBMan", "Line6Sparkle")) put(m, TWEED)
        put("SilverfaceBass", SILVERFACE)
        for (m in listOf("BritPlexi45", "BritPlexiBass100", "BritPlexiJumpLead", "BritPlexiLead100",
            "BritPlexiLead200", "BritPlexiVariac", "BritGain18")) put(m, PLEXI)
        for (m in listOf("BritGainJ800", "BritGainJ900Clean", "BritGainJ900Dist", "BritGainJ2000",
            "BritGainJ2000_2", "BritJMPre", "Line6Purge")) put(m, MARSHALL_BLACK)
        put("BritGainSilverJ", JUBILEE)
        put("ClassA15", VOX); put("ClassA30TopBoost", VOX); put("ClassA30Fawn", VOX_FAWN)
        put("CaliCrunch", MESA)
        for (m in listOf("CaliDiamondPlate", "TreadplateDual", "Line6BigBottom")) put(m, TREADPLATE)
        put("CitrusD30", ORANGE)
        put("JazzClean", JAZZ)
    }

    private val EFFECTS: Map<String, GearStyle> = mapOf(
        "Screamer" to GREEN_DRIVE,
        "ClassicDistortion" to BLACK_PEDAL,
        "BlueComp" to BLUE_COMP, "BlueCompTreb" to BLUE_COMP,
        "Phaser" to ORANGE_PHASER,
        "RedComp" to RED_COMP,
        "KillerZ" to METAL_ZONE,
        "AnalogDelay" to AQUA_DELAY,
        "AnalogChorus" to SILVER_CHORUS, "AnalogSquareChorus" to SILVER_CHORUS,
        "OptoTremolo" to BLACKFACE,
        "RotaryDrum" to WOOD, "RotaryDrum_Horn" to WOOD
    )

    private val WAHS: Map<String, GearStyle> = mapOf(
        "Chrome" to CHROME_WAH, "ChromeCustom" to CHROME_WAH,
        "Fassel" to BLACK_PEDAL, "Weeper" to BLACK_PEDAL
    )

    /** Cabinets by the start of the model name (the rest is the mic or "Live2x12"). */
    private val CABS: Map<String, GearStyle> = mapOf(
        "1x12Blackface" to BLACKFACE, "2x12Blackface" to BLACKFACE, "2x2MiniT" to BLACKFACE,
        "1x12Tweed" to TWEED, "1x8TinyTweed" to TWEED, "4x10Tweed" to TWEED, "4x10TweedBMan" to TWEED,
        "4x12BritT75" to MARSHALL_BLACK, "4x12BritV30" to MARSHALL_BLACK,
        "4x12Green20s" to MARSHALL_BLACK, "4x12Green25s" to MARSHALL_BLACK,
        "1x12Cali" to MESA, "4x12Treadplate" to MESA,
        "2x12ClassAFawn" to VOX_FAWN,
        "2x12Jazz" to JAZZ
    )

    /** The look of [model] loaded in [block], or null when it has no specific look. */
    fun find(block: String, model: String?): GearStyle? {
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

    /** The style to draw: the model's own look, else the colours of its family. */
    fun styleFor(block: String, model: String?): GearStyle =
        find(block, model) ?: GearStyle.forBlock(block, ModelFamilies.family(block, model))
}
