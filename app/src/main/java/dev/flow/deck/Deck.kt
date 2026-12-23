package dev.flow.deck

import android.content.SharedPreferences
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.ui.graphics.vector.ImageVector
import org.json.*
import java.util.Base64

val profiles=listOf("기본","개발","미디어")
val icons=mapOf(
    "chrome" to Icons.Rounded.Language, "folder" to Icons.Rounded.Folder,
    "code" to Icons.Rounded.Code, "term" to Icons.Rounded.Terminal,
    "note" to Icons.Rounded.Description, "calc" to Icons.Rounded.Calculate,
    "copy" to Icons.Rounded.ContentCopy,"paste" to Icons.Rounded.ContentPaste,
    "cut" to Icons.Rounded.ContentCut,"save" to Icons.Rounded.Save,
    "shot" to Icons.Rounded.CropFree,"mic" to Icons.Rounded.MicOff,
    "moon" to Icons.Rounded.DarkMode,"key" to Icons.Rounded.Keyboard,
    "star" to Icons.Rounded.Star,"music" to Icons.Rounded.MusicNote,
    "back" to Icons.Rounded.Undo,"find" to Icons.Rounded.Search,
    "play" to Icons.Rounded.PlayArrow,"mute" to Icons.Rounded.VolumeOff,
    "media" to Icons.Rounded.SkipNext,"volume" to Icons.Rounded.VolumeUp
)
val kinds=linkedMapOf("key" to "단축키","launch" to "프로그램 ID","mic" to "마이크 전환",
    "focus" to "집중 모드","media" to "재생 위젯","volume" to "볼륨 위젯","transport" to "미디어 명령")
val commands=linkedMapOf("prev" to "이전 곡","toggle" to "재생 / 일시정지","next" to "다음 곡",
    "mute" to "음소거","up" to "볼륨 높이기","down" to "볼륨 낮추기")
fun validIconImage(image:String):Boolean{
    if(image.isEmpty()) return true
    if(image.length>8192) return false
    val bytes=runCatching{ Base64.getDecoder().decode(image) }.getOrNull() ?: return false
    return bytes.size>=8 && bytes[0]==0x89.toByte() && bytes[1]==0x50.toByte() && bytes[2]==0x4E.toByte() && bytes[3]==0x47.toByte()
}

data class Tile(val name:String,val icon:String,val kind:String,val value:String="",val span:Int=1,val image:String="",val repeatMs:Int=0,val tone:Int=0) {
    val repeatable get()=kind=="run" || kind=="key" || (kind=="transport" && value in listOf("up","down","next","prev"))
    fun localJson()=json().put("repeatMs",repeatMs).put("tone",tone)
    fun json():JSONObject{
        val o=JSONObject().put("name",name).put("icon",icon).put("kind",kind).put("value",value).put("span",span)
        if(image.isNotEmpty()) o.put("image",image)
        return o
    }
}
fun defaults(i:Int):List<Tile> {
    val apps=listOf("Chrome","탐색기","VS Code","터미널","메모장","계산기").mapIndexed { j,n ->
        val id=icons.keys.elementAt(j)
        Tile(n,id,"launch",id)
    }
    fun key(n:String,k:String,v:String)=Tile(n,k,"key",v)
    val normal=listOf(key("복사","copy","Ctrl+C"),key("붙여넣기","paste","Ctrl+V"),key("잘라내기","cut","Ctrl+X"),
        key("저장","save","Ctrl+S"),key("화면 캡처","shot","Win+Shift+S"),Tile("마이크","mic","mic"))
    val dev=listOf(key("명령 팔레트","term","Ctrl+Shift+P"),key("파일 찾기","find","Ctrl+P"),key("전체 검색","find","Ctrl+Shift+F"),
        key("실행","play","F5"),key("중단","cut","Shift+F5"),key("실행 취소","back","Ctrl+Z"))
    val music=commands.map{ Tile(it.value,when(it.key){"mute"->"mute";"toggle"->"play";else->"music"},"transport",it.key) }
    return (when(i){1->dev;2->music;else->apps})+normal+listOf(Tile("재생","media","media","",2),
        Tile("볼륨","volume","volume","",3),Tile("집중 모드","moon","focus"))
}
fun load(p:SharedPreferences,i:Int)=runCatching {
    val a=JSONArray(p.getString("tiles$i",null)!!)
    List(a.length()){j->a.getJSONObject(j).run{Tile(getString("name"),getString("icon"),getString("kind"),getString("value"),getInt("span"),optString("image",""),optInt("repeatMs").takeIf { it in listOf(100,200,400) }?:0,optInt("tone",0))}}
}.getOrElse { defaults(i) }

fun sample():List<Service> {
    val now=System.currentTimeMillis()/1000
    fun q(p:String,l:Int,m:Int)=Quota(p,l,now+m*60+59)
    return listOf(Service("ChatGPT",listOf(q("5H",72,128),q("W",61,4850))),
        Service("OpenCode Go",listOf(q("5H",100,50),q("W",83,7740),q("M",90,41340))),
        Service("Claude",listOf(q("5H",38,92),q("W",52,5910))),Service("Gemini",listOf(q("W",81,8640))))
}

data class LayoutOffer(val profile:Int,val tiles:List<Tile>)
fun parseOffer(m:JSONObject):LayoutOffer {
    val index=m.getInt("profile")
    require(index in profiles.indices)
    val a=m.getJSONArray("tiles")
    require(a.length() in 1..60)
    val tiles=List(a.length()){ i ->
        val t=a.getJSONObject(i).run {
            Tile(getString("name"),getString("icon"),getString("kind"),getString("value"),getInt("span"),optString("image",""))
        }
        require(t.name.isNotBlank() && t.name.length<=16 && t.icon in icons && t.kind in kinds && t.span in 1..6)
        require(t.value.length<=64 && when(t.kind){
            "key"->t.value.matches(Regex("[a-zA-Z0-9]+([+][a-zA-Z0-9]+)*"))
            "launch"->t.value.matches(Regex("[a-zA-Z0-9_.-]+"))
            "transport"->t.value in commands
            "volume","media"->t.span>=2 && t.value.isEmpty()
            else->t.value.isEmpty()
        })
        require(validIconImage(t.image))
        t
    }
    return LayoutOffer(index,tiles)
}
