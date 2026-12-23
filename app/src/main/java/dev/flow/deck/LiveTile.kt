package dev.flow.deck

import android.graphics.BitmapFactory
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.*
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.draw.clipToBounds
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.*
import androidx.compose.material3.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.*
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.*
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.*
import kotlinx.coroutines.*
import java.util.Base64

val liveKinds=setOf("screen","camera","tail","agents")

@Composable fun LiveTile(link:Link,p:StudioPad,online:Boolean){
    val frame=link.live[p.id]
    val jpeg=if(online)frame?.optString("jpeg").orEmpty() else ""
    val picture by produceState<ImageBitmap?>(null,jpeg){
        value=if(jpeg.isEmpty())null else withContext(Dispatchers.Default){
            runCatching{
                require(jpeg.length<=2200000)
                val data=Base64.getDecoder().decode(jpeg)
                val o=BitmapFactory.Options().apply{inJustDecodeBounds=true}
                BitmapFactory.decodeByteArray(data,0,data.size,o)
                require(o.outWidth in 1..1600&&o.outHeight in 1..1600)
                BitmapFactory.decodeByteArray(data,0,data.size).asImageBitmap()
            }.getOrNull()
        }
    }
    val text=if(!online)"연결 대기" else frame?.optString("text")?:"확인 중"
    var large by remember(online){mutableStateOf(false)}
    var right by remember(large){mutableStateOf(false)}
    var full by remember(large){mutableStateOf(false)}
    var wheel by remember(large){mutableStateOf(false)}
    var sound by remember(large,online,frame?.optBoolean("canListen")){mutableStateOf(false)}
    var scaleFactor by remember(large){mutableFloatStateOf(1f)}
    var pan by remember(large){mutableStateOf(Offset.Zero)}
    var navigate by remember(large){mutableStateOf(false)}
    val pulse=if(p.kind=="agents")Completion(link,frame) else false
    val avc=online&&frame?.optBoolean("avc")==true
    val control=frame?.optBoolean("control")==true
    @Composable fun Content(big:Boolean){
        Column(Modifier.fillMaxSize().padding(if(big&&full)0.dp else if(big)18.dp else 10.dp),verticalArrangement=Arrangement.Top){
            if(!big||!full)Row(verticalAlignment=Alignment.CenterVertically){
                Text(p.tile.name,Modifier.weight(1f),fontWeight=FontWeight.Bold,fontSize=if(big)21.sp else 15.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
                if(big){
                    if(avc)Text((if(frame?.optBoolean("wgc")==true)"WGC " else "")+(if(frame?.optBoolean("gpu")==true)"GPU" else "CPU")+" · "+frame?.optInt("actual")+" FPS\n"+frame?.optInt("rtt")+" ms RTT · "+frame?.optInt("kbps")+" kbps",fontSize=11.sp,lineHeight=14.sp)
                    if(p.kind=="screen"&&frame?.optBoolean("canListen")==true)TextButton({sound=!sound}){Text(if(sound)"소리 끄기" else "소리 켜기")}
                    if(control)TextButton({navigate=!navigate}){Text(if(navigate)"마우스" else "확대 이동")}
                    if(scaleFactor>1f)TextButton({scaleFactor=1f;pan=Offset.Zero}){Text("1×")}
                    if(p.kind=="screen")TextButton({full=true}){Text("전체 화면")}
                    if(control&&!navigate)TextButton({wheel=!wheel}){Text(if(wheel)"휠 모드" else "드래그")}
                    if(control&&!navigate)TextButton({right=!right}){Text(if(right)"우클릭" else "좌클릭")}
                    TextButton({large=false}){Text("닫기")}
                }else Text("↗",color=blue)
            }
            Spacer(Modifier.height(5.dp))
            val progress=frame?.optInt("progress",-1)?:-1
            val img=picture
            if(avc||img!=null&&jpeg.isNotEmpty()){
                BoxWithConstraints(Modifier.weight(1f).fillMaxWidth().clipToBounds(),contentAlignment=Alignment.Center){
                    val w=if(avc)frame!!.optInt("w").coerceIn(16,1280) else img!!.width
                    val h=if(avc)frame!!.optInt("h").coerceIn(16,1280) else img!!.height
                    val scale=minOf(maxWidth.value/w,maxHeight.value/h)
                    val input=if(!big)Modifier else if(control&&!navigate)Modifier.mouseInput(link,p.id,true,right,wheel){full=!full}
                    else Modifier.pointerInput(w,h){detectTransformGestures{_,delta,factor,_->
                        val z=(scaleFactor*factor).coerceIn(1f,5f)
                        val x=size.width*(z-1)/2;val y=size.height*(z-1)/2
                        pan=Offset((pan.x+delta.x).coerceIn(-x,x),(pan.y+delta.y).coerceIn(-y,y))
                        scaleFactor=z
                    }}.pointerInput(p.id){detectTapGestures(onDoubleTap={full=!full})}
                    val bounds=Modifier.size((w*scale).dp,(h*scale).dp).graphicsLayer{if(big){scaleX=scaleFactor;scaleY=scaleFactor;translationX=pan.x;translationY=pan.y}}.clip(RoundedCornerShape(if(full)0.dp else 10.dp)).then(input)
                    if(avc){if(big==large)Movie(link,p.id,w,h,bounds)}
                    else Image(img!!,p.tile.name,bounds)
                }
                            if(progress>=0)Row(verticalAlignment=Alignment.CenterVertically){
                    LinearProgressIndicator(progress={progress/100f},modifier=Modifier.weight(1f))
                    Text(" "+progress+"%",fontSize=12.sp)
                }
            }else if(text=="PC에서 소스 선택"){
                Column(Modifier.weight(1f).fillMaxWidth().clip(RoundedCornerShape(16.dp)).background(glassTint.copy(.24f)),
                    horizontalAlignment=Alignment.CenterHorizontally,verticalArrangement=Arrangement.Center){
                    val symbol=when(p.kind){"screen"->Icons.Rounded.DesktopWindows;"camera"->Icons.Rounded.Videocam;else->Icons.Rounded.Terminal}
                    Icon(symbol,null,Modifier.size(if(big||p.h>1)44.dp else 24.dp),tint=blue.copy(.72f))
                    Text(text,fontSize=if(big)18.sp else 13.sp,color=ink.copy(.76f))
                    if(big)Text("Flow Deck Desktop에서 이 버튼을 선택하고 공유할 대상을 지정하세요.",Modifier.padding(12.dp),fontSize=15.sp)
                }
            }else if(p.kind=="agents"&&big&&frame!=null){
                ActivityPanel(frame,p,link)
            }else if(p.kind=="agents"&&text.contains("\n")){
                val lines=text.lines()
                if(p.w==1&&!big){
                    if(text.contains("승인 대기"))Text("승인 대기",fontSize=13.sp,color=coral,fontWeight=FontWeight.Bold)
                    else Text(lines.count{it.contains("작업 중")}.toString()+" 작업 중",fontSize=13.sp)
                }
                else lines.forEach{line->
                    val running=line.contains("작업 중")
                    val color=when{running->green;line.contains("오류")||line.contains("승인 대기")||line.contains("응답 지연")->coral;line.contains("완료")->blue;else->ink.copy(.35f)}
                    Row(Modifier.weight(1f).fillMaxWidth().padding(vertical=3.dp).clip(RoundedCornerShape(15.dp)).background(if(line.contains("승인 대기"))coral.copy(.2f) else glassTint.copy(.32f)).padding(horizontal=9.dp),verticalAlignment=Alignment.CenterVertically){
                        Box(Modifier.size(8.dp).background(color,CircleShape))
                        Text(line.substringBefore("     "),Modifier.padding(start=7.dp).weight(1f),fontWeight=FontWeight.SemiBold,fontSize=if(big)20.sp else 14.sp,maxLines=1)
                        Text(line.substringAfter("     "),fontWeight=if(running)FontWeight.SemiBold else FontWeight.Normal,fontSize=if(big)18.sp else 12.sp,maxLines=1,color=ink.copy(.8f))
                    }
                }
            }else{
                if(progress>=0)Row(verticalAlignment=Alignment.CenterVertically){
                    LinearProgressIndicator(progress={progress/100f},modifier=Modifier.weight(1f))
                    Text(" "+progress+"%",fontSize=12.sp)
                }
                val scroll=rememberScrollState()
                LaunchedEffect(text){scroll.scrollTo(scroll.maxValue)}
                Text(if(big)text else text.lines().takeLast(if(p.h>1)5 else 2).joinToString("\n"),
                    Modifier.weight(1f,fill=false).then(if(big)Modifier.verticalScroll(scroll) else Modifier),
                    fontFamily=if(p.kind=="tail")FontFamily.Monospace else FontFamily.Default,
                    fontSize=if(big)16.sp else 13.sp,lineHeight=if(big)21.sp else 17.sp,overflow=TextOverflow.Ellipsis)
            }
        }
    }
    Box(Modifier.fillMaxSize().glass(pulse,if(pulse)green.copy(.5f) else accent(p.tile.tone),true).clickable(enabled=online){large=true}){Content(false)}
    if(large){
        DisposableEffect(p.id){
            link.send("zoom",p.id){}
            onDispose{if(link.online)link.send("zoom",""){}}
        }
        DisposableEffect(sound){
            if(sound){link.playback.start();link.send("listen",p.id){}}
            onDispose{if(sound||p.kind=="screen"){link.playback.stop();if(link.online)link.send("listen",""){} }}
        }
        Dialog({if(full)full=false else large=false},properties=DialogProperties(usePlatformDefaultWidth=false)){
            Box(Modifier.fillMaxSize(if(full)1f else .94f).clip(RoundedCornerShape(if(full)0.dp else 28.dp)).background(glassTint)){Content(true)}
        }
    }
}
