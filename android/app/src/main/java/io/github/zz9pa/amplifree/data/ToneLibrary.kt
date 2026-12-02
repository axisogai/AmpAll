package io.github.zz9pa.amplifree.data

import java.io.File

/**
 * A small library of tones kept on the phone, one file each in [dir] (the app's private storage).
 *
 * The text of a tone is stored exactly as it was given, so it is read again by the same code that reads
 * any import (and is checked again before anything reaches the amp). [nameOf] says what a stored text is
 * called, or null when it is not a tone; it is what keeps this class free of Android code and testable.
 */
class ToneLibrary(private val dir: File, private val nameOf: (String) -> String?) {

    class Entry(val id: String, val name: String, val savedAt: Long)

    /** Every saved tone, newest first. Files that are not readable tones are left out. */
    fun list(): List<Entry> {
        val files = dir.listFiles { f -> f.isFile && f.name.endsWith(SUFFIX) } ?: return emptyList()
        return files.sortedByDescending { it.lastModified() }.mapNotNull { f ->
            val id = f.name.removeSuffix(SUFFIX)
            if (!safeId(id)) return@mapNotNull null
            val text = runCatching { f.readText() }.getOrNull() ?: return@mapNotNull null
            val name = nameOf(text) ?: return@mapNotNull null
            Entry(id, name, f.lastModified())
        }
    }

    /** The stored text for [id], or null when there is none. */
    fun read(id: String): String? {
        if (!safeId(id)) return null
        val f = File(dir, id + SUFFIX)
        return if (f.isFile) runCatching { f.readText() }.getOrNull() else null
    }

    /**
     * Keep [text]. Returns the entry, or null when it is not a tone, is too large, or the library is full.
     * Saving the same tone again does not add a second copy.
     */
    fun save(text: String): Entry? {
        if (text.length > MAX_BYTES / 2 && text.toByteArray().size > MAX_BYTES) return null
        val name = nameOf(text) ?: return null
        val existing = list()
        existing.firstOrNull { it.name == name && read(it.id) == text }?.let { return it }
        if (existing.size >= MAX_ENTRIES) return null
        dir.mkdirs()
        // Two saves in the same millisecond must not share a file.
        val stem = slug(name) + "-" + System.currentTimeMillis().toString(36)
        var id = stem
        var n = 1
        while (File(dir, id + SUFFIX).exists()) id = stem + "-" + n++
        val tmp = File(dir, "$id.tmp")
        return try {
            tmp.writeText(text)
            val target = File(dir, id + SUFFIX)
            if (!tmp.renameTo(target)) { tmp.delete(); return null }
            Entry(id, name, target.lastModified())
        } catch (e: java.io.IOException) {
            tmp.delete()
            null
        }
    }

    fun delete(id: String): Boolean {
        if (!safeId(id)) return false
        return File(dir, id + SUFFIX).delete()
    }

    companion object {
        const val SUFFIX = ".json"
        const val MAX_ENTRIES = 200
        const val MAX_BYTES = 256 * 1024

        /** Only ids this class makes itself are accepted, so a name can never point outside [dir]. */
        fun safeId(id: String) = id.isNotEmpty() && id.length <= 100 && id.all { it in 'a'..'z' || it in '0'..'9' || it == '-' }

        /** "My Lead!" -> "my-lead"; never empty. */
        fun slug(name: String): String {
            val s = name.lowercase().map { if (it in 'a'..'z' || it in '0'..'9') it else '-' }
                .joinToString("").replace(Regex("-+"), "-").trim('-').take(40)
            return s.ifEmpty { "tone" }
        }
    }
}
