package io.github.zz9pa.amplifree.data

import io.github.zz9pa.amplifree.bluetooth.PresetCodec
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Rule
import org.junit.Test
import org.junit.rules.TemporaryFolder
import java.io.File

class OfflineCopyTest {
    @get:Rule val tmp = TemporaryFolder()

    private val syms = listOf("Name", "Amp", "BritFlow", "Gain", "Other")
    private fun ri(k: Int, v: Int) = PresetCodec.Record(k, PresetCodec.TYPE_INT, null).also { it.setInt(v) }
    private fun preset(): PresetCodec.Preset {
        val name = PresetCodec.Record(0, PresetCodec.TYPE_STRING, null).also { it.setString("My Tone") }
        val gain = PresetCodec.Record(3, PresetCodec.TYPE_FLOAT, null).also { it.setFloat(0.75f) }
        return PresetCodec.Preset(
            mutableListOf(name, ri(PresetCodec.KEY_SECTION, 1), ri(PresetCodec.KEY_BLOCK, 1), ri(PresetCodec.KEY_FLOW, 2), gain),
            ByteArray(0), syms
        )
    }

    @Test fun roundTrip() {
        val q = OfflineCopy.decode(OfflineCopy.encode(preset()))!!
        assertEquals("My Tone", q.name)
        assertEquals("Amp", q.blocks()[0].symbol)
        assertEquals("BritFlow", q.blocks()[0].flow)
        assertEquals(0.75f, q.blocks()[0].params[0].record.asFloat, 1e-6f)
        assertEquals(syms, q.symbolTable())
    }

    @Test fun badInputIsRefused() {
        assertNull(OfflineCopy.decode("garbage"))
        assertNull(OfflineCopy.decode("amplifree-offline-1\n2\nzz\na\nb\n"))
        assertNull(OfflineCopy.decode("amplifree-offline-1\n3\n00\na\nb\n"))
        assertNull(OfflineCopy.decode("amplifree-offline-1\n1\n\na\n"))
    }

    @Test fun storeSavesAndLoads() {
        val f = File(tmp.newFolder("d"), "x.txt")
        val st = OfflineStore(f)
        assertNull(st.load())
        st.save(OfflineCopy.encode(preset()))
        assertNotNull(st.load())
        f.writeText("nonsense")
        assertNull(st.load())
    }
}
