package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.border
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.gestures.detectVerticalDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Surface
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Brush
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.graphicsLayer
import androidx.compose.ui.graphics.lerp
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.shadow
import androidx.compose.ui.draw.drawBehind
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.progressBarRangeInfo
import androidx.compose.ui.semantics.ProgressBarRangeInfo
import androidx.compose.ui.semantics.role
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.setProgress
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.IntOffset
import androidx.compose.ui.unit.dp
import androidx.compose.ui.window.Popup
import androidx.compose.ui.unit.sp
import androidx.compose.ui.res.stringResource
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.bluetooth.ParamInfo
import io.github.zz9pa.amplifree.bluetooth.PresetCodec
import io.github.zz9pa.amplifree.ui.ModelNames
import io.github.zz9pa.amplifree.ui.components.MinTouchTarget
import kotlin.math.cos
import kotlin.math.sin

private fun Long.c() = Color(this)

/** Knob travel: 270 degrees, from 7 o'clock to 5 o'clock. */
private const val START_DEG = 135f
private const val SWEEP_DEG = 270f
private const val KNOB_SIZE_DP = 64

/**
 * A rotary control. Drag up or down to turn it; the value is sent once, when the finger lifts
 * (a parameter change is a command on the wire, so streaming every pixel would flood the link).
 * TalkBack can adjust it with the standard progress actions.
 */
@Composable
internal fun Knob(
    label: String,
    value: Float,
    range: ClosedFloatingPointRange<Float>,
    enabled: Boolean,
    style: GearStyle,
    display: String,
    onPreview: (Float) -> Unit,
    onCommit: (Float) -> Unit,
    modifier: Modifier = Modifier
) {
    val density = LocalDensity.current
    // Full travel takes about 3 cm of finger movement.
    val travelPx = with(density) { 180.dp.toPx() }
    // The drag handler must not restart while the value changes under the finger, so it reads the latest value.
    val latest by rememberUpdatedState(value)
    val circular = LocalCircularKnobs.current
    var dragging by remember { mutableStateOf(false) }
    Column(
        modifier = modifier.widthIn(min = MinTouchTarget).padding(horizontal = 4.dp),
        horizontalAlignment = Alignment.CenterHorizontally
    ) {
        Canvas(
            modifier = Modifier
                .size(KNOB_SIZE_DP.dp)
                .semantics {
                    contentDescription = label
                    stateDescription = display
                    role = Role.Button
                    progressBarRangeInfo = ProgressBarRangeInfo(value, range)
                    if (enabled) setProgress { target ->
                        val v = target.coerceIn(range.start, range.endInclusive)
                        onPreview(v); onCommit(v); true
                    }
                }
                .testTag("knob_$label")
                .pointerInput(enabled, range, circular) {
                    if (!enabled) return@pointerInput
                    var current = latest
                    if (circular) {
                        // Turn the knob by turning the finger around its centre; the value follows the angle moved.
                        val cx = size.width / 2f
                        val cy = size.height / 2f
                        val radius = size.width / 2f
                        var prev = 0.0
                        detectDragGestures(
                            onDragStart = { o ->
                                current = latest; dragging = true
                                prev = KnobMath.angle(o.x - cx, o.y - cy)
                            },
                            onDragEnd = { dragging = false; onCommit(current) },
                            onDragCancel = { dragging = false; onCommit(current) }
                        ) { change, _ ->
                            change.consume()
                            val dx = change.position.x - cx
                            val dy = change.position.y - cy
                            val dist = kotlin.math.sqrt(dx * dx + dy * dy)
                            if (dist >= KnobMath.DEAD_ZONE * radius) {
                                val a = KnobMath.angle(dx, dy)
                                current = KnobMath.turned(current, KnobMath.delta(prev, a), dist, radius, range)
                                prev = a
                                onPreview(current)
                            }
                        }
                    } else {
                        detectVerticalDragGestures(
                            onDragStart = { current = latest; dragging = true },
                            onDragEnd = { dragging = false; onCommit(current) },
                            onDragCancel = { dragging = false; onCommit(current) }
                        ) { change, dy ->
                            change.consume()
                            current = BlockInfo.dragged(current, -dy / travelPx, range)
                            onPreview(current)
                        }
                    }
                }
        ) {
            val r = size.minDimension / 2f
            val center = Offset(size.width / 2f, size.height / 2f)
            val frac = BlockInfo.fraction(value, range)
            // Scale marks.
            for (i in 0..10) {
                val a = Math.toRadians((START_DEG + SWEEP_DEG * i / 10f).toDouble())
                val p0 = Offset(center.x + (r * 0.92f) * cos(a).toFloat(), center.y + (r * 0.92f) * sin(a).toFloat())
                val p1 = Offset(center.x + r * cos(a).toFloat(), center.y + r * sin(a).toFloat())
                drawLine(style.knobRing.c().copy(alpha = 0.55f), p0, p1, strokeWidth = 2f, cap = StrokeCap.Round)
            }
            // Body: soft shadow, metal rim, a body tinted with the equipment's colour, knurling, cap and a gloss.
            val body = r * 0.78f
            val base = style.knob.c()
            drawCircle(Color.Black.copy(alpha = 0.45f), body * 1.05f, Offset(center.x, center.y + 3f))
            drawCircle(
                Brush.linearGradient(
                    listOf(Color(0xFFF6F6F8), Color(0xFF9C9CA6), Color(0xFF3A3A42)),
                    start = Offset(center.x - body, center.y - body), end = Offset(center.x + body, center.y + body)
                ), body, center
            )
            drawCircle(
                Brush.radialGradient(
                    listOf(lerp(base, Color.White, 0.22f), base, lerp(base, Color.Black, 0.5f)),
                    center = Offset(center.x - body * 0.25f, center.y - body * 0.3f), radius = body * 1.2f
                ), body * 0.9f, center
            )
            drawCircle(style.knobRing.c(), body * 0.9f, center, style = Stroke(width = 2f))
            for (i in 0 until 24) {
                val ka = Math.toRadians(i * 15.0)
                drawLine(
                    Color.Black.copy(alpha = 0.35f),
                    Offset(center.x + body * 0.8f * cos(ka).toFloat(), center.y + body * 0.8f * sin(ka).toFloat()),
                    Offset(center.x + body * 0.88f * cos(ka).toFloat(), center.y + body * 0.88f * sin(ka).toFloat()),
                    strokeWidth = 1.5f
                )
            }
            drawCircle(
                Brush.radialGradient(
                    listOf(lerp(base, Color.White, 0.4f), lerp(base, Color.Black, 0.2f)),
                    center = Offset(center.x - body * 0.15f, center.y - body * 0.2f), radius = body * 0.6f
                ), body * 0.52f, center
            )
            drawCircle(Color.Black.copy(alpha = 0.5f), body * 0.52f, center, style = Stroke(width = 1.5f))
            drawOval(
                Brush.verticalGradient(
                    listOf(Color.White.copy(alpha = 0.34f), Color.Transparent),
                    startY = center.y - body * 0.85f, endY = center.y - body * 0.05f
                ),
                topLeft = Offset(center.x - body * 0.62f, center.y - body * 0.85f), size = Size(body * 1.24f, body * 0.8f)
            )
            // Value arc.
            drawArc(
                color = style.pointer.c().copy(alpha = if (enabled) 0.9f else 0.35f),
                startAngle = START_DEG, sweepAngle = SWEEP_DEG * frac, useCenter = false,
                topLeft = Offset(center.x - r * 0.9f, center.y - r * 0.9f),
                size = Size(r * 1.8f, r * 1.8f),
                style = Stroke(width = 3f, cap = StrokeCap.Round)
            )
            // Pointer.
            val a = Math.toRadians((START_DEG + SWEEP_DEG * frac).toDouble())
            drawLine(
                style.pointer.c(),
                Offset(center.x + body * 0.35f * cos(a).toFloat(), center.y + body * 0.35f * sin(a).toFloat()),
                Offset(center.x + body * 0.88f * cos(a).toFloat(), center.y + body * 0.88f * sin(a).toFloat()),
                strokeWidth = 5f, cap = StrokeCap.Round
            )
        }
        Text(
            label, color = style.label.c(), fontSize = 11.sp, fontWeight = FontWeight.SemiBold,
            maxLines = 1, overflow = TextOverflow.Ellipsis, textAlign = TextAlign.Center,
            modifier = Modifier.widthIn(max = 76.dp)
        )
        Text(display, color = style.label.c().copy(alpha = 0.7f), fontSize = 11.sp)
        // While turning, the finger covers the knob: show the value above it.
        if (dragging) {
            Popup(alignment = Alignment.TopCenter, offset = IntOffset(0, -with(density) { 44.dp.roundToPx() })) {
                Surface(shape = RoundedCornerShape(8.dp), color = Color(0xE6101014)) {
                    Text(
                        "$label  $display", color = Color.White, fontSize = 14.sp, fontWeight = FontWeight.Bold,
                        modifier = Modifier.padding(horizontal = 10.dp, vertical = 6.dp)
                    )
                }
            }
        }
    }
}

/** One tile of the chain strip: caption, model name, and a lit marker while the block is on. */
private class Tile(val symbol: String, val caption: String, val model: String?, val on: Boolean?, val style: GearStyle)

@Composable
private fun ChainStrip(tiles: List<Tile>, selected: String?, onSelect: (String) -> Unit) {
    LazyRow(
        modifier = Modifier.fillMaxWidth().testTag("chain_strip"),
        contentPadding = PaddingValues(horizontal = 12.dp, vertical = 8.dp),
        horizontalArrangement = Arrangement.spacedBy(8.dp)
    ) {
        items(tiles, key = { it.symbol }) { t ->
            val sel = t.symbol == selected
            val off = t.on == false
            val desc = buildString {
                append(t.caption)
                t.model?.let { append(", ").append(ModelNames.name(it)) }
                if (t.on != null) append(if (t.on) ", on" else ", off")
            }
            Box(
                modifier = Modifier
                    .size(width = 80.dp, height = 112.dp)
                    .graphicsLayer { alpha = if (off) 0.62f else 1f }
                    .shadow(if (sel) 10.dp else 0.dp, RoundedCornerShape(12.dp), ambientColor = Color(0xFFF2A93B), spotColor = Color(0xFFF2A93B))
                    .clip(RoundedCornerShape(12.dp))
                    .background(Brush.verticalGradient(listOf(Color(0xFF242A32), Color(0xFF15181D))))
                    .border(if (sel) 2.dp else 1.dp, if (sel) Color(0xFFF2A93B) else Color(0xFF2B3037), RoundedCornerShape(12.dp))
                    .clickable(role = Role.Tab) { onSelect(t.symbol) }
                    .semantics { contentDescription = desc }
                    .testTag("tile_${t.symbol}")
            ) {
                // A band in the colour of the equipment, then the slot name, the model, and a lamp.
                Box(Modifier.fillMaxWidth().height(8.dp).background(t.style.plate.c()))
                Column(
                    Modifier.fillMaxSize().padding(top = 18.dp, start = 4.dp, end = 4.dp, bottom = 10.dp),
                    horizontalAlignment = Alignment.CenterHorizontally
                ) {
                    Text(
                        t.caption, color = Color(0xFFE9ECEF), fontSize = 16.sp, fontWeight = FontWeight.SemiBold,
                        fontFamily = io.github.zz9pa.amplifree.ui.theme.BarlowCondensed, maxLines = 1
                    )
                    Text(
                        t.model?.let { ModelNames.name(it) } ?: "",
                        color = Color(0xFF9AA3AD), fontSize = 11.sp, maxLines = 2, textAlign = TextAlign.Center,
                        overflow = TextOverflow.Ellipsis, lineHeight = 13.sp, modifier = Modifier.padding(top = 4.dp)
                    )
                    Spacer(Modifier.weight(1f))
                    if (t.on != null) {
                        Box(
                            Modifier
                                .size(14.dp)
                                .then(if (t.on) Modifier.shadow(6.dp, CircleShape, ambientColor = Color(0xFF3DDC84), spotColor = Color(0xFF3DDC84)) else Modifier)
                                .background(if (t.on) Color(0xFF3DDC84) else Color(0xFF3A3F46), CircleShape)
                                .border(1.dp, Color(0xFF0A0B0D), CircleShape)
                        )
                    }
                }
            }
        }
    }
}

/**
 * The graphic editor: the chain as a strip of tiles, and below it the selected block drawn as a
 * faceplate with its real parameters as knobs. It edits exactly what the list editor edits, through
 * the same callbacks; choice-type parameters, which have no knob, stay in the list editor
 * ([onOpenList]).
 */
@Composable
fun GraphicEditor(
    blocks: List<PresetCodec.Block>,
    routingSymbol: String,
    revision: Int,
    isConnected: Boolean,
    paramInfo: Map<String, ParamInfo>,
    onSetFloat: (block: String, param: String, value: Float) -> Unit,
    onSetBool: (block: String, param: String, value: Boolean) -> Unit,
    onPickModel: (block: String) -> Unit,
    canPickModel: (block: String) -> Boolean,
    onOpenList: () -> Unit,
    modifier: Modifier = Modifier
) {
    val routing = blocks.firstOrNull { it.symbol == routingSymbol }
    val chain = blocks.filter { it.symbol != routingSymbol }
    var selected by rememberSaveable { mutableStateOf<String?>(null) }
    val current = chain.firstOrNull { it.symbol == selected } ?: chain.firstOrNull { it.symbol == "Amp" } ?: chain.firstOrNull()

    fun enableOf(sym: String) = routing?.params?.firstOrNull { it.isBool && it.name == BlockInfo.enableParam(sym) }

    val tiles = chain.map { b ->
        Tile(b.symbol, BlockInfo.caption(b.symbol), b.flow, enableOf(b.symbol)?.record?.asBool,
            ModelLooks.styleFor(b.symbol, b.flow))
    }

    Column(modifier.fillMaxWidth().testTag("graphic_editor")) {
        ChainStrip(tiles, current?.symbol) { selected = it }
        if (current != null) {
            BlockPanel(
                block = current,
                enable = enableOf(current.symbol),
                revision = revision,
                isConnected = isConnected,
                paramInfo = paramInfo,
                style = ModelLooks.styleFor(current.symbol, current.flow),
                canPickModel = canPickModel(current.symbol),
                onPickModel = { onPickModel(current.symbol) },
                onSetFloat = onSetFloat,
                onSetBool = onSetBool,
                onSetEnable = { p, v -> onSetBool(routingSymbol, p.name, v) },
                onOpenList = onOpenList
            )
        }
    }
}

@Composable
private fun BlockPanel(
    block: PresetCodec.Block,
    enable: PresetCodec.Param?,
    revision: Int,
    isConnected: Boolean,
    paramInfo: Map<String, ParamInfo>,
    style: GearStyle,
    canPickModel: Boolean,
    onPickModel: () -> Unit,
    onSetFloat: (String, String, Float) -> Unit,
    onSetBool: (String, String, Boolean) -> Unit,
    onSetEnable: (PresetCodec.Param, Boolean) -> Unit,
    onOpenList: () -> Unit
) {
    val floats = block.params.filter { it.isFloat }
    val bools = block.params.filter { it.isBool }
    val hasChoices = block.params.any { it.isInt }
    Surface(
        shape = RoundedCornerShape(14.dp),
        color = if (block.symbol == "Amp") Color(0xFF0B0C0E) else style.plate.c(),
        border = BorderStroke(2.dp, if (block.symbol == "Amp") Color(0xFF23272D) else style.plateEdge.c()),
        modifier = Modifier.fillMaxWidth().padding(horizontal = 12.dp, vertical = 4.dp).testTag("block_panel_${block.symbol}")
    ) {
        var on by rememberSaveable(block.symbol, revision) { mutableStateOf(enable?.record?.asBool ?: true) }
        val plate = style.plate.c()
        val screwFace = Color(0xFFB8B8C0)
        val isAmp = block.symbol == "Amp"
        val artKind = ArtKinds.forBlock(block.symbol, block.flow)
        val isPedal = artKind == "PEDAL" || artKind == "WAH"
        // Four screws in the corners of a pedal or rack body (an amp shows its screws on the cloth frame instead).
        val screws = Modifier.drawBehind {
            val inset = 11.dp.toPx()
            val rad = 3.5.dp.toPx()
            for (x in listOf(inset, size.width - inset)) for (y in listOf(inset, size.height - inset)) {
                drawCircle(Color.Black.copy(alpha = 0.4f), rad, Offset(x, y + 1.5f))
                drawCircle(
                    Brush.radialGradient(listOf(Color.White, screwFace, Color(0xFF5C5C66)), center = Offset(x - rad * 0.3f, y - rad * 0.3f), radius = rad * 1.4f),
                    rad, Offset(x, y)
                )
                drawLine(Color(0xFF26262C), Offset(x - rad * 0.6f, y - rad * 0.15f), Offset(x + rad * 0.6f, y + rad * 0.15f), strokeWidth = 1.4f, cap = StrokeCap.Round)
            }
        }
        val body: @Composable ColumnScope.() -> Unit = {
            ArtKinds.forBlock(block.symbol, block.flow)?.let { kind ->
                GearArt(kind, style, Modifier.align(Alignment.CenterHorizontally).height(84.dp).testTag("panel_art"), led = if (enable != null) on else null)
                Spacer(Modifier.height(8.dp))
            }
            Row(verticalAlignment = Alignment.CenterVertically) {
                val title = block.flow?.let { ModelNames.name(it) } ?: BlockInfo.caption(block.symbol)
                Text(
                    if (canPickModel) "$title  ▾" else title,
                    color = style.label.c(), fontSize = 20.sp, fontWeight = FontWeight.Bold, maxLines = 2,
                    overflow = TextOverflow.Ellipsis,
                    modifier = Modifier
                        .weight(1f)
                        .heightIn(min = MinTouchTarget)
                        .wrapContentHeight(Alignment.CenterVertically)
                        .then(if (canPickModel) Modifier.clickable(role = Role.Button, onClick = onPickModel) else Modifier)
                        .testTag("panel_model")
                )
                if (enable != null && !isPedal) {
                    val enableDescription = stringResource(R.string.graphic_enable_description, BlockInfo.caption(block.symbol))
                    Switch(
                        checked = on,
                        onCheckedChange = { on = it; enable.record.setBool(it); onSetEnable(enable, it) },
                        enabled = isConnected,
                        colors = SwitchDefaults.colors(checkedThumbColor = style.pointer.c(), checkedTrackColor = style.plateEdge.c()),
                        modifier = Modifier.semantics { contentDescription = enableDescription }
                            .testTag("panel_enable")
                    )
                }
            }
            if (block.symbol == "StudioCab" || block.symbol == "LiveCab") {
                // Which microphone the cabinet is recorded with (read-only: change it with the model picker).
                val mics = listOf("57OnAxis" to "SM57 on", "57OffAxis" to "SM57 off", "421" to "MD421", "U67" to "U67")
                val current = if (block.symbol == "StudioCab") mics.firstOrNull { block.flow?.endsWith(it.first) == true }?.first else null
                Row(
                    Modifier.fillMaxWidth().padding(top = 6.dp),
                    horizontalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    if (block.symbol == "StudioCab") {
                        for ((id, label) in mics) {
                            val sel = id == current
                            Text(
                                label, fontFamily = io.github.zz9pa.amplifree.ui.theme.BarlowCondensed, fontWeight = FontWeight.SemiBold, fontSize = 13.sp,
                                color = if (sel) Color(0xFF1A1205) else style.label.c(),
                                modifier = Modifier
                                    .clip(RoundedCornerShape(50))
                                    .background(if (sel) style.pointer.c() else Color.Black.copy(alpha = 0.25f))
                                    .padding(horizontal = 10.dp, vertical = 4.dp)
                            )
                        }
                    } else {
                        Text(
                            "LIVE 2x12", fontFamily = io.github.zz9pa.amplifree.ui.theme.BarlowCondensed, fontWeight = FontWeight.SemiBold, fontSize = 13.sp,
                            color = style.label.c(),
                            modifier = Modifier.clip(RoundedCornerShape(50)).background(Color.Black.copy(alpha = 0.25f))
                                .padding(horizontal = 10.dp, vertical = 4.dp)
                        )
                    }
                }
            }
            Equivalences.original(block.symbol, block.flow)?.let { original ->
                Text(
                    stringResource(R.string.graphic_based_on, original),
                    color = style.label.c().copy(alpha = 0.8f), fontSize = 13.sp,
                    modifier = Modifier.testTag("panel_original")
                )
                val uriHandler = LocalUriHandler.current
                Text(
                    stringResource(R.string.graphic_view_photo), color = Color(0xFFF2A93B), fontSize = 13.sp,
                    fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.heightIn(min = MinTouchTarget).wrapContentHeight(Alignment.CenterVertically)
                        .clickable(role = Role.Button) { uriHandler.openUri(Equivalences.imageSearchUrl(original)) }
                        .testTag("view_photo")
                )
            }
            Spacer(Modifier.height(8.dp))
            if (floats.isEmpty()) {
                Text(stringResource(R.string.graphic_no_knobs), color = style.label.c().copy(alpha = 0.7f), fontSize = 13.sp)
            }
            // Phones: 4 knobs per row; a tablet or a wide window has room for 6.
            val perRow = if (androidx.compose.ui.platform.LocalConfiguration.current.screenWidthDp >= 600) 6 else 4
            floats.chunked(perRow).forEach { row ->
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                    row.forEach { p ->
                        val v0 = p.record.asFloat
                        val range = paramInfo[(block.flow ?: block.symbol) + "." + p.name]?.sliderRange(v0)
                            ?: (if (v0 in 0f..1f) 0f..1f else null)
                        val label = p.name.removeSuffix("State")
                        if (range == null) {
                            Column(horizontalAlignment = Alignment.CenterHorizontally, modifier = Modifier.width(76.dp)) {
                                Text(label, color = style.label.c(), fontSize = 11.sp, maxLines = 1)
                                Text("%.2f".format(v0), color = style.label.c().copy(alpha = 0.7f), fontSize = 11.sp)
                            }
                        } else {
                            var shown by remember(block.symbol, p.name, revision) { mutableFloatStateOf(v0) }
                            val unit = range.start >= 0f && range.endInclusive <= 1f
                            Knob(
                                label = label,
                                value = shown,
                                range = range,
                                enabled = isConnected,
                                style = style,
                                display = if (unit) scaleDisplay(shown) else "%.1f".format(shown),
                                onPreview = { shown = it },
                                onCommit = { nv ->
                                    shown = nv
                                    p.record.setFloat(nv)
                                    onSetFloat(block.symbol, p.name, nv)
                                }
                            )
                        }
                    }
                    // Keep the last row's knobs the same width as the others.
                    repeat(4 - row.size) { Spacer(Modifier.width(76.dp)) }
                }
                Spacer(Modifier.height(6.dp))
            }
            if (bools.isNotEmpty()) {
                Row(horizontalArrangement = Arrangement.spacedBy(8.dp), modifier = Modifier.fillMaxWidth()) {
                    bools.forEach { p ->
                        var on by rememberSaveable(block.symbol, p.name, revision) { mutableStateOf(p.record.asBool) }
                        val name = p.name.removeSuffix("State")
                        Surface(
                            shape = RoundedCornerShape(8.dp),
                            color = if (on) style.plateEdge.c() else Color.Transparent,
                            border = BorderStroke(1.dp, style.plateEdge.c()),
                            modifier = Modifier
                                .heightIn(min = MinTouchTarget)
                                .clickable(enabled = isConnected, role = Role.Switch) {
                                    on = !on; p.record.setBool(on); onSetBool(block.symbol, p.name, on)
                                }
                                .semantics { stateDescription = if (on) "on" else "off"; contentDescription = name }
                                .testTag("bool_$name")
                        ) {
                            Box(Modifier.padding(horizontal = 12.dp), contentAlignment = Alignment.Center) {
                                Text(name, color = style.label.c(), fontSize = 12.sp, fontWeight = FontWeight.SemiBold)
                            }
                        }
                    }
                }
            }
            if (hasChoices) {
                Spacer(Modifier.height(8.dp))
                Text(
                    stringResource(R.string.graphic_more_options), color = Color(0xFFF2A93B), fontSize = 13.sp, fontWeight = FontWeight.SemiBold,
                    modifier = Modifier.heightIn(min = MinTouchTarget).wrapContentHeight(Alignment.CenterVertically)
                        .clickable(role = Role.Button, onClick = onOpenList).testTag("open_list")
                )
            }
            // A pedal has a big chrome footswitch that turns it on and off.
            if (isPedal && enable != null) {
                Spacer(Modifier.height(12.dp))
                val enableDescription = stringResource(R.string.graphic_enable_description, BlockInfo.caption(block.symbol))
                Box(
                    Modifier
                        .align(Alignment.CenterHorizontally)
                        .size(72.dp)
                        .shadow(6.dp, CircleShape)
                        .clip(CircleShape)
                        .background(
                            Brush.radialGradient(
                                listOf(Color(0xFFF1F3F5), Color(0xFF9AA0A8), Color(0xFF4A4F57)),
                                center = Offset(60f, 50f), radius = 260f
                            )
                        )
                        .clickable(enabled = isConnected, role = Role.Switch) {
                            on = !on; enable.record.setBool(on); onSetEnable(enable, on)
                        }
                        .semantics { contentDescription = enableDescription; stateDescription = if (on) "on" else "off" }
                        .testTag("footswitch")
                )
            }
        }
        val faceShape = RoundedCornerShape(if (isAmp) 8.dp else 14.dp)
        val face = Modifier
            .clip(faceShape)
            .background(Brush.verticalGradient(listOf(lerp(plate, Color.White, 0.12f), plate, lerp(plate, Color.Black, 0.25f))))
            .then(if (isAmp) Modifier else screws)
            .padding(14.dp)
        if (isAmp) {
            // A black cloth-covered cabinet around the coloured faceplate.
            Column(
                Modifier
                    .fillMaxWidth()
                    .background(Color(0xFF0B0C0E))
                    .drawBehind {
                        val step = 6.dp.toPx()
                        var x = -size.height
                        while (x < size.width) {
                            drawLine(Color.White.copy(alpha = 0.035f), Offset(x, size.height), Offset(x + size.height, 0f), strokeWidth = 1f)
                            x += step
                        }
                    }
                    .padding(10.dp)
            ) { Column(face, content = body) }
        } else {
            Column(face, content = body)
        }
    }
}

/** 0..1 value on a 0 to 10 dial, with a decimal only when it is not whole (same rule as the list editor). */
internal fun scaleDisplay(v: Float): String {
    val tenths = Math.round(v.coerceIn(0f, 1f) * 100f)
    return if (tenths % 10 == 0) (tenths / 10).toString() else "%d.%d".format(tenths / 10, tenths % 10)
}
