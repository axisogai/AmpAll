package io.github.zz9pa.amplifree.ui.graphic

import android.content.Context
import androidx.compose.runtime.compositionLocalOf

/** Whether knobs turn with a circular finger movement (the default) or a vertical one. */
val LocalCircularKnobs = compositionLocalOf { true }

object KnobPrefs {
    private const val FILE = "ui"
    private const val KEY = "knob_circular"

    fun circular(context: Context): Boolean =
        runCatching { context.getSharedPreferences(FILE, Context.MODE_PRIVATE).getBoolean(KEY, true) }.getOrDefault(true)

    fun setCircular(context: Context, value: Boolean) {
        runCatching { context.getSharedPreferences(FILE, Context.MODE_PRIVATE).edit().putBoolean(KEY, value).apply() }
    }
}
