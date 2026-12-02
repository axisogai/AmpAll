package io.github.zz9pa.amplifree.ui.graphic

import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.testTag
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import io.github.zz9pa.amplifree.R
import io.github.zz9pa.amplifree.ui.components.AmpOutlinedButton
import io.github.zz9pa.amplifree.ui.theme.AmpSurface
import io.github.zz9pa.amplifree.ui.theme.AmpTextSecondary

/** Shown above the editor while it displays the saved copy of the last tone instead of the amp. */
@Composable
fun OfflineBanner(onConnect: () -> Unit, modifier: Modifier = Modifier) {
    Row(
        modifier.fillMaxWidth().background(AmpSurface).padding(horizontal = 12.dp, vertical = 8.dp).testTag("offline_banner"),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        Text(
            stringResource(R.string.offline_banner), color = AmpTextSecondary, fontSize = 13.sp,
            modifier = Modifier.weight(1f)
        )
        AmpOutlinedButton(stringResource(R.string.offline_connect), onConnect)
    }
}
