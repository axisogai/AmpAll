package io.github.zz9pa.amplifree.ui.graphic

/**
 * Short facts about the blocks of the chain that the graphic editor needs and that do not depend on
 * Compose: which routing switch turns a block on and how its tile is captioned.
 */
object BlockInfo {

    /** Name of the routing switch for [block] ("Amp" -> "AmpEnableState"), as stored in the preset. */
    fun enableParam(block: String) = block + "EnableState"

    /** Short caption for a tile: "FX1" -> "FX 1", "StudioCab" -> "CAB", otherwise the symbol upper-cased. */
    fun caption(block: String): String = when {
        block.length == 3 && block.startsWith("FX") && block[2].isDigit() -> "FX ${block[2]}"
        block == "StudioCab" || block == "LiveCab" -> "CAB"
        block == "VolumePedal" -> "VOL"
        block == "PostComp" -> "COMP"
        block == "PostEQ" -> "EQ"
        else -> block.uppercase()
    }

    /** Value 0..1 of [v] inside [range]; 0 when the range is empty. */
    fun fraction(v: Float, range: ClosedFloatingPointRange<Float>): Float {
        val span = range.endInclusive - range.start
        return if (span <= 0f) 0f else ((v - range.start) / span).coerceIn(0f, 1f)
    }

    /** The value after dragging a knob by [dragFraction] of its full travel (positive = up). */
    fun dragged(v: Float, dragFraction: Float, range: ClosedFloatingPointRange<Float>): Float {
        val span = range.endInclusive - range.start
        return (v + dragFraction * span).coerceIn(range.start, range.endInclusive)
    }
}
