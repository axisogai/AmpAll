package io.github.zz9pa.amplifree.ui.graphic

/**
 * How a block of the chain is drawn: the colours of its faceplate and knobs.
 *
 * Pure data (ARGB ints, no Compose types) so the choice of style can be unit tested on the JVM.
 * Styles are original artwork in generic "family" colours: they do not reproduce any maker's logo
 * or faceplate, and nothing here names real equipment.
 */
class GearStyle(
    val plate: Long,
    val plateEdge: Long,
    val knob: Long,
    val knobRing: Long,
    val pointer: Long,
    val label: Long
) {
    companion object {
        val DEFAULT = GearStyle(0xFF2D2F33, 0xFF44474E, 0xFF3A3F46, 0xFF8A939D, 0xFFE9ECEF, 0xFFE2E2E6)

        // Amps, by broad voicing family.
        private val AMP_CLEAN = GearStyle(0xFF1B1D20, 0xFF3A3F46, 0xFFC9CED4, 0xFF6B737C, 0xFF111315, 0xFFE9ECEF)
        private val AMP_AMERICAN = GearStyle(0xFF22262B, 0xFF5B6168, 0xFF2A2D31, 0xFFB8BEC6, 0xFFF2F2F2, 0xFFE9ECEF)
        private val AMP_BRITISH = GearStyle(0xFF15171A, 0xFFB08D3C, 0xFF16181B, 0xFFD2B158, 0xFFF3E3B0, 0xFFE8D9A8)
        private val AMP_HIGH_GAIN = GearStyle(0xFF101113, 0xFF7A1E1E, 0xFF1A1C1F, 0xFF9AA0A8, 0xFFFF6B4A, 0xFFE9ECEF)

        // Effects, by group.
        private val FX_DRIVE = GearStyle(0xFF3A2A12, 0xFFF2A93B, 0xFF1A1C1F, 0xFFF2A93B, 0xFFFFE1A8, 0xFFFFE1A8)
        private val FX_MOD = GearStyle(0xFF123A44, 0xFF39C6D6, 0xFF1A1C1F, 0xFF39C6D6, 0xFFC7F4FA, 0xFFC7F4FA)
        private val FX_DELAY = GearStyle(0xFF22304A, 0xFF7AA2FF, 0xFF1A1C1F, 0xFF7AA2FF, 0xFFDDE7FF, 0xFFDDE7FF)
        private val FX_FILTER = GearStyle(0xFF35214A, 0xFFC08BFF, 0xFF1A1C1F, 0xFFC08BFF, 0xFFEBDDFF, 0xFFEBDDFF)
        private val FX_REVERB = GearStyle(0xFF1F3A2B, 0xFF6FD59A, 0xFF1A1C1F, 0xFF6FD59A, 0xFFD6F5E3, 0xFFD6F5E3)
        private val CAB = GearStyle(0xFF2B2118, 0xFF8B6B45, 0xFF1A1C1F, 0xFFB38B5A, 0xFFF0DDC0, 0xFFF0DDC0)
        private val UTILITY = GearStyle(0xFF26292E, 0xFF5B6168, 0xFF1A1C1F, 0xFF9AA0A8, 0xFFE9ECEF, 0xFFE2E2E6)

        /** Families as named in the equivalence data: "Clean", "American", "British", "High Gain". */
        fun forAmpFamily(family: String?): GearStyle = when (family) {
            "Clean" -> AMP_CLEAN
            "American" -> AMP_AMERICAN
            "British" -> AMP_BRITISH
            "High Gain" -> AMP_HIGH_GAIN
            else -> DEFAULT
        }

        fun forEffectGroup(group: String?): GearStyle = when (group) {
            "Drives & Dynamics" -> FX_DRIVE
            "Mods" -> FX_MOD
            "Delays" -> FX_DELAY
            "Filters, Synth & Pitch" -> FX_FILTER
            else -> DEFAULT
        }

        /**
         * Style for a block of the chain. [family] is the amp family or effect group of the loaded
         * model when it is known; [blockSymbol] ("Amp", "FX1", "StudioCab", ...) decides otherwise.
         */
        fun forBlock(blockSymbol: String, family: String?): GearStyle = when {
            blockSymbol == "Amp" -> forAmpFamily(family)
            blockSymbol.startsWith("FX") -> forEffectGroup(family)
            blockSymbol == "Wah" -> FX_FILTER
            blockSymbol.endsWith("Cab") -> CAB
            else -> UTILITY
        }
    }
}
