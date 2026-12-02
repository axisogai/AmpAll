package io.github.zz9pa.amplifree.ui.graphic

/** Pulls a tone out of text that was copied or shared from a chat: it may carry words or a code fence around the JSON. */
object ToneText {

    /** The text from the first `{` to the last `}`, or null when there is none. The caller still validates it. */
    fun extract(text: String): String? {
        val a = text.indexOf('{')
        val b = text.lastIndexOf('}')
        if (a < 0 || b <= a) return null
        return text.substring(a, b + 1)
    }
}
