package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.LinearEasing
import androidx.compose.animation.core.tween
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.interaction.MutableInteractionSource
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.size
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.draw.alpha
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import kotlin.math.cos
import kotlin.math.sin

/**
 * A short opening animation drawn from scratch (no logos or images): a knob turns up, its LED lights, the
 * name appears, then everything fades out. A tap skips it. [onDone] is called once when it is over.
 */
@Composable
fun SplashIntro(onDone: () -> Unit) {
    val turn = remember { Animatable(0f) }
    val fade = remember { Animatable(1f) }
    LaunchedEffect(Unit) {
        turn.animateTo(1f, tween(700, easing = LinearEasing))
        kotlinx.coroutines.delay(250)
        fade.animateTo(0f, tween(250))
        onDone()
    }
    val gold = Color(0xFFF2A93B)
    Box(
        Modifier.fillMaxSize().alpha(fade.value).background(Color(0xFF0E1013))
            .clickable(interactionSource = remember { MutableInteractionSource() }, indication = null) { onDone() }
            .testTag("splash_intro"),
        contentAlignment = Alignment.Center
    ) {
        Column(horizontalAlignment = Alignment.CenterHorizontally) {
            Canvas(Modifier.size(132.dp)) {
                val r = size.minDimension / 2f
                val c = Offset(size.width / 2f, size.height / 2f)
                val t = turn.value
                val body = r * 0.78f
                drawCircle(Brush.radialGradient(listOf(Color(0xFF4A4A52), Color(0xFF26262C)), center = c, radius = body), body, c)
                drawCircle(Color(0xFF6A6A74), body, c, style = Stroke(width = 3f))
                for (i in 0..10) {
                    val a = Math.toRadians((135.0 + 270.0 * i / 10.0))
                    val on = i / 10f <= t
                    drawLine(
                        if (on) gold else Color(0xFF55555E),
                        Offset(c.x + r * 0.88f * cos(a).toFloat(), c.y + r * 0.88f * sin(a).toFloat()),
                        Offset(c.x + r * cos(a).toFloat(), c.y + r * sin(a).toFloat()),
                        strokeWidth = 4f, cap = StrokeCap.Round
                    )
                }
                drawArc(
                    gold.copy(alpha = 0.9f), 135f, 270f * t, false,
                    topLeft = Offset(c.x - r * 0.93f, c.y - r * 0.93f), size = Size(r * 1.86f, r * 1.86f),
                    style = Stroke(width = 4f, cap = StrokeCap.Round)
                )
                val a = Math.toRadians(135.0 + 270.0 * t)
                drawLine(
                    gold,
                    Offset(c.x + body * 0.3f * cos(a).toFloat(), c.y + body * 0.3f * sin(a).toFloat()),
                    Offset(c.x + body * 0.86f * cos(a).toFloat(), c.y + body * 0.86f * sin(a).toFloat()),
                    strokeWidth = 8f, cap = StrokeCap.Round
                )
            }
            Spacer(Modifier.height(20.dp))
            Text(
                "AMPLIFREE", color = Color.White.copy(alpha = turn.value), fontSize = 26.sp,
                fontWeight = FontWeight.Bold, letterSpacing = 6.sp
            )
        }
    }
}
