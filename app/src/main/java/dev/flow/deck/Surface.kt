package dev.flow.deck

import android.graphics.BitmapFactory
import androidx.compose.animation.*
import androidx.compose.animation.core.tween
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.*
import androidx.compose.ui.geometry.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.layout.ContentScale
import kotlinx.coroutines.delay
import java.util.Base64

val blue=Color(0xff087cff)
val ink=Color(0xff182235)
val green=Color(0xff009b76)
val coral=Color(0xffe74e59)
fun Modifier.glass(selected:Boolean=false,tint:Color=Color.White):Modifier {
    val s=RoundedCornerShape(26.dp)
    return drawBehind {
        for(step in 1..5) {
            val pad=step.dp.toPx()
            drawRoundRect(Color(0xff456aa8).copy(.022f),Offset(-pad,4.dp.toPx()-pad),
                Size(size.width+2*pad,size.height+2*pad),CornerRadius(26.dp.toPx()+pad))
        }
    }
        .clip(s).background(Brush.linearGradient(listOf(tint.copy(.89f),tint.copy(.55f))))
        .border(if(selected) 2.dp else 1.dp,if(selected) blue else Color.White.copy(.92f),s)
}

@Composable fun Backdrop(){
    Canvas(Modifier.fillMaxSize()){
        val w=size.width; val h=size.height
        drawRect(Brush.linearGradient(listOf(Color(0xffe5f1ff),Color(0xfff6f6fd),Color(0xffffe5d9)),end=Offset(w,h*.2f)))
        drawRect(Brush.radialGradient(listOf(Color(0xff9dcfff),Color.Transparent),Offset(0f,h*.89f),w*.65f))
        drawRect(Brush.radialGradient(listOf(Color(0xffbdbcf8),Color.Transparent),Offset(w,h),w*.62f))
        for(j in 0..2){
            val y=h*(.75f+j*.15f)
            val p=Path().apply {
                moveTo(0f,y)
                cubicTo(w*.44f,y-h*.42f,w*.58f,y+h*.26f,w,y-h*.52f)
                lineTo(w,h);lineTo(0f,h);close()
            }
            drawPath(p,Brush.linearGradient(listOf(Color.White.copy(.47f),Color.White.copy(.04f)),Offset(0f,y-h*.35f),Offset(w*.25f,y)))
        }
    }
}

@Composable fun Glyph(icon:String,size:Dp){
    val m=Modifier.size(size)
    when(icon){
        "chrome" -> Canvas(m){
            for((j,c) in listOf(0xffed4136,0xffffbc10,0xff16ac64).withIndex())
                drawArc(Color(c),210f+j*120,120.3f,true)
            drawCircle(Color.White,this.size.width*.235f)
            drawCircle(blue,this.size.width*.193f)
        }
        "code" -> Canvas(m){
            val w=this.size.width
            val p=Path().apply {
                moveTo(0f,.3f*w);lineTo(.14f*w,.2f*w);lineTo(.77f*w,.68f*w);lineTo(.77f*w,.32f*w)
                lineTo(.14f*w,.8f*w);lineTo(0f,.7f*w);lineTo(.75f*w,0f);lineTo(w,.11f*w)
                lineTo(w,.89f*w);lineTo(.75f*w,w);close()
            }
            drawPath(p,Brush.linearGradient(listOf(Color(0xff00bcfd),Color(0xff0568c5))))
        }
        "term" -> Box(m.background(ink,RoundedCornerShape(10.dp)),contentAlignment=Alignment.Center){
            Text(">_",color=Color.White,fontSize=(size.value*.48f).sp,fontWeight=FontWeight.Bold)
        }
        else -> Icon(icons[icon]?:Icons.Rounded.Star,null,m,tint=when(icon){
            "folder"->Color(0xffffbb06);"note","save"->blue;"moon"->Color(0xff8853ff)
            "mic"->coral;else->Color(0xff3a4559)
        })
    }
}

@Composable fun TileIcon(tile:Tile,size:Dp){
    val bitmap=remember(tile.image){
        if(tile.image.isEmpty()) null else runCatching{
            val bytes=Base64.getDecoder().decode(tile.image)
            BitmapFactory.decodeByteArray(bytes,0,bytes.size)?.asImageBitmap()
        }.getOrNull()
    }
    if(bitmap!=null) Image(bitmap,tile.name,Modifier.size(size),contentScale=ContentScale.Fit)
    else Glyph(tile.icon,size)
}

@OptIn(ExperimentalMaterial3Api::class)
@Composable fun Controls(tile:Tile,link:Link,edit:Boolean,send:(String,String)->Unit){
    var dragging by remember { mutableStateOf<Int?>(null) }
    val value=dragging?:link.volume
    if(tile.kind=="media" && !edit){
        Row(Modifier.fillMaxSize(),Arrangement.SpaceEvenly,Alignment.CenterVertically){
            listOf("prev","toggle","next").forEach { cmd ->
                IconButton(onClick={send("transport",cmd)}) {
                    Icon(when(cmd){"prev"->Icons.Rounded.SkipPrevious;"next"->Icons.Rounded.SkipNext
                        else->if(link.playing) Icons.Rounded.Pause else Icons.Rounded.PlayArrow},
                        commands[cmd],Modifier.size(if(cmd=="toggle") 42.dp else 32.dp),tint=ink)
                }
            }
        }
    } else if(tile.kind=="volume" && !edit){
        Row(Modifier.fillMaxSize().padding(horizontal=14.dp),verticalAlignment=Alignment.CenterVertically){
            IconButton(onClick={send("transport","mute")}) { Icon(Icons.Rounded.VolumeUp,"음소거 전환",Modifier.size(30.dp)) }
            Slider(value.toFloat(),{dragging=it.toInt()},Modifier.weight(1f),valueRange=0f..100f,
                onValueChangeFinished={send("volume",(dragging?:value).toString());dragging=null},
                thumb={Box(Modifier.size(29.dp).shadow(4.dp,CircleShape).background(Color.White,CircleShape))},
                track={Box(Modifier.fillMaxWidth().height(12.dp).clip(CircleShape).background(Color(0xffcbd8eb))){
                    Box(Modifier.fillMaxHeight().fillMaxWidth(it.value/100f).background(blue))
                }},
                colors=SliderDefaults.colors(thumbColor=blue,activeTrackColor=blue,inactiveTrackColor=Color(0xffc8d5e8)))
            Text("$value%",Modifier.padding(start=8.dp),fontSize=18.sp)
        }
    } else BoxWithConstraints(Modifier.fillMaxSize(),contentAlignment=Alignment.Center){
        val height=maxHeight
        val d=minOf(maxHeight*.4f,maxWidth*.43f,61.dp)
        Column(horizontalAlignment=Alignment.CenterHorizontally) {
            if(tile.kind=="mic" && !link.muted && tile.image.isEmpty()) Icon(Icons.Rounded.Mic,null,Modifier.size(d),tint=green)
            else TileIcon(tile,d)
            Spacer(Modifier.height(height*.055f))
            val label=when(tile.kind){
                "mic"->tile.name+if(link.muted) " 끔" else " 켬"
                "focus"->tile.name+if(link.focus) " 켬" else ""
                else->tile.name
            }
            Text(label,color=ink,fontSize=minOf(height.value*.16f,18f).sp,fontWeight=FontWeight.Medium,
                maxLines=1,overflow=TextOverflow.Ellipsis,modifier=Modifier.padding(horizontal=6.dp))
        }
    }
}

fun countdown(reset:Long?,now:Long):String {
    if(reset==null) return "—"
    val m=(reset-now)/60
    return when {
        reset<=now -> "갱신 대기"
        m>=1440 -> "%dd%02dh".format(m/1440,m/60%24)
        m>=60 -> "%dh%02dm".format(m/60,m%60)
        m>0 -> "${m}m"
        else -> "<1m"
    }
}
@Composable fun Usage(data:List<Service>,seconds:Int){
    var index by remember(data.map{it.name}) { mutableIntStateOf(0) }
    var now by remember { mutableLongStateOf(System.currentTimeMillis()/1000) }
    LaunchedEffect(Unit){while(true){delay(1000);now=System.currentTimeMillis()/1000}}
    LaunchedEffect(index,seconds,data.size){if(data.size>1){delay(seconds*1000L);index=(index+1)%data.size}}
    if(data.isEmpty()){
        Box(Modifier.fillMaxSize(),contentAlignment=Alignment.Center){Text("AI 잔여량 정보 대기 중",color=ink.copy(.65f))}
        return
    }
    Row(Modifier.fillMaxSize().clipToBounds().clickable{index=(index+1)%data.size},verticalAlignment=Alignment.CenterVertically) {
        AnimatedContent(data[index%data.size],Modifier.weight(1f),contentKey={it.name},transitionSpec={
            slideInVertically(tween(420)){it} togetherWith slideOutVertically(tween(420)){-it}
        },label="서비스 전환"){ s ->
            Row(Modifier.fillMaxSize().padding(horizontal=8.dp),horizontalArrangement=Arrangement.spacedBy(24.dp),
                verticalAlignment=Alignment.CenterVertically){
                Text(s.name,Modifier.width(178.dp),fontWeight=FontWeight.Bold,fontSize=20.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
                VerticalDivider(Modifier.height(32.dp),color=ink.copy(.18f))
                s.quotas.forEach { q ->
                    Column(Modifier.weight(1f)){
                        Row(Modifier.fillMaxWidth(),horizontalArrangement=Arrangement.SpaceBetween,verticalAlignment=Alignment.CenterVertically) {
                            Text(q.period,fontSize=15.sp)
                            Text(q.left?.let{"$it%"}?:"—",fontSize=18.sp,fontWeight=FontWeight.Bold)
                            Text(countdown(q.reset,now),fontSize=14.sp)
                        }
                        Spacer(Modifier.height(6.dp))
                        Box(Modifier.fillMaxWidth().height(7.dp).clip(CircleShape).background(if(q.left==null) Color.LightGray else coral.copy(.8f))){
                            q.left?.let { Box(Modifier.fillMaxHeight().fillMaxWidth(it/100f).background(green)) }
                        }
                    }
                }
            }
        }
        Column(Modifier.padding(horizontal=10.dp),verticalArrangement=Arrangement.spacedBy(4.dp)){
            repeat(data.size.coerceAtMost(4)){Box(Modifier.size(6.dp).background(if(it==index%4) blue else Color(0xffaeb8c7),CircleShape))}
        }
    }
}
