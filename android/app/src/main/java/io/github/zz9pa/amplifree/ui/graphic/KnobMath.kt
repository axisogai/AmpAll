package io.github.zz9pa.amplifree.ui.graphic

import kotlin.math.PI
import kotlin.math.atan2
import kotlin.math.max

/**
 * The arithmetic behind turning a knob with a circular finger movement. Kept free of Compose so it can be
 * tested on its own. Screen angles grow clockwise (y points down), the same direction the knob's pointer
 * turns when the value goes up.
 */
object KnobMath {
    /** The knob's pointer sweeps 270 degrees; turning the finger by the same angle moves the value to match. */
    const val SWEEP_RAD = 270.0 * PI / 180.0

    /** Below this fraction of the radius the finger is too close to the centre for its angle to mean anything. */
    const val DEAD_ZONE = 0.3f

    fun angle(dx: Float, dy: Float): Double = atan2(dy.toDouble(), dx.toDouble())

    /** Smallest signed turn from [prev] to [cur], so crossing the 180/-180 line is not a jump. */
    fun delta(prev: Double, cur: Double): Double {
        var d = cur - prev
        while (d > PI) d -= 2 * PI
        while (d <= -PI) d += 2 * PI
        return d
    }

    /** Full speed within two radii of the centre; further out, the same turn changes the value less (finer control). */
    fun precision(dist: Float, radius: Float): Float =
        if (radius <= 0f || dist <= 2f * radius) 1f else max(0.25f, 2f * radius / dist)

    /** The value after the finger turned by [deltaRad] while [dist] from the centre of a knob of [radius]. */
    fun turned(v: Float, deltaRad: Double, dist: Float, radius: Float, range: ClosedFloatingPointRange<Float>): Float {
        if (dist < DEAD_ZONE * radius) return v
        val fraction = (deltaRad / SWEEP_RAD).toFloat() * precision(dist, radius)
        return BlockInfo.dragged(v, fraction, range)
    }
}
