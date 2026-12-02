package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.data.ToneLibrary
import io.github.zz9pa.amplifree.ui.theme.AmpGold
import io.github.zz9pa.amplifree.ui.theme.AmpTextSecondary

/** The tones kept on this phone. Tapping one offers it for loading; deleting asks first. */
@Composable
fun LibraryDialog(
    entries: List<ToneLibrary.Entry>,
    onApply: (String) -> Unit,
    onDelete: (String) -> Unit,
    onDismiss: () -> Unit
) {
    var toDelete by rememberSaveable { mutableStateOf<String?>(null) }
    val doomed = entries.firstOrNull { it.id == toDelete }
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(stringResource(R.string.library_title)) },
        text = {
            if (entries.isEmpty()) {
                Text(stringResource(R.string.library_empty), color = AmpTextSecondary)
            } else {
                LazyColumn(modifier = Modifier.heightIn(max = 360.dp).testTag("library_list")) {
                    items(entries, key = { it.id }) { e ->
                        Row(
                            modifier = Modifier.fillMaxWidth(),
                            verticalAlignment = Alignment.CenterVertically,
                            horizontalArrangement = Arrangement.SpaceBetween
                        ) {
                            Text(
                                e.name.ifBlank { "—" },
                                modifier = Modifier.weight(1f).clickable { onApply(e.id) }
                                    .padding(vertical = 14.dp).heightIn(min = 48.dp),
                                maxLines = 2
                            )
                            TextButton(onClick = { toDelete = e.id }) {
                                Text(stringResource(R.string.library_delete), color = AmpTextSecondary)
                            }
                        }
                    }
                }
            }
        },
        confirmButton = {
            TextButton(onClick = onDismiss) { Text(stringResource(R.string.library_close), color = AmpGold) }
        }
    )
    if (doomed != null) {
        AlertDialog(
            onDismissRequest = { toDelete = null },
            title = { Text(stringResource(R.string.library_delete_title)) },
            text = { Text(stringResource(R.string.library_delete_body, doomed.name)) },
            confirmButton = {
                TextButton(onClick = { onDelete(doomed.id); toDelete = null }) {
                    Text(stringResource(R.string.library_delete), color = AmpGold)
                }
            },
            dismissButton = { TextButton(onClick = { toDelete = null }) { Text(stringResource(R.string.import_cancel)) } }
        )
    }
}
