package io.github.zz9pa.amplifree.ui.graphic

/** Which silhouette (see [ArtData]) draws a block: a head, a combo, a cabinet, a pedal... */
object ArtKinds {

    /** Amps that are combos (amp and speaker in one box); every other amp is drawn as a head. */
    private val COMBOS = setOf(
        "BlackfaceLux", "BlackfaceVibro", "DoubleVerb", "MiniDouble", "SmallTweed", "TinyTweed", "TweedBMan",
        "ClassA15", "ClassA30Fawn", "ClassA30TopBoost", "JazzClean", "Line6Twang", "Line6Sparkle",
        "CitrusD30", "MatchChief", "MatchD30", "ZenMaster", "GibtoneExpo", "SuperO", "SuperOThunder",
        "TwoTone", "WishbookSilver12"
    )

    /** Effect models that are a cabinet with spinning speakers rather than a stompbox. */
    private val ROTARY = setOf("RotaryDrum", "RotaryDrum_Horn")

    /** Number of speakers from a cabinet name such as "4x12BritV30..." (1, 2 or 4). */
    fun speakers(model: String?): Int {
        val n = model?.takeWhile { it.isDigit() }?.toIntOrNull() ?: return 2
        return when {
            n <= 1 -> 1
            n <= 2 -> 2
            else -> 4
        }
    }

    /** Key into [ArtData.KINDS] for [model] in [block], or null when the block has no picture. */
    fun forBlock(block: String, model: String?): String? = when {
        block == "Amp" -> if (model in COMBOS) "COMBO" else "HEAD"
        block == "Wah" || block == "VolumePedal" -> "WAH"
        block.startsWith("FX") -> if (model in ROTARY) "ROTARY" else "PEDAL"
        block == "StudioCab" || block == "LiveCab" -> "CAB" + speakers(model)
        block == "Gate" || block == "PostComp" || block == "PostEQ" -> "RACK"
        else -> null
    }
}
