package dev.flow.deck

import androidx.compose.animation.core.*
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.*
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.blur
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.*
import androidx.compose.ui.input.pointer.*
import androidx.compose.ui.unit.*
import org.json.JSONObject
import kotlin.math.abs

val LocalPad=compositionLocalOf<StudioPad?>{null}
data class CanvasOptions(val free:Boolean,val gap:Int,val blur:Int,val glass:Int,val theme:Int,val motion:Boolean){
    companion object{
        fun from(s:JSONObject?)=(s?:JSONObject()).run{
            CanvasOptions(optBoolean("free"),optInt("gap").coerceIn(0,24),optInt("blur").coerceIn(0,30),
                optInt("glass",-1).coerceIn(-1,65),optInt("theme").coerceIn(0,3),optBoolean("motion"))
        }
    }
}
fun Board.request(id:String)=JSONObject().put("page",this.id).put("revision",revision).put("id",id)

@Composable fun CanvasBackground(style:CanvasOptions?,wall:String){
    val moving=style?.motion==true
    val phase=if(moving)rememberInfiniteTransition(label="배경").animateFloat(-1f,1f,
        infiniteRepeatable(tween(17000,easing=FastOutSlowInEasing),RepeatMode.Reverse),label="이동") else null
    val tint=when(style?.theme){
        1->Color(0xff9d9aff);2->Color(0xff56d7bc);3->Color(0xffffab85);else->Color.Transparent
    }
    Box(Modifier.fillMaxSize().blur((style?.blur?:0).dp).graphicsLayer{
        if(moving){scaleX=1.12f;scaleY=1.12f;translationX=size.width*.05f*(phase?.value?:0f)}
    }){
        if(wall!="")ProfilePicture(wall) else Wallpaper(LocalStyle.current.wallpaper)
        if(tint!=Color.Transparent||moving)Canvas(Modifier.fillMaxSize()){
            val color=if(tint==Color.Transparent)blue else tint
            drawRect(Brush.radialGradient(listOf(color.copy(.42f),color.copy(.08f)),Offset(size.width*(.45f+.35f*(phase?.value?:0f)),size.height*.3f),size.width*.8f))
        }
    }
}

fun Modifier.directional(p:StudioPad,link:Link,enabled:Boolean):Modifier{
    if(!p.swipe||!enabled)return this
    return pointerInput(p){
        awaitEachGesture{
            val first=awaitFirstDown(false,PointerEventPass.Initial)
            var delta=Offset.Zero
            var moved=false
            while(true){
                val e=awaitPointerEvent(PointerEventPass.Initial)
                val c=e.changes.firstOrNull{it.id==first.id}?:break
                delta=c.position-first.position
                if(delta.getDistance()>viewConfiguration.touchSlop)moved=true
                if(moved)c.consume()
                if(!c.pressed)break
            }
            if(moved&&delta.getDistance()>24.dp.toPx()){
                val direction=if(abs(delta.x)>abs(delta.y)){if(delta.x<0)"left" else "right"}else if(delta.y<0)"up" else "down"
                link.send(direction,p.id){}
            }
        }
    }
}

private val actions=listOf(
    Triple("재생 / 정지","transport","toggle"),Triple("이전 곡","transport","prev"),Triple("다음 곡","transport","next"),
    Triple("음소거","transport","mute"),Triple("볼륨 +","transport","up"),Triple("볼륨 −","transport","down"),
    Triple("복사","key","Ctrl+C"),Triple("붙여넣기","key","Ctrl+V"),Triple("저장","key","Ctrl+S"),Triple("실행 취소","key","Ctrl+Z"),
    Triple("카운트다운","timer",""),Triple("매크로 중지","cancel",""),Triple("마이크","mic",""),Triple("볼륨","volume",""),
    Triple("앱 믹서","mixer",""),Triple("미디어","media",""),Triple("시스템","stats",""),Triple("AI 에이전트","agents","")
)
@Composable private fun Choose(title:String,choices:List<String>,index:Int,change:(Int)->Unit){
    var open by remember{mutableStateOf(false)}
    Box{
        TextButton({open=true}){Text(title+"  "+choices.getOrElse(index){"기본"}+" ▾")}
        DropdownMenu(open,{open=false}){
            choices.forEachIndexed{i,item->DropdownMenuItem({Text(item)},{open=false;change(i)})}
        }
    }
}
@Composable fun PadDialog(link:Link,b:Board,p:StudioPad?,close:()->Unit){
    val original=remember{b}
    var action by remember{mutableIntStateOf(0)}
    var name by remember{mutableStateOf(p?.tile?.name?:actions[0].first)}
    var tone by remember{mutableIntStateOf(p?.tile?.tone?.coerceIn(0,5)?:1)}
    var align by remember{mutableIntStateOf(p?.align?:0)}
    var side by remember{mutableIntStateOf(p?.side?:0)}
    var seconds by remember{mutableStateOf((p?.seconds?:60).toString())}
    val icons=listOf(p?.tile?.icon?:"play","play","star","key","music","folder","code","term","save","copy","paste","mic","volume","shot","note","find","timer","cancel","macro").distinct()
    var icon by remember{mutableIntStateOf(0)}
    var waiting by remember{mutableStateOf(false)}
    val timer=(p?.kind?:actions[action].second)=="timer"
    AlertDialog(onDismissRequest=close,title={Text(if(p==null)"새 버튼" else "버튼 편집")},text={
        Column(Modifier.verticalScroll(rememberScrollState())){
            if(p==null)Choose("동작",actions.map{it.first},action){
                if(name==actions[action].first)name=actions[it].first
                action=it
                icon=icons.indexOf(when(actions[it].second){"agents"->"star";"timer"->"timer";"cancel"->"cancel";"key"->"key";"mic"->"mic";"volume"->"volume";else->"play"})
            }
            OutlinedTextField(name,{name=it.take(30)},label={Text("이름")},singleLine=true)
            if(timer)OutlinedTextField(seconds,{seconds=it.filter(Char::isDigit).take(5)},label={Text("시간 (초)")},singleLine=true)
            Accents(tone){tone=it}
            Row(Modifier.horizontalScroll(rememberScrollState())){
                icons.forEachIndexed{i,key->IconButton({icon=i},Modifier.background(if(i==icon)blue.copy(.16f) else Color.Transparent)){
                    TileIcon(Tile("",key,"run"),26.dp)
                }}
            }
            Row{Choose("위치",listOf("위","왼쪽","오른쪽"),side){side=it};Choose("글자",listOf("가운데","왼쪽","오른쪽"),align){align=it}}
            if(b.revision!=original.revision)Text("배치가 바뀌었습니다. 편집기를 다시 열어 주세요.",color=coral)
        }
    },confirmButton={Button({
        val a=actions[action]
        val msg=original.request(p?.id?:"").put("name",name).put("icon",icons[icon]).put("kind",a.second).put("value",a.third)
            .put("tone",listOf("slate","blue","mint","violet","amber","rose")[tone]).put("side",side).put("align",align).put("seconds",seconds.toIntOrNull()?:60)
        waiting=true
        link.send("edit",msg.toString()){waiting=false;if(it)close()}
    },enabled=!waiting&&link.online&&name.isNotBlank()&&b.revision==original.revision&&(!timer||(seconds.toIntOrNull()?:0) in 1..86400)){Text("저장")}},
    dismissButton={TextButton(close){Text("취소")}})
}

fun timerLabel(link:Link,p:StudioPad):String{
    val seconds=link.state.optJSONObject("clocks")?.optInt(p.id,p.seconds)?:p.seconds
    return "%02d:%02d".format(seconds/60,seconds%60)
}
