package io.github.zz9pa.amplifree.data

import io.github.zz9pa.amplifree.bluetooth.PresetCodec
import java.io.File

/**
 * The last tone read from the amp, kept as text so the editor can show it when the amp is not connected.
 * Layout: a header line, the number of symbol names, the tone's bytes in hex, then one symbol name per line.
 * Pure Kotlin, so it can be tested without a phone.
 */
object OfflineCopy {
    private const val HEADER = "amplifree-offline-1"
    const val MAX_CHARS = 3_000_000

    fun encode(p: PresetCodec.Preset): String {
        val names = p.symbolTable()
        val sb = StringBuilder()
        sb.append(HEADER).append('\n').append(names.size).append('\n')
        for (b in p.encode()) {
            val v = b.toInt() and 0xFF
            sb.append("0123456789abcdef"[v shr 4]).append("0123456789abcdef"[v and 15])
        }
        sb.append('\n')
        for (n in names) sb.append(n.replace('\n', ' ')).append('\n')
        return sb.toString()
    }

    /** The tone, or null when the text is not a copy made by [encode] or holds no blocks. */
    fun decode(text: String): PresetCodec.Preset? {
        if (text.length > MAX_CHARS) return null
        return runCatching {
            val lines = text.split('\n')
            if (lines.size < 4 || lines[0] != HEADER) return null
            val count = lines[1].toInt()
            val hex = lines[2]
            if (hex.length % 2 != 0) return null
            val names = lines.subList(3, lines.size).let { if (it.lastOrNull() == "") it.dropLast(1) else it }
            if (names.size != count) return null
            val body = ByteArray(hex.length / 2) { i ->
                ((Character.digit(hex[2 * i], 16) shl 4) or Character.digit(hex[2 * i + 1], 16)).also {
                    if (Character.digit(hex[2 * i], 16) < 0 || Character.digit(hex[2 * i + 1], 16) < 0) return null
                }.toByte()
            }
            val preset = PresetCodec.decode(body, names)
            if (preset.blocks().isEmpty()) null else preset
        }.getOrNull()
    }
}

/** Keeps the copy in one private file; written whole to a temporary file first so a crash cannot leave half of it. */
class OfflineStore(private val file: File) {
    fun save(text: String): Boolean {
        val tmp = File(file.parentFile, file.name + ".tmp")
        return try {
            tmp.writeText(text)
            tmp.renameTo(file).also { if (!it) tmp.delete() }
        } catch (e: java.io.IOException) {
            tmp.delete(); false
        }
    }

    fun load(): PresetCodec.Preset? {
        if (!file.isFile || file.length() > OfflineCopy.MAX_CHARS) return null
        return runCatching { OfflineCopy.decode(file.readText()) }.getOrNull()
    }
}
