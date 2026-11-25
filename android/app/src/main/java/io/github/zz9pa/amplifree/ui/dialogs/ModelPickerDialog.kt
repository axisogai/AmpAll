package io.github.zz9pa.amplifree.ui.dialogs

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Check
import androidx.compose.material3.*
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.selected
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.window.Dialog
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.ui.ModelNames
import io.github.zz9pa.amplifree.ui.components.AmpOutlinedButton
import io.github.zz9pa.amplifree.ui.graphic.Equivalences
import io.github.zz9pa.amplifree.ui.graphic.ModelFamilies
import io.github.zz9pa.amplifree.ui.theme.*

/**
 * Choose which model a block (amp, cab, pedal) should hold. The choices are the models this
 * amp's own stored tones use, so they are known to exist on this amp.
 */
@Composable
fun ModelPickerDialog(
    title: String,
    current: String?,
    options: List<String>,
    onPick: (String) -> Unit,
    onDismiss: () -> Unit,
    /** The block being edited ("Amp", "FX1", ...); lets each model show the equipment it is based on. */
    block: String? = null
) {
    var query by rememberSaveable { mutableStateOf("") }
    var category by rememberSaveable { mutableStateOf<String?>(null) }
    val categories = remember(options, block) {
        if (block == null) emptyList()
        else options.mapNotNull { ModelFamilies.family(block, it) }.distinct().sorted()
    }
    val shown = remember(options, query, block, category) {
        options.filter { m ->
            (category == null || block == null || ModelFamilies.family(block, m) == category) && (
            ModelNames.matches(m, query) ||
                (block != null && query.isNotBlank() &&
                    Equivalences.original(block, m)?.contains(query.trim(), ignoreCase = true) == true))
        }
    }
    val pickAction = stringResource(R.string.picker_choose_action)
    Dialog(onDismissRequest = onDismiss, properties = androidx.compose.ui.window.DialogProperties(usePlatformDefaultWidth = false)) {
        Surface(
            shape = RoundedCornerShape(0.dp),
            color = AmpMetallicDark,
            modifier = Modifier.fillMaxSize().testTag("model_picker")
        ) {
            Column(Modifier.systemBarsPadding().padding(bottom = 8.dp)) {
                // Header: back, title.
                Row(Modifier.fillMaxWidth().height(56.dp), verticalAlignment = Alignment.CenterVertically) {
                    TextButton(onClick = onDismiss, modifier = Modifier.heightIn(min = 48.dp)) {
                        Icon(AmpIcons.Back, contentDescription = null, tint = AmpTextPrimary)
                        Text(stringResource(R.string.dialog_cancel), color = AmpTextPrimary, fontWeight = FontWeight.Medium)
                    }
                    Text(
                        stringResource(R.string.picker_title, title.uppercase()),
                        fontFamily = BarlowCondensed, fontWeight = FontWeight.SemiBold, fontSize = 18.sp,
                        letterSpacing = 2.5.sp, color = AmpGold,
                        modifier = Modifier.weight(1f).padding(end = 72.dp).semantics { heading() },
                        textAlign = androidx.compose.ui.text.style.TextAlign.Center
                    )
                }
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it },
                    placeholder = { Text(stringResource(R.string.picker_search), color = AmpTextSecondary) },
                    singleLine = true,
                    shape = RoundedCornerShape(12.dp),
                    colors = OutlinedTextFieldDefaults.colors(
                        focusedBorderColor = AmpGold, unfocusedBorderColor = AmpSurfaceVariant,
                        focusedContainerColor = AmpSurface, unfocusedContainerColor = AmpSurface,
                        focusedTextColor = AmpTextPrimary, unfocusedTextColor = AmpTextPrimary, cursorColor = AmpGold
                    ),
                    modifier = Modifier.fillMaxWidth().padding(horizontal = 16.dp).testTag("model_search")
                )
                if (categories.size > 1) {
                    androidx.compose.foundation.lazy.LazyRow(
                        contentPadding = PaddingValues(horizontal = 16.dp),
                        horizontalArrangement = Arrangement.spacedBy(8.dp),
                        modifier = Modifier.padding(top = 10.dp).testTag("picker_categories")
                    ) {
                        items(listOf<String?>(null) + categories) { c ->
                            val sel = c == category
                            Surface(
                                shape = RoundedCornerShape(50),
                                color = if (sel) AmpGold else AmpSurface,
                                border = BorderStroke(1.dp, if (sel) AmpGold else AmpSurfaceVariant),
                                modifier = Modifier
                                    .clickable(role = Role.Tab) { category = c }
                                    .semantics { selected = sel }
                            ) {
                                Text(
                                    c ?: stringResource(R.string.picker_all),
                                    fontFamily = BarlowCondensed, fontWeight = FontWeight.SemiBold, fontSize = 15.sp,
                                    color = if (sel) androidx.compose.ui.graphics.Color(0xFF1A1205) else AmpTextPrimary,
                                    modifier = Modifier.heightIn(min = 36.dp).wrapContentHeight(Alignment.CenterVertically)
                                        .padding(horizontal = 14.dp)
                                )
                            }
                        }
                    }
                }
                Row(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, top = 10.dp, bottom = 6.dp), horizontalArrangement = Arrangement.SpaceBetween) {
                    Text("${shown.size}", fontSize = 11.sp, fontWeight = FontWeight.SemiBold, letterSpacing = 1.5.sp, color = AmpTextSecondary)
                    Text(stringResource(R.string.picker_hint), fontSize = 11.sp, letterSpacing = 1.sp, color = AmpTextSecondary,
                        maxLines = 1, modifier = Modifier.weight(1f, fill = false).padding(start = 12.dp))
                }
                if (shown.isEmpty()) {
                    Text(stringResource(R.string.picker_no_match, query), color = AmpTextSecondary,
                        style = MaterialTheme.typography.bodySmall,
                        modifier = Modifier.padding(horizontal = 16.dp, vertical = 12.dp))
                }
                LazyColumn(
                    Modifier.weight(1f).padding(horizontal = 16.dp),
                    verticalArrangement = Arrangement.spacedBy(6.dp)
                ) {
                    items(shown) { m ->
                        val isCurrent = m == current
                        val original = block?.let { Equivalences.original(it, m) }
                        Surface(
                            color = if (isCurrent) AmpSurfaceVariant.copy(alpha = 0.5f) else AmpSurface,
                            shape = RoundedCornerShape(14.dp),
                            border = BorderStroke(if (isCurrent) 2.dp else 1.dp, if (isCurrent) AmpGold else AmpSurfaceVariant),
                            modifier = Modifier.fillMaxWidth()
                                .clickable(onClickLabel = pickAction, role = Role.Button) { onPick(m) }
                                .semantics(mergeDescendants = true) { selected = isCurrent }
                        ) {
                            Row(
                                Modifier.heightIn(min = 56.dp).padding(horizontal = 14.dp, vertical = 10.dp).fillMaxWidth(),
                                horizontalArrangement = Arrangement.SpaceBetween,
                                verticalAlignment = Alignment.CenterVertically
                            ) {
                                Column(Modifier.weight(1f)) {
                                    Text(
                                        ModelNames.name(m), color = AmpTextPrimary,
                                        fontFamily = BarlowCondensed, fontWeight = FontWeight.Bold, fontSize = 20.sp
                                    )
                                    if (original != null) {
                                        Text(original, color = AmpTextSecondary, fontSize = 13.sp, lineHeight = 17.sp)
                                    }
                                }
                                if (isCurrent) {
                                    Icon(Icons.Default.Check,
                                        contentDescription = stringResource(R.string.picker_current), tint = AmpGold)
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
