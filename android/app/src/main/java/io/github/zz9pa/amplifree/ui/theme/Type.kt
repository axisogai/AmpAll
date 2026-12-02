package io.github.zz9pa.amplifree.ui.theme

import androidx.compose.material3.Typography
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import io.github.zz9pa.amplifree.R

/** Barlow for text, Barlow Condensed for titles and numbers (both SIL Open Font License, see NOTICE.md). */
val Barlow = FontFamily(
    Font(R.font.barlow_regular, FontWeight.Normal),
    Font(R.font.barlow_medium, FontWeight.Medium),
    Font(R.font.barlow_semibold, FontWeight.SemiBold),
    Font(R.font.barlow_semibold, FontWeight.Bold)
)

val BarlowCondensed = FontFamily(
    Font(R.font.barlow_condensed_semibold, FontWeight.SemiBold),
    Font(R.font.barlow_condensed_bold, FontWeight.Bold),
    Font(R.font.barlow_condensed_bold, FontWeight.ExtraBold)
)

private val base = Typography()

val Typography = Typography(
    displayLarge = base.displayLarge.copy(fontFamily = BarlowCondensed),
    displayMedium = base.displayMedium.copy(fontFamily = BarlowCondensed),
    displaySmall = base.displaySmall.copy(fontFamily = BarlowCondensed),
    headlineLarge = base.headlineLarge.copy(fontFamily = BarlowCondensed),
    headlineMedium = base.headlineMedium.copy(fontFamily = BarlowCondensed),
    headlineSmall = base.headlineSmall.copy(fontFamily = BarlowCondensed),
    titleLarge = base.titleLarge.copy(fontFamily = BarlowCondensed),
    titleMedium = base.titleMedium.copy(fontFamily = BarlowCondensed),
    titleSmall = base.titleSmall.copy(fontFamily = Barlow),
    bodyLarge = base.bodyLarge.copy(fontFamily = Barlow),
    bodyMedium = base.bodyMedium.copy(fontFamily = Barlow),
    bodySmall = base.bodySmall.copy(fontFamily = Barlow),
    labelLarge = base.labelLarge.copy(fontFamily = Barlow),
    labelMedium = base.labelMedium.copy(fontFamily = Barlow),
    labelSmall = base.labelSmall.copy(fontFamily = Barlow)
)
