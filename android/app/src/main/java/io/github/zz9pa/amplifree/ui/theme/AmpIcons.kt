package io.github.zz9pa.amplifree.ui.theme

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.SolidColor
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.StrokeJoin
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.graphics.vector.addPathNodes
import androidx.compose.ui.unit.dp

/** The line icons of the bottom bar (24 x 24, 2 px stroke, tinted by the caller). */
object AmpIcons {
    private fun circle(cx: Float, cy: Float, r: Float) =
        "M${cx - r} ${cy}a$r $r 0 1 0 ${2 * r} 0a$r $r 0 1 0 ${-2 * r} 0"

    private fun line(vararg paths: String): ImageVector {
        val b = ImageVector.Builder("icon", 24.dp, 24.dp, 24f, 24f)
        for (p in paths) b.addPath(
            pathData = addPathNodes(p), stroke = SolidColor(Color.Black), strokeLineWidth = 2f,
            strokeLineCap = StrokeCap.Round, strokeLineJoin = StrokeJoin.Round
        )
        return b.build()
    }

    /** Three sliders. */
    val Editor: ImageVector by lazy {
        line("M4 6h4M12 6h8M4 12h10M18 12h2M4 18h2M10 18h10", circle(10f, 6f, 2f), circle(16f, 12f, 2f), circle(8f, 18f, 2f))
    }

    /** Two music notes. */
    val Tones: ImageVector by lazy { line("M9 18V5l11-2v13", circle(6f, 18f, 3f), circle(17f, 16f, 3f)) }

    /** A chevron pointing left (back). */
    val Back: ImageVector by lazy { line("M15 6l-6 6 6 6") }

    /** A gauge with a needle. */
    val Tuner: ImageVector by lazy { line("M3 17a9 9 0 0118 0", "M12 17l4-6", circle(12f, 17f, 1.2f)) }
}
