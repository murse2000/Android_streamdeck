package dev.flow.deck

import android.graphics.BitmapFactory
import android.graphics.Bitmap
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.onSizeChanged
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import kotlinx.coroutines.delay
import org.json.*
import java.util.Base64
import kotlin.math.roundToInt

data class StudioPad(val id:String,val kind:String,val tile:Tile,val x:Int,val y:Int,val w:Int,val h:Int,val twice:Int,val hold:Int,val projects:List<String>,val liveGif:Boolean,val alt:JSONObject?,val command:String,val glow:Boolean,val gradient:Boolean,val side:Int,val align:Int,val swipe:Boolean,val seconds:Int,val fx:Float,val fy:Float,val dynamic:JSONObject)
data class Board(val id:String,val name:String,val folder:Boolean,val pinned:Boolean,
    val profiles:List<Pair<String,String>>,val pads:List<StudioPad>,val cols:Int,val rows:Int,val wall:String,val style:CanvasOptions,val revision:Long)

fun parseBoard(m:JSONObject):Board{
    val profiles=m.getJSONArray("profiles")
    val keys=m.getJSONArray("tiles")
    val cols=m.optInt("cols",6);val rows=m.optInt("rows",3)
    require(cols in 4..8 && rows in 3..4 && keys.length()<=cols*rows)
    val list=List(profiles.length()){i->profiles.getJSONObject(i).run{getString("id") to getString("name")}}
    val pads=List(keys.length()){i->keys.getJSONObject(i).run{
        val kind=getString("kind")
        val id=getString("id")
        val x=getInt("x");val y=getInt("y");val w=getInt("w");val h=getInt("h")
        require(x in 0 until cols && y in 0 until rows && w in 1..cols-x && h in 1..rows-y)
        val tone=listOf("slate","blue","mint","violet","amber","rose").indexOf(optString("tone"))
        val mode=if(kind in listOf("media","volume","mic"))kind else "run"
        val repeat=optInt("repeat").takeIf {it in listOf(100,200,400)}?:0
        val tile=Tile(getString("name"),getString("icon"),mode,id,w,optString("image"),repeat,tone)
        val paths=optJSONArray("projects")?:JSONArray()
        StudioPad(id,kind,tile,x,y,w,h,optInt("twice"),optInt("hold"),List(paths.length()){paths.getString(it)},optBoolean("liveGif"),optJSONObject("alternate"),optString("value"),optBoolean("glow"),optBoolean("gradient"),optInt("side"),optInt("align"),optBoolean("swipe"),optInt("seconds",60),optDouble("fx",x.toDouble()).toFloat().coerceIn(0f,(cols-w).toFloat()),optDouble("fy",y.toDouble()).toFloat().coerceIn(0f,(rows-h).toFloat()),optJSONObject("dynamic")?:JSONObject())
    }}
    return Board(m.getString("page"),m.getString("name"),m.getBoolean("folder"),m.optBoolean("pinned"),list,pads,cols,rows,m.optString("wall"),CanvasOptions.from(m.optJSONObject("style")),m.optLong("revision"))
}

val LocalGifPlaying=compositionLocalOf {true}
@Composable fun AnimatedIcon(data:String,size:Dp){
    val frames=remember(data){runCatching{
        val parts=data.split(":",limit=3)
        val times=parts[1].split(",").map{it.toLong().coerceIn(50,3000)}
        require(times.size in 1..24)
        val raw=Base64.getDecoder().decode(parts[2])
        val opt=BitmapFactory.Options().apply {inJustDecodeBounds=true}
        BitmapFactory.decodeByteArray(raw,0,raw.size,opt)
        require(opt.outWidth==times.size*56 && opt.outHeight==56)
        val bmp=BitmapFactory.decodeByteArray(raw,0,raw.size)
        times.mapIndexed { i,t -> t to Bitmap.createBitmap(bmp,i*56,0,56,56).asImageBitmap() }
    }.getOrNull()}?:return
    var i by remember(data){mutableIntStateOf(0)}
    val play=LocalGifPlaying.current
    val speed=LocalPad.current?.dynamic?.optInt("speed",100)?.coerceIn(50,200)?:100
    LaunchedEffect(data,play,speed){i=0;while(play){delay(frames[i].first*100/speed);i=(i+1)%frames.size}}
    Image(frames[i].second,null,Modifier.size(size))
}

@Composable fun StudioNav(link:Link,edit:Boolean,modifier:Modifier){
    val b=link.board?:return
    var menu by remember{mutableStateOf(false)}
    Row(modifier.glass().padding(horizontal=4.dp),verticalAlignment=Alignment.CenterVertically){
        if(edit){
            var add by remember(b.id){mutableStateOf(false)}
            TextButton({add=true},enabled=link.online){Text("새 버튼")}
            Text("탭 편집 · 드래그 이동",fontSize=13.sp,modifier=Modifier.padding(end=12.dp))
            if(add)PadDialog(link,b,null){add=false}
        }
        else{
            IconButton({link.send("select",".."){}},enabled=b.folder){Icon(Icons.Rounded.ArrowBack,"상위 화면")}
            Box {
                Row(Modifier.width(164.dp).clickable{menu=true}.padding(9.dp),verticalAlignment=Alignment.CenterVertically){
                    Text(b.name,Modifier.weight(1f),fontWeight=FontWeight.Bold,maxLines=1,overflow=TextOverflow.Ellipsis)
                    Icon(Icons.Rounded.ExpandMore,null)
                }
                DropdownMenu(menu,{menu=false}){
                    b.profiles.forEach { (id,n)-> DropdownMenuItem({Text(n)},{menu=false;link.send("select",id){}}) }
                }
            }
            if(link.state.optBoolean("sequence"))IconButton({link.send("cancel",""){} }){
                Icon(Icons.Rounded.StopCircle,"매크로 중지",tint=coral)
            } else IconButton({link.send("pin",if(b.pinned)"0" else "1"){} }){
                Icon(Icons.Rounded.PushPin,"프로필 고정",tint=if(b.pinned) blue else ink.copy(.5f))
            }
        }
    }
}

@Composable fun StudioBoard(link:Link,edit:Boolean,active:Boolean,modifier:Modifier,gap:Dp){
    val board=link.board?:return
    val free=board.style.free
    var editing by remember(board.id,edit){mutableStateOf<StudioPad?>(null)}
    editing?.let{PadDialog(link,board,it){editing=null}}
    val transition=remember(board.id){androidx.compose.animation.core.Animatable(0f)}
    LaunchedEffect(board.id){transition.animateTo(1f,androidx.compose.animation.core.tween(220))}
    var mix by remember {mutableStateOf(false)}
    var lock by remember {mutableStateOf<String?>(null)}
    val online=active && link.online
    val show=online&&!edit&&board.pads.any{it.kind in liveKinds}
    DisposableEffect(board.id,show){
        if(show)link.send("display",board.id){}
        onDispose{if(show&&link.online)link.send("display",""){};link.live.clear()}
    }
    var project by remember(board.id){mutableStateOf<StudioPad?>(null)}
    fun marked(field:String,id:String):Boolean{
        val items=link.state.optJSONArray(field)?:return false
        return (0 until items.length()).any{items.optString(it)==id}
    }
    val swipe=if(edit) Modifier else Modifier.pointerInput(board.id,board.profiles){
        var dx=0f
        detectHorizontalDragGestures(onDragStart={dx=0f},onDragEnd={
            if(kotlin.math.abs(dx)>size.width*.14f && board.profiles.isNotEmpty()){
                val i=board.profiles.indexOfFirst{it.first==board.id}
                link.send("select",board.profiles[(i+if(dx<0)1 else -1).mod(board.profiles.size)].first){}
            }
        }){_,delta->dx+=delta}
    }
    BoxWithConstraints(modifier.then(swipe).graphicsLayer{alpha=transition.value;translationY=(1f-transition.value)*18f}){
        val spacing=if(board.style.gap>0)board.style.gap.dp else gap
        val cw=(maxWidth+spacing)/board.cols
        val ch=(maxHeight-spacing)/board.rows
        val px=with(LocalDensity.current){cw.toPx()};val py=with(LocalDensity.current){ch.toPx()}
        if(edit&&free)Canvas(Modifier.fillMaxSize()){
            repeat(board.cols){drawLine(blue.copy(.35f),Offset(px*it,0f),Offset(px*it,size.height),2f)}
            repeat(board.rows){drawLine(blue.copy(.35f),Offset(0f,py*it+spacing.toPx()),Offset(size.width,py*it+spacing.toPx()),2f)}
        }
        board.pads.forEach { p ->key(board.id,p){
            var shift by remember {mutableStateOf(Offset.Zero)}
            val drag=if(!edit) Modifier.directional(p,link,online) else Modifier.pointerInput(p,edit,board.revision,px,py){
                detectDragGestures(onDragCancel={shift=Offset.Zero},onDragEnd={
                    val x=(p.x+(shift.x/px).roundToInt()).coerceIn(0,board.cols-p.w)
                    val y=(p.y+(shift.y/py).roundToInt()).coerceIn(0,board.rows-p.h)
                    val dest=board.request(p.id).put("x",p.fx+shift.x/px).put("y",p.fy+shift.y/py)
                    shift=Offset.Zero
                    if(free)link.send("place",dest.toString()){} else link.send("move","${p.id},$x,$y"){}
                }){change,amount->change.consume();shift+=amount}
            }
            val radius=p.dynamic.optInt("radius").takeIf{it in 6..38}?:LocalStyle.current.radius
            CompositionLocalProvider(LocalStyle provides LocalStyle.current.copy(radius=radius),LocalPad provides p){
            Box(Modifier.offset(cw*(if(free)p.fx else p.x.toFloat()),spacing+ch*(if(free)p.fy else p.y.toFloat())).size(cw*p.w-spacing,ch*p.h-spacing)
                .zIndex(if(shift!=Offset.Zero) 2f else 0f)
                .graphicsLayer {translationX=shift.x;translationY=shift.y}.then(drag).tileEffects(p)){
                val meta=p.dynamic
                val lit=marked("lit",p.id)||marked("active",p.id)||marked("switched",p.id)||link.state.optJSONObject("clocks")?.has(p.id)==true||
                    (p.kind=="mic"&&!link.muted)||(p.kind=="caps"&&link.state.optBoolean("caps"))
                if(!edit&&meta.optBoolean("guard")){
                    Column(Modifier.fillMaxSize().glass(false,accent(p.tile.tone),true),horizontalAlignment=Alignment.CenterHorizontally,verticalArrangement=Arrangement.Center){
                        Icon(Icons.Rounded.Lock,"잠김",tint=ink.copy(.65f));Text(p.tile.name,maxLines=1)
                    }
                }else if(!edit&&p.kind=="cycle")CycleTile(link,p,online)
                else if(!edit&&p.kind=="light")BrightnessTile(link,p)
                else if(!edit && p.kind in liveKinds){
                    LiveTile(link,p,online)
                }else if(!edit && p.kind in dashboardKinds){
                    DashboardTile(link,p,online)
                }else if(!edit && p.kind in listOf("dial","meter","mixer","output","preset","appVolume")){
                    AudioTile(p,link){mix=true}
                }else if(!edit && p.kind in listOf("ports","now","obs")){
                    val color=if(p.kind=="now")albumColor(link.state.optJSONObject("media")?.optString("art").orEmpty()) else accent(p.tile.tone)
                    Column(Modifier.fillMaxSize().glass(false,color,true)
                        .padding(10.dp),verticalArrangement=Arrangement.Center,horizontalAlignment=Alignment.CenterHorizontally){
                        when(p.kind){
                            "obs"->{
                                val status=link.state.optString("obs","확인 중")
                                Icon(Icons.Rounded.FiberManualRecord,null,tint=if(status=="녹화 중")coral else ink.copy(.4f))
                                Text("OBS · $status",fontWeight=FontWeight.Bold)
                            }
                            "now"->NowPlaying(link)
                            else->{
                                Text(p.tile.name,fontWeight=FontWeight.Bold,maxLines=1)
                                Text(link.state.optJSONObject("metrics")?.optString(p.kind)?:"—",Modifier.verticalScroll(rememberScrollState()),fontSize=15.sp)
                            }
                        }
                    }
                }else{
                    val on=marked("switched",p.id)
                    val sound=if(p.kind=="launch")link.sound(p.command) else null
                    val tile=when{
                        !edit&&p.kind=="timer" -> p.tile.copy(name=timerLabel(link,p))
                        !edit&&p.kind=="cancel" -> p.tile.copy(name=if(link.state.optBoolean("sequence"))"실행 중 · 중지" else p.tile.name)
                        on && p.alt!=null -> p.tile.copy(name=p.alt.optString("name")+" · ON",icon=p.alt.optString("icon"),image="",tone=2)
                        sound!=null -> p.tile.copy(name=p.tile.name+if(sound.optBoolean("mute"))" · 음소거" else " · "+sound.optInt("volume")+"%")
                        p.kind=="caps" -> p.tile.copy(name=p.tile.name+if(link.state.optBoolean("caps"))" · ON" else " · OFF")
                        p.kind=="transport"&&p.command=="mute" -> p.tile.copy(name=p.tile.name+if(link.state.optBoolean("silent"))" · ON" else " · OFF")
                        else -> p.tile
                    }
                    CompositionLocalProvider(LocalPad provides p,LocalGifPlaying provides (!p.liveGif||marked("active",p.id))){
                    DeckButton(if(!edit&&lit&&meta.optString("onIcon").isNotBlank())tile.copy(icon=meta.getString("onIcon"),image="") else tile,link,edit,false,online,{editing=p}, {a,v,cb->
                        when{
                            !online->cb(false)
                            a=="double"&&p.twice==2 || a=="hold"&&p.hold==2 ->project=p
                            a=="double"||a=="hold"->link.send(a,p.id,cb)
                            p.kind=="lock"->lock=p.id
                            p.kind=="back"->link.send("select","..",cb)
                            else->link.send(a,v,cb)
                        }
                    },p.twice!=0,p.hold!=0)
                    }
                }
                if(!edit)BadgeCount(link,p,Modifier.align(Alignment.TopEnd))
                if(marked("focused",p.id))Box(Modifier.matchParentSize().border(2.dp,blue,androidx.compose.foundation.shape.RoundedCornerShape(LocalStyle.current.radius.dp)))
                if(marked("active",p.id)||marked("lit",p.id)||link.state.optJSONObject("clocks")?.has(p.id)==true)
                    Box(Modifier.align(Alignment.TopStart).padding(13.dp).size(9.dp).background(green,CircleShape))
            }}
        }}
    }
    project?.let{pad->
        AlertDialog(onDismissRequest={project=null},title={Text("프로젝트 선택")},text={
            Column(Modifier.verticalScroll(rememberScrollState())){
                if(pad.projects.isEmpty())Text("PC 스마트 버튼 설정에서 프로젝트 폴더를 추가하세요.")
                pad.projects.forEachIndexed{i,name->TextButton({project=null;link.send("project","${pad.id}:$i"){} }){Text(name)}}
            }
        },confirmButton={TextButton({project=null}){Text("닫기")}})
    }
    if(mix&&online) AudioPanel(link){mix=false}
    lock?.let{id->AlertDialog(onDismissRequest={lock=null},title={Text("Windows를 잠글까요?")},
        confirmButton={Button({lock=null;link.send("run",id){}}){Text("잠금")}},
        dismissButton={TextButton({lock=null}){Text("취소")}})}
}

@Composable private fun albumColor(art:String):Color{
    val dark=LocalDark.current
    return remember(art,dark){runCatching{
        val bytes=Base64.getDecoder().decode(art)
        val bitmap=BitmapFactory.decodeByteArray(bytes,0,bytes.size,BitmapFactory.Options().apply{inSampleSize=16})
        val small=Bitmap.createScaledBitmap(bitmap,1,1,true)
        lerp(if(dark)Color(0xff172236) else Color.White,Color(small.getPixel(0,0)),if(dark).37f else .27f)
    }.getOrNull()}?:accent(3)
}

@Composable private fun NowPlaying(link:Link){
    val m=link.state.optJSONObject("media")?:return
    val title=m.optString("name","미디어 대기 중")
    val duration=m.optInt("duration").coerceAtLeast(0)
    val pos=m.optInt("position").coerceIn(0,duration)
    var seek by remember(title){mutableStateOf<Float?>(null)}
    Row(verticalAlignment=Alignment.CenterVertically){
        val img=m.optString("art")
        if(img.isNotEmpty()) TileIcon(Tile("","music","run",image=img),56.dp)
        Column(Modifier.padding(horizontal=8.dp)){
            Text(title,fontSize=18.sp,fontWeight=FontWeight.Bold,maxLines=1,overflow=TextOverflow.Ellipsis)
            Text(m.optString("artist").ifEmpty{m.optString("source")},fontSize=13.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
        }
    }
    if(duration>0)Row(verticalAlignment=Alignment.CenterVertically){
        Text("%d:%02d".format(pos/60,pos%60))
        Slider(seek?:pos.toFloat(),{seek=it},Modifier.weight(1f),valueRange=0f..duration.toFloat(),
            onValueChangeFinished={seek?.let{link.send("seek",it.toInt().toString()){} };seek=null})
        Text("%d:%02d".format(duration/60,duration%60))
    }
}
