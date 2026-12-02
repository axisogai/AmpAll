package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalClipboardManager
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.AnnotatedString
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.ui.theme.AmpGold
import io.github.zz9pa.amplifree.ui.theme.AmpTextSecondary

/**
 * Asks which song or artist, then opens Claude with the request typed in. The request is also copied,
 * so it can be pasted if the browser or the Claude app does not fill it in. [toneJson] is the tone now
 * loaded, attached as the template so Claude does not have to ask for one. Nothing is sent from here:
 * the person sends the message in Claude.
 */
@Composable
fun AiToneDialog(toneJson: String? = null, onDismiss: () -> Unit) {
    var query by rememberSaveable { mutableStateOf("") }
    val clipboard = LocalClipboardManager.current
    val uriHandler = LocalUriHandler.current
    val ready = AiPrompt.clean(query).isNotEmpty()
    AlertDialog(
        onDismissRequest = onDismiss,
        title = { Text(stringResource(R.string.ai_tone_title)) },
        text = {
            Column {
                Text(stringResource(R.string.ai_tone_hint), color = AmpTextSecondary)
                OutlinedTextField(
                    value = query,
                    onValueChange = { query = it.take(AiPrompt.MAX_QUERY) },
                    label = { Text(stringResource(R.string.ai_tone_field)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth().testTag("ai_query")
                )
            }
        },
        confirmButton = {
            TextButton(
                enabled = ready,
                onClick = {
                    clipboard.setText(AnnotatedString(AiPrompt.build(query, toneJson)))
                    uriHandler.openUri(AiPrompt.url(query, toneJson))
                    onDismiss()
                },
                modifier = Modifier.testTag("ai_open")
            ) { Text(stringResource(R.string.ai_tone_open), color = AmpGold) }
        },
        dismissButton = { TextButton(onClick = onDismiss) { Text(stringResource(R.string.dialog_cancel)) } }
    )
}
