package dev.flow.deck

import android.content.SharedPreferences

data class Options(val theme:String="light",val minutes:Int=5,val standby:Boolean=true,
    val transparency:Int=28,val radius:Int=26,val iconScale:Int=100,val fontScale:Int=100,
    val wallpaper:String="",val day:Int=7,val night:Int=19){
    fun dark(system:Boolean,hour:Int)=when(theme){
        "auto"->system
        "dark"->true
        "time"->if(night>day) hour>=night || hour<day else hour in night until day
        else->false
    }
    fun save(p:SharedPreferences){
        p.edit().putString("theme",theme).putInt("minutes",minutes).putBoolean("standby",standby)
            .putInt("glass",transparency).putInt("radius",radius).putInt("icons",iconScale)
            .putInt("font",fontScale).putString("wallpaper",wallpaper)
            .putInt("day",day).putInt("night",night).apply()
    }
    companion object{
        fun read(p:SharedPreferences)=Options(p.getString("theme",null)?:"light",
            p.getInt("minutes",5),p.getBoolean("standby",true),p.getInt("glass",28),p.getInt("radius",26),
            p.getInt("icons",100),p.getInt("font",100),p.getString("wallpaper",null).orEmpty(),
            p.getInt("day",7),p.getInt("night",19))
    }
}

class VolumeStream {
    private var last:Int?=null
    private var sentAt=0L
    fun update(value:Int,now:Long):Int? {
        if(last==value || (last!=null && now-sentAt<85)) return null
        sentAt=now
        last=value
        return value
    }
    fun finish(value:Int):Int? {
        val final=value.takeUnless { it==last }
        last=null
        return final
    }
}

fun preserveRepeat(old:List<Tile>,incoming:List<Tile>)=incoming.mapIndexed { i,t ->
    val previous=old.getOrNull(i)
    if(previous?.kind==t.kind && previous.value==t.value)
        t.copy(repeatMs=if(t.repeatable) previous.repeatMs else 0,tone=previous.tone)
    else t
}

fun newer(tag:String,current:String):Boolean {
    fun parts(s:String)=s.removePrefix("v").split(".").map { it.toIntOrNull() }
    val a=parts(tag)
    val b=parts(current)
    if(a.size!=3 || b.size!=3 || null in a || null in b) return false
    for(i in a.indices) if(a[i]!=b[i]) return a[i]!!>b[i]!!
    return false
}
