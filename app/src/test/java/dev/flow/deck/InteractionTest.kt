package dev.flow.deck

import org.junit.Assert.*
import org.junit.Test

class InteractionTest {
    @Test fun volumeSendsWhileDraggingAndFlushesOnce(){
        val stream=VolumeStream()
        assertEquals(10,stream.update(10,0))
        assertNull(stream.update(15,10))
        assertEquals(32,stream.update(32,86))
        assertEquals(40,stream.finish(40))
        assertEquals(50,stream.update(50,100))
        assertNull(stream.finish(50))
    }
    @Test fun repeatIsOptInAndDoesNotFollowChangedCommands(){
        val key=Tile("복사","copy","key","Ctrl+C")
        val local=key.copy(repeatMs=200)
        assertEquals(0,key.repeatMs)
        assertEquals(200,preserveRepeat(listOf(local),listOf(key)).single().repeatMs)
        assertEquals(0,preserveRepeat(listOf(local),listOf(key.copy(value="Ctrl+X"))).single().repeatMs)
        assertFalse(key.copy(kind="launch").repeatable)
        assertFalse(key.copy(kind="transport",value="toggle").repeatable)
        assertTrue(key.copy(kind="transport",value="up").repeatable)
    }
    @Test fun scheduledThemeHandlesMidnight(){
        val p=Options(theme="time")
        assertTrue(p.dark(false,19))
        assertTrue(p.dark(false,0))
        assertFalse(p.dark(true,7))
        assertTrue(p.copy(night=2,day=8).dark(false,5))
        assertFalse(p.copy(night=2,day=8).dark(false,20))
    }
    @Test fun releasesUseNumericVersionOrder(){
        assertTrue(newer("v0.10.1","0.3.9"))
        assertFalse(newer("v0.2.9","0.3.0"))
        assertFalse(newer("v0.3.0","0.3.0"))
        assertFalse(newer("v1.1.1-preview","0.3.0"))
    }
}
