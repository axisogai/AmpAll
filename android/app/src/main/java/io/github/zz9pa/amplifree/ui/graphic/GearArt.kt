package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.clipPath
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.semantics.clearAndSetSemantics

/**
 * Draws a silhouette from [ArtData] in the colours of [style], with metal and cloth finishes: a gradient on
 * the plates, speaker cones with a shaded centre, a woven grille over large dark areas, and rounded, lit
 * knobs. Decorative: it says nothing to TalkBack. [led] adds a lamp in the corner (null: none).
 */
@Composable
internal fun GearArt(kind: String, style: GearStyle, modifier: Modifier = Modifier, led: Boolean? = null) {
    val ops = ArtData.KINDS[kind] ?: return
    Canvas(modifier.aspectRatio(100f / 60f).clearAndSetSemantics {}) {
        val k = size.width / 100f
        fun role(r: Int): Color? = when (r) {
            1 -> Color(style.plate)
            2 -> Color(style.plateEdge)
            3 -> Color(style.knob)
            4 -> Color(style.knobRing)
            5 -> Color(style.pointer)
            6 -> Color.Black.copy(alpha = 0.38f)
            else -> null
        }
        for (op in ops) drawOp(kind, op, k, ::role)
        // A lamp in the corner: glowing while the block is on, dark when it is off. Not shown for blocks without a switch.
        if (led != null) {
            val c = Offset(93f * k, 7f * k)
            if (led) drawCircle(
                Brush.radialGradient(listOf(Color(0xCCFF5A33), Color(0x00FF5A33)), center = c, radius = 7f * k), 7f * k, c
            )
            drawCircle(
                if (led) Brush.radialGradient(listOf(Color(0xFFFF9A6B), Color(0xFFFF4D2A), Color(0xFF7A1608)), center = c, radius = 2.4f * k)
                else Brush.radialGradient(listOf(Color(0xFF5A3A36), Color(0xFF2A1614)), center = c, radius = 2.4f * k),
                2.4f * k, c
            )
            drawCircle(Color.Black.copy(alpha = 0.6f), 2.4f * k, c, style = Stroke(width = 0.5f * k))
        }
    }
}

private val GRILLE = Color(0xFF1B1B1D)
private val CONE_LIGHT = Color(0xFF6F757D)
private val CONE_MID = Color(0xFF2A2E34)
private val CONE_DARK = Color(0xFF14161A)

/** Which dark areas are speaker cloth (and not, say, the strip behind the knobs of a head). */
private fun isGrille(kind: String, op: ArtOp): Boolean = op.fill == 6 && when {
    kind.startsWith("CAB") -> op.c * op.d > 1200f
    kind == "COMBO" -> op.c * op.d > 1200f
    kind == "HEAD" -> op.b >= 36f
    kind == "ROTARY" -> op.b >= 30f
    else -> false
}

private fun DrawScope.drawOp(kind: String, op: ArtOp, k: Float, role: (Int) -> Color?) {
    val fill = role(op.fill)
    val stroke = role(op.stroke)
    val line = if (stroke != null) Stroke(width = op.sw * k, cap = StrokeCap.Round) else null
    when (op.kind) {
        0 -> {
            val tl = Offset(op.a * k, op.b * k)
            val sz = Size(op.c * k, op.d * k)
            val rr = CornerRadius(op.r * k, op.r * k)
            when {
                // Plates: lit from above.
                op.fill == 1 && fill != null -> {
                    drawRoundRect(
                        Brush.verticalGradient(
                            listOf(lerp(fill, Color.White, 0.2f), fill, lerp(fill, Color.Black, 0.3f)),
                            startY = tl.y, endY = tl.y + sz.height
                        ), tl, sz, rr
                    )
                    drawLine(Color.White.copy(alpha = 0.35f), Offset(tl.x + op.r * k, tl.y + 0.8f * k), Offset(tl.x + sz.width - op.r * k, tl.y + 0.8f * k), strokeWidth = 0.9f * k)
                }
                // Large dark areas are speaker cloth: a diagonal weave.
                isGrille(kind, op) -> {
                    drawRoundRect(GRILLE, tl, sz, rr)
                    val path = Path().apply { addRoundRect(androidx.compose.ui.geometry.RoundRect(tl.x, tl.y, tl.x + sz.width, tl.y + sz.height, rr)) }
                    clipPath(path) {
                        val step = 3.2f * k
                        var x = tl.x - sz.height
                        while (x < tl.x + sz.width) {
                            drawLine(Color.White.copy(alpha = 0.07f), Offset(x, tl.y + sz.height), Offset(x + sz.height, tl.y), strokeWidth = 0.7f * k)
                            drawLine(Color.White.copy(alpha = 0.07f), Offset(x, tl.y), Offset(x + sz.height, tl.y + sz.height), strokeWidth = 0.7f * k)
                            x += step
                        }
                    }
                }
                else -> if (fill != null) drawRoundRect(fill, tl, sz, rr)
            }
            if (stroke != null && line != null) drawRoundRect(stroke, tl, sz, rr, style = line)
        }
        1 -> {
            val c = Offset(op.a * k, op.b * k)
            val r = op.c * k
            when {
                // Knobs: a lit dome.
                op.fill == 3 && fill != null -> {
                    drawCircle(Color.Black.copy(alpha = 0.4f), r * 1.05f, Offset(c.x, c.y + 0.6f * k))
                    drawCircle(
                        Brush.radialGradient(
                            listOf(lerp(fill, Color.White, 0.4f), fill, lerp(fill, Color.Black, 0.55f)),
                            center = Offset(c.x - r * 0.3f, c.y - r * 0.35f), radius = r * 1.4f
                        ), r, c
                    )
                }
                // Speaker cones: an empty ring in the data becomes a shaded cone.
                op.fill == 0 && op.stroke == 4 && op.c >= 8f -> {
                    drawCircle(
                        Brush.radialGradient(listOf(CONE_LIGHT, CONE_MID, CONE_DARK), center = c, radius = r), r, c
                    )
                }
                // Chrome footswitch.
                op.fill == 6 && op.c >= 6f -> {
                    drawCircle(Color.Black.copy(alpha = 0.45f), r * 1.05f, Offset(c.x, c.y + 0.8f * k))
                    drawCircle(
                        Brush.radialGradient(
                            listOf(Color(0xFFF1F3F5), Color(0xFF9AA0A8), Color(0xFF4A4F57)),
                            center = Offset(c.x - r * 0.3f, c.y - r * 0.35f), radius = r * 1.4f
                        ), r, c
                    )
                }
                // The little cap in the middle of a cone.
                op.fill == 4 && op.c <= 4f -> drawCircle(Color(0xFF3A3F46), r, c)
                else -> if (fill != null) drawCircle(fill, r, c)
            }
            if (stroke != null && line != null) drawCircle(stroke, r, c, style = line)
        }
        else -> if (stroke != null) drawLine(
            stroke, Offset(op.a * k, op.b * k), Offset(op.c * k, op.d * k), strokeWidth = op.sw * k, cap = StrokeCap.Round
        )
    }
}
