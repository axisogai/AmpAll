package io.github.zz9pa.amplifree.ui.graphic

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotSame
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Assert.assertFalse
import org.junit.Test

class GraphicLogicTest {
    @Test fun captions() {
        assertEquals("FX 3", BlockInfo.caption("FX3"))
        assertEquals("CAB", BlockInfo.caption("StudioCab"))
        assertEquals("AmpEnableState", BlockInfo.enableParam("Amp"))
    }

    @Test fun knobMath() {
        assertEquals(0.5f, BlockInfo.fraction(5f, 0f..10f), 0f)
        assertEquals(0f, BlockInfo.fraction(1f, 1f..1f), 0f)
        assertEquals(1f, BlockInfo.dragged(0.9f, 0.5f, 0f..1f), 0f)
        assertEquals(0f, BlockInfo.dragged(0.1f, -0.5f, 0f..1f), 0f)
    }

    @Test fun families() {
        assertEquals("British", ModelFamilies.family("Amp", "BritGain18"))
        assertEquals("Delays", ModelFamilies.family("FX1", "AnalogDelay"))
        assertNull(ModelFamilies.family("Amp", "NotAModel"))
    }

    @Test fun stylesDiffer() {
        assertNotSame(GearStyle.forBlock("FX2", "Mods"), GearStyle.forBlock("FX2", "Delays"))
        assertNotSame(GearStyle.DEFAULT, GearStyle.forBlock("Amp", "High Gain"))
    }
}

class ArtKindsTest {
    @Test fun kinds() {
        assertEquals("COMBO", ArtKinds.forBlock("Amp", "BlackfaceLux"))
        assertEquals("HEAD", ArtKinds.forBlock("Amp", "BritPlexiLead100"))
        assertEquals("PEDAL", ArtKinds.forBlock("FX1", "Screamer"))
        assertEquals("CAB4", ArtKinds.forBlock("StudioCab", "4x12BritV30Studio57OnAxis"))
        assertEquals("CAB1", ArtKinds.forBlock("LiveCab", "1x12BlackfaceLive2x12"))
        assertNull(ArtKinds.forBlock("Air", "x"))
    }

    @Test fun everyKindHasDrawing() {
        for (k in listOf("HEAD", "COMBO", "CAB1", "CAB2", "CAB4", "PEDAL", "WAH", "RACK", "ROTARY"))
            org.junit.Assert.assertTrue(k, ArtData.KINDS[k]!!.isNotEmpty())
    }

    @Test fun imageSearch() {
        assertEquals("https://www.google.com/search?tbm=isch&q=Vox+AC-30", Equivalences.imageSearchUrl("Vox AC-30"))
    }
}

class AiPromptTest {
    @Test fun urlCarriesTheQuery() {
        val u = AiPrompt.url("Pink Floyd - Comfortably Numb")
        org.junit.Assert.assertTrue(u.startsWith("https://claude.ai/new?q="))
        org.junit.Assert.assertTrue(u.contains("Pink%20Floyd"))
        org.junit.Assert.assertFalse(u.contains(" "))
    }

    @Test fun queryIsCleaned() {
        assertEquals("a b", AiPrompt.clean("  a b\n"))
        assertEquals(AiPrompt.MAX_QUERY, AiPrompt.clean("x".repeat(500)).length)
    }
}

class AiPromptToneTest {
    @Test fun toneIsAttachedAndAddressStaysShort() {
        val small = "{\"format\":\"amplifree-tone\"}"
        assertTrue(AiPrompt.build("x", small).contains(small))
        assertTrue(AiPrompt.url("x", small).contains("amplifree-tone"))
        val big = "{" + "\"a\":1,".repeat(5000) + "}"
        assertTrue(AiPrompt.build("x", big).contains(big))
        assertFalse(AiPrompt.url("x", big).contains("%22a%22"))
        assertTrue(AiPrompt.url("x", big).length < AiPrompt.MAX_URL_QUERY + 100)
    }
}

class ToneTextTest {
    @Test fun extractsJsonFromAChatMessage() {
        assertEquals("{\"a\":1}", ToneText.extract("Here it is:\n```json\n{\"a\":1}\n```\nEnjoy"))
        assertEquals("{\"a\":{\"b\":2}}", ToneText.extract("{\"a\":{\"b\":2}}"))
        assertNull(ToneText.extract("no tone here"))
        assertNull(ToneText.extract("} {"))
    }
}
