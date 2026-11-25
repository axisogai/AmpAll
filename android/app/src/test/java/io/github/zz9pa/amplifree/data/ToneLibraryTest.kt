package io.github.zz9pa.amplifree.data

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder

class ToneLibraryTest {
    @get:Rule val tmp = TemporaryFolder()

    private fun lib() = ToneLibrary(tmp.newFolder("lib")) { Regex("\"name\":\"([^\"]*)\"").find(it)?.groupValues?.get(1) }
    private fun tone(name: String) = "{\"format\":\"amplifree-tone\",\"name\":\"$name\"}"

    @Test fun saveListReadDelete() {
        val l = lib()
        val e = l.save(tone("My Lead!"))!!
        assertTrue(e.id.startsWith("my-lead-"))
        assertEquals(listOf("My Lead!"), l.list().map { it.name })
        assertEquals(tone("My Lead!"), l.read(e.id))
        assertTrue(l.delete(e.id))
        assertTrue(l.list().isEmpty())
        assertNull(l.read(e.id))
    }

    @Test fun sameToneIsNotSavedTwice() {
        val l = lib()
        val a = l.save(tone("A"))!!
        val b = l.save(tone("A"))!!
        assertEquals(a.id, b.id)
        assertEquals(1, l.list().size)
        assertNotNull(l.save(tone("A").replace("}", ",\"x\":1}")))
        assertEquals(2, l.list().size)
    }

    @Test fun notATone() {
        assertNull(lib().save("hello"))
    }

    @Test fun idsCannotEscapeTheFolder() {
        val l = lib()
        assertNull(l.read("../secret"))
        assertFalse(l.delete("../secret"))
        assertFalse(ToneLibrary.safeId("a/b"))
        assertFalse(ToneLibrary.safeId(""))
        assertEquals("tone", ToneLibrary.slug("!!!"))
    }

    @Test fun fullLibraryRefuses() {
        val l = lib()
        for (i in 1..ToneLibrary.MAX_ENTRIES) assertNotNull(l.save(tone("t$i")))
        assertNull(l.save(tone("one more")))
    }
}
