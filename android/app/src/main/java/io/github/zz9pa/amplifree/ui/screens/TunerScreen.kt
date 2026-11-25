package io.github.zz9pa.amplifree.ui.screens

import androidx.compose.animation.animateColorAsState
import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.rotate
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Density
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.data.TunerEngine
import io.github.zz9pa.amplifree.data.TunerState
import io.github.zz9pa.amplifree.ui.FriendlyStatus
import io.github.zz9pa.amplifree.ui.LinkStatus
import io.github.zz9pa.amplifree.ui.WIDE_CONTENT_MIN_WIDTH
import io.github.zz9pa.amplifree.ui.components.ConnectPrompt
import io.github.zz9pa.amplifree.ui.theme.*
import kotlin.math.cos
import kotlin.math.sin

@Composable
fun TunerScreen(
    tunerState: TunerState,
    tunerEngine: TunerEngine,
    link: LinkStatus,
    status: FriendlyStatus,
    onConnect: () -> Unit,
    modifier: Modifier = Modifier
) {
    if (!link.isReady) {
        ConnectPrompt(
            link = link,
            body = stringResource(R.string.tuner_disconnected_body),
            detail = status.text.takeIf { it.isNotBlank() },
            onConnect = onConnect,
            modifier = modifier.background(AmpMetallicDark).testTag("tuner_disconnected")
        )
        return
    }

    val animatedCents by animateFloatAsState(targetValue = tunerState.centsOffset, label = "centsNeedle")
    val inTuneColor by animateColorAsState(
        targetValue = if (tunerState.isInTune) AmpGreenLED else AmpGold,
        label = "inTuneColor"
    )
    val fontScale = LocalDensity.current.fontScale

    BoxWithConstraints(modifier = modifier.fillMaxSize().background(AmpMetallicDark)) {
        val wide = maxWidth >= WIDE_CONTENT_MIN_WIDTH
        // The gauge grows a little with the font size but always fits what is on screen.
        val gaugeSize: Dp = if (wide) (maxWidth / 2 - 40.dp).coerceIn(260.dp, 460.dp) else (maxWidth - 32.dp).coerceAtLeast(260.dp)

        if (wide) {
            Row(
                modifier = Modifier.fillMaxSize().padding(16.dp),
                horizontalArrangement = Arrangement.spacedBy(24.dp),
                verticalAlignment = Alignment.CenterVertically
            ) {
                Box(Modifier.weight(1f), contentAlignment = Alignment.Center) {
                    TunerGauge(tunerState, animatedCents, inTuneColor, gaugeSize)
                }
                Column(
                    modifier = Modifier.weight(1f).verticalScroll(rememberScrollState()),
                    horizontalAlignment = Alignment.CenterHorizontally,
                    verticalArrangement = Arrangement.spacedBy(16.dp)
                ) {
                    TunerTitle()
                    StringSelector(tunerState, tunerEngine, inTuneColor)
                }
            }
        } else {
            // Scrolls when the font is large or the phone is short, instead of clipping.
            Column(
                modifier = Modifier
                    .fillMaxSize()
                    .verticalScroll(rememberScrollState())
                    .padding(16.dp)
                    // At least a full screen high, so the parts spread out instead of huddling at the top.
                    .heightIn(min = maxHeight - 32.dp),
                horizontalAlignment = Alignment.CenterHorizontally,
                verticalArrangement = Arrangement.SpaceEvenly
            ) {
                TunerTitle()
                TunerGauge(tunerState, animatedCents, inTuneColor, gaugeSize)
                StringSelector(tunerState, tunerEngine, inTuneColor)
            }
        }
    }
}

@Composable
private fun TunerTitle() {
    Text(
        text = stringResource(R.string.tuner_title).uppercase(),
        fontFamily = BarlowCondensed,
        fontWeight = FontWeight.Bold,
        fontSize = 20.sp,
        letterSpacing = 3.2.sp,
        color = AmpGold,
        modifier = Modifier.fillMaxWidth().semantics { heading() }
    )
}

/** The meter in a card (arc, ticks, needle), then the note, the cents readout and a hint. */
@Composable
private fun TunerGauge(tunerState: TunerState, animatedCents: Float, inTuneColor: androidx.compose.ui.graphics.Color, size: Dp) {
    val noteLabel = "${tunerState.noteName}${tunerState.octave}"
    val description = if (tunerState.signalDetected) {
        stringResource(
            R.string.tuner_gauge_reading,
            noteLabel,
            tunerState.currentFrequency,
            if (tunerState.isInTune) stringResource(R.string.tuner_gauge_in_tune)
            else stringResource(R.string.tuner_gauge_cents, tunerState.centsOffset)
        )
    } else stringResource(R.string.tuner_gauge_none)
    val cardShape = RoundedCornerShape(20.dp)

    Column(
        horizontalAlignment = Alignment.CenterHorizontally,
        modifier = Modifier
            .width(size)
            // The whole gauge is one spoken item that describes the current reading.
            .semantics(mergeDescendants = true) { contentDescription = description }
            .testTag("tuner_gauge")
    ) {
        Column(
            Modifier
                .fillMaxWidth()
                .clip(cardShape)
                .background(androidx.compose.ui.graphics.Brush.verticalGradient(listOf(AmpCard, AmpSurface)))
                .border(1.dp, AmpSurfaceVariant, cardShape)
                .padding(start = 8.dp, end = 8.dp, top = 16.dp)
        ) {
            Box(Modifier.fillMaxWidth().aspectRatio(342f / 196f)) {
                Canvas(Modifier.fillMaxSize()) {
                    val u = this.size.width / 342f
                    val cx = 171f * u
                    val cy = 178f * u
                    fun pt(deg: Float, r: Float): Offset {
                        val t = Math.toRadians(deg.toDouble())
                        return Offset(cx + r * u * sin(t).toFloat(), cy - r * u * cos(t).toFloat())
                    }
                    // The in-tune zone.
                    val zr = 123f * u
                    drawArc(
                        color = AmpGreenLED.copy(alpha = 0.35f), startAngle = 270f - 5.5f, sweepAngle = 11f, useCenter = false,
                        topLeft = Offset(cx - zr, cy - zr), size = androidx.compose.ui.geometry.Size(zr * 2, zr * 2),
                        style = Stroke(width = 22f * u)
                    )
                    for (c in -50..50 step 5) {
                        val major = c % 25 == 0
                        drawLine(
                            if (major) AmpTextPrimary else androidx.compose.ui.graphics.Color(0xFF7D8691),
                            pt(c * 1.1f, if (major) 112f else 120f), pt(c * 1.1f, 134f),
                            strokeWidth = (if (major) 3f else 2f) * u, cap = StrokeCap.Round
                        )
                    }
                    // Needle: a slim triangle turned around the hub.
                    val needle = androidx.compose.ui.graphics.Path().apply {
                        moveTo(168f * u, cy); lineTo(171f * u, 50f * u); lineTo(174f * u, cy); close()
                    }
                    rotate(animatedCents.coerceIn(-50f, 50f) * 1.1f, Offset(cx, cy)) {
                        drawPath(needle, AmpGold)
                    }
                    drawCircle(
                        androidx.compose.ui.graphics.Brush.radialGradient(
                            listOf(androidx.compose.ui.graphics.Color(0xFF8B929B), androidx.compose.ui.graphics.Color(0xFF23272D)),
                            center = Offset(cx - 4f * u, cy - 5f * u), radius = 18f * u
                        ), 13f * u, Offset(cx, cy)
                    )
                    drawCircle(androidx.compose.ui.graphics.Color(0xFF0A0B0D), 13f * u, Offset(cx, cy), style = Stroke(width = 1.5f * u))
                }
                Text("♭", color = AmpTextSecondary, fontSize = 22.sp, fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.align(Alignment.TopStart).padding(start = 28.dp, top = 22.dp))
                Text("♯", color = AmpTextSecondary, fontSize = 22.sp, fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.align(Alignment.TopEnd).padding(end = 28.dp, top = 22.dp))
            }
            Row(
                Modifier.fillMaxWidth().padding(start = 24.dp, end = 24.dp, bottom = 12.dp),
                horizontalArrangement = Arrangement.SpaceBetween
            ) {
                Text("−50¢", color = AmpTextSecondary, fontSize = 12.sp)
                Text("0", color = AmpTextSecondary, fontSize = 12.sp)
                Text("+50¢", color = AmpTextSecondary, fontSize = 12.sp)
            }
        }

        Row(
            Modifier.padding(top = 14.dp),
            horizontalArrangement = Arrangement.spacedBy(20.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Row(verticalAlignment = Alignment.Top) {
                Text(
                    if (tunerState.signalDetected) tunerState.noteName else "—",
                    fontFamily = BarlowCondensed, fontWeight = FontWeight.Bold, fontSize = 96.sp,
                    color = inTuneColor, lineHeight = 96.sp
                )
                if (tunerState.signalDetected) Text(
                    "${tunerState.octave}", fontFamily = BarlowCondensed, fontWeight = FontWeight.Bold, fontSize = 32.sp,
                    color = AmpTextPrimary, modifier = Modifier.padding(top = 14.dp)
                )
            }
            Column(verticalArrangement = Arrangement.spacedBy(2.dp)) {
                Text(
                    text = when {
                        !tunerState.signalDetected -> stringResource(R.string.tuner_no_signal)
                        tunerState.isInTune -> stringResource(R.string.tuner_in_tune)
                        else -> stringResource(R.string.tuner_cents, tunerState.centsOffset)
                    },
                    fontFamily = BarlowCondensed, fontWeight = FontWeight.SemiBold, fontSize = 34.sp, color = inTuneColor
                )
                Text(
                    text = if (tunerState.signalDetected) stringResource(R.string.tuner_hz, tunerState.currentFrequency)
                    else stringResource(R.string.tuner_play_note),
                    color = AmpTextSecondary, fontSize = 14.sp
                )
            }
        }

        // What to do with the string.
        val hint = when {
            !tunerState.signalDetected -> null
            tunerState.isInTune -> R.string.tuner_hint_ok
            tunerState.centsOffset < 0 -> R.string.tuner_hint_up
            else -> R.string.tuner_hint_down
        }
        if (hint != null) Row(
            Modifier.padding(top = 14.dp).fillMaxWidth().heightIn(min = 44.dp)
                .clip(RoundedCornerShape(12.dp)).background(AmpSurface)
                .border(1.dp, AmpSurfaceVariant, RoundedCornerShape(12.dp)).padding(horizontal = 12.dp),
            horizontalArrangement = Arrangement.Center, verticalAlignment = Alignment.CenterVertically
        ) {
            Text(stringResource(hint), color = AmpTextPrimary, fontSize = 14.sp, textAlign = TextAlign.Center)
        }
    }
}

/** The six strings as round keys: tap one to pin the tuner to it, tap again for automatic detection. */
@Composable
private fun StringSelector(
    tunerState: TunerState,
    tunerEngine: TunerEngine,
    inTuneColor: androidx.compose.ui.graphics.Color
) {
    Column(horizontalAlignment = Alignment.Start, modifier = Modifier.fillMaxWidth()) {
        Text(
            text = stringResource(R.string.tuner_tap_string).uppercase(),
            fontSize = 11.sp, letterSpacing = 1.5.sp, color = AmpTextSecondary, fontWeight = FontWeight.SemiBold
        )
        Spacer(modifier = Modifier.height(8.dp))
        // With a very large font six buttons no longer fit in one row: use two rows of three.
        val perRow = if (LocalDensity.current.fontScale >= 1.5f) 3 else 6
        val strings = tunerEngine.standardStrings.withIndex().toList()
        Column(verticalArrangement = Arrangement.spacedBy(10.dp), modifier = Modifier.fillMaxWidth()) {
            strings.chunked(perRow).forEach { rowItems ->
                Row(horizontalArrangement = Arrangement.SpaceBetween, modifier = Modifier.fillMaxWidth()) {
                    rowItems.forEach { (index, str) ->
                        val isSelected = tunerState.activeStringIndex == index
                        val label = "${str.name}${str.octave}"
                        val description = stringResource(R.string.tuner_string_description, label, str.frequency)
                        val actionLabel = stringResource(
                            if (isSelected) R.string.tuner_string_unlock else R.string.tuner_string_lock
                        )
                        Box(
                            contentAlignment = Alignment.Center,
                            modifier = Modifier
                                .size(52.dp)
                                .then(if (isSelected) Modifier.shadow(8.dp, CircleShape, ambientColor = AmpGold, spotColor = AmpGold) else Modifier)
                                .clip(CircleShape)
                                .background(
                                    if (isSelected) androidx.compose.ui.graphics.Brush.radialGradient(
                                        listOf(androidx.compose.ui.graphics.Color(0xFFF7C96E), androidx.compose.ui.graphics.Color(0xFFC27D14))
                                    ) else androidx.compose.ui.graphics.Brush.radialGradient(
                                        listOf(androidx.compose.ui.graphics.Color(0xFF3A4048), androidx.compose.ui.graphics.Color(0xFF1B1F24))
                                    )
                                )
                                .border(if (isSelected) 2.dp else 1.dp, if (isSelected) AmpGold else androidx.compose.ui.graphics.Color(0xFF3A4048), CircleShape)
                                .clickable(onClickLabel = actionLabel, role = Role.Button) {
                                    // Pin the tuner to this string; tap again to
                                    // return to automatic nearest-string detection.
                                    tunerEngine.selectString(if (isSelected) -1 else index)
                                }
                                .semantics(mergeDescendants = true) {
                                    contentDescription = description
                                    selected = isSelected
                                }
                                .testTag("string_$index")
                        ) {
                            Text(
                                text = str.name,
                                fontFamily = BarlowCondensed, fontWeight = FontWeight.Bold, fontSize = 24.sp,
                                color = if (isSelected) androidx.compose.ui.graphics.Color(0xFF1A1205) else AmpTextPrimary
                            )
                        }
                    }
                }
            }
        }
    }
}
