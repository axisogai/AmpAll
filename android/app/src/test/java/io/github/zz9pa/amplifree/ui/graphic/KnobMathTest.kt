package io.github.zz9pa.amplifree.ui.graphic

import org.junit.Assert.assertEquals
import org.junit.Test
import kotlin.math.PI

class KnobMathTest {
    private val r = 0..1
    private val range = 0f..1f

    @Test fun clockwiseRaisesAndCounterClockwiseLowers() {
        val up = KnobMath.turned(0.5f, PI / 4, 30f, 32f, range)
        val down = KnobMath.turned(0.5f, -PI / 4, 30f, 32f, range)
        assertEquals(0.5f + 0.25f / 1.5f * 1f, up, 0.001f)
        assertEquals(0.5f - 0.25f / 1.5f * 1f, down, 0.001f)
    }

    @Test fun fullSweepMovesWholeRange() {
        assertEquals(1f, KnobMath.turned(0f, KnobMath.SWEEP_RAD, 30f, 32f, range), 0.0001f)
        assertEquals(0f, KnobMath.turned(1f, -KnobMath.SWEEP_RAD, 30f, 32f, range), 0.0001f)
    }

    @Test fun staysInsideRange() {
        assertEquals(1f, KnobMath.turned(0.9f, PI, 30f, 32f, range), 0f)
        assertEquals(0f, KnobMath.turned(0.1f, -PI, 30f, 32f, range), 0f)
    }

    @Test fun crossingTheBackLineIsNotAJump() {
        val a = KnobMath.angle(-10f, -1f) // just above the left axis
        val b = KnobMath.angle(-10f, 1f)  // just below it
        assertEquals(true, kotlin.math.abs(KnobMath.delta(a, b)) < 0.3)
        assertEquals(true, KnobMath.delta(a, b) < 0) // moving from above to below on the left side is counter-clockwise
    }

    @Test fun deadZoneIgnoresMovementNearTheCentre() {
        assertEquals(0.5f, KnobMath.turned(0.5f, PI / 2, 2f, 32f, range), 0f)
    }

    @Test fun farFromCentreIsFiner() {
        assertEquals(1f, KnobMath.precision(60f, 32f), 0f)
        assertEquals(0.5f, KnobMath.precision(128f, 32f), 0.0001f)
        assertEquals(0.25f, KnobMath.precision(1000f, 32f), 0f)
    }
}
