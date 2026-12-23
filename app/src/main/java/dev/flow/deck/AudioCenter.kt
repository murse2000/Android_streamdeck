package dev.flow.deck

import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectDragGestures
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.Dialog
import androidx.compose.ui.window.DialogProperties
import org.json.JSONObject
import kotlin.math.*

fun Link.audioItems(field:String):List<JSONObject>{
    val list=state.optJSONArray(field)?:return emptyList()
    return List(list.length()){list.getJSONObject(it)}
}
fun Link.outputDevice()=audioItems("outputs").firstOrNull{it.optBoolean("selected")}
fun Link.sound(name:String)=audioItems("mixer").firstOrNull{it.optInt("id")>0&&it.optString("name").equals(name,true)}
private val panelColor:Color @Composable get()=if(LocalDark.current)Color(0xff182236) else Color(0xfff2f5fc)
private val blockColor:Color @Composable get()=if(LocalDark.current)Color(0xff283449) else Color.White
@Composable private fun Caption(name:String,mod:Modifier=Modifier,color:Color=ink,size:Int=14){
    Text(name,mod,color=color,fontSize=size.sp,fontWeight=FontWeight.SemiBold,maxLines=1,overflow=TextOverflow.Ellipsis)
}
@Composable private fun Meter(label:String,peak:Int){
    Row(Modifier.fillMaxWidth(),verticalAlignment=Alignment.CenterVertically){
        Caption(label,Modifier.width(40.dp),size=12)
        val rest=ink.copy(.09f)
        Canvas(Modifier.weight(1f).height(8.dp)){
            val step=size.width/20
            for(i in 0 until 20)drawRoundRect(if(i*5>=peak)rest else if(i>17)coral else if(i>14)Color(0xffffb235) else green,
                Offset(i*step,0f),Size(step*.78f,size.height),CornerRadius(2f))
        }
        Caption(if(peak<0)" —" else " $peak",Modifier.width(31.dp),size=12)
    }
}
@Composable fun Meters(link:Link){
    Meter("출력",link.speakerPeak)
    Spacer(Modifier.height(6.dp))
    Meter("입력",link.micPeak)
}
@Composable fun Dial(link:Link,mod:Modifier){
    val live=remember{VolumeStream()}
    var drag by remember{mutableStateOf<Int?>(null)}
    val value=drag?:link.volume
    val muted=link.state.optBoolean("silent")
    val track=ink.copy(.1f)
    Box(mod.aspectRatio(1f).pointerInput(link.online){
        var last=0f
        var current=0f
        fun angle(p:Offset)=atan2(p.y-size.height/2,p.x-size.width/2)
        detectDragGestures(onDragStart={last=angle(it);current=link.volume.toFloat()},
            onDragCancel={drag=null},onDragEnd={
                live.finish(drag?:link.volume)?.let{link.send("volume",it.toString()){}}
                drag=null
            }){change,_->
                change.consume()
                val a=angle(change.position)
                val delta=atan2(sin(a-last),cos(a-last))
                last=a
                current=(current+delta*100f/4.712389f).coerceIn(0f,100f)
                drag=current.roundToInt()
                live.update(current.roundToInt(),android.os.SystemClock.elapsedRealtime())?.let{link.send("volume",it.toString()){}}
            }
    },contentAlignment=Alignment.Center){
        Canvas(Modifier.fillMaxSize().padding(10.dp)){
            val r=size.minDimension*.5f
            val width=r*.135f
            val stroke=Stroke(width,cap=StrokeCap.Round)
            val color=if(muted)coral else blue
            drawArc(track,135f,270f,false,style=stroke)
            drawArc(color,135f,value*2.7f,false,style=stroke)
            val a=(135f+value*2.7f)*PI/180
            val tip=center+Offset(cos(a).toFloat()*r,sin(a).toFloat()*r)
            drawCircle(color,width*.83f,tip);drawCircle(Color.White,width*.48f,tip)
        }
        Column(horizontalAlignment=Alignment.CenterHorizontally){
            Caption("$value%",size=22)
            IconButton({link.send("transport","mute"){}},Modifier.size(34.dp)){
                Icon(if(muted)Icons.Rounded.VolumeOff else Icons.Rounded.VolumeUp,"출력 음소거",tint=if(muted)coral else blue)
            }
        }
    }
}
@OptIn(ExperimentalMaterial3Api::class)
@Composable fun Fader(link:Link,item:JSONObject){
    val id=item.getInt("id")
    val muted=item.optBoolean("mute")
    val live=remember(id){VolumeStream()}
    var drag by remember(id){mutableStateOf<Int?>(null)}
    val value=drag?:item.optInt("volume")
    Row(verticalAlignment=Alignment.CenterVertically){
        Caption(if(id==-2)"마이크" else item.optString("name"),Modifier.weight(1f))
        Caption("$value%",color=if(muted)coral else blue)
    }
    Row(verticalAlignment=Alignment.CenterVertically){
        IconButton({link.send("mix","$id,mute"){}},Modifier.size(36.dp)){
            Icon(if(muted)Icons.Rounded.VolumeOff else Icons.Rounded.VolumeUp,if(id==-2)"마이크 음소거" else "앱 음소거",tint=if(muted)coral else ink)
        }
        Slider(value.toFloat(),{drag=it.roundToInt()
            live.update(it.roundToInt(),android.os.SystemClock.elapsedRealtime())?.let{n->link.send("mix","$id,$n"){}}
        },Modifier.weight(1f).height(40.dp),valueRange=0f..100f,onValueChangeFinished={
            live.finish(drag?:value)?.let{link.send("mix","$id,$it"){} };drag=null
        },thumb={Box(Modifier.size(22.dp).background(blue,CircleShape))},track={Box(Modifier.fillMaxWidth().height(8.dp).clip(CircleShape).background(ink.copy(.1f))){Box(Modifier.fillMaxHeight().fillMaxWidth(it.value/100f).background(if(muted)coral else blue))}},colors=SliderDefaults.colors(thumbColor=blue,activeTrackColor=blue,inactiveTrackColor=ink.copy(.1f)))
    }
}
@Composable fun AudioTile(p:StudioPad,link:Link,open:()->Unit){
    val output=link.outputDevice()
    val selected=p.kind=="output"&&p.command==output?.optString("id")
    val device=if(p.kind=="output") link.audioItems("outputs").find{it.optString("id")==p.command} else null
    val app=if(p.kind=="appVolume")link.sound(p.command) else null
    val saved=link.audioItems("presets").any{it.optString("name")==p.command&&it.optBoolean("saved")}
    val action=when(p.kind){
        "dial"->Modifier
        "appVolume"->if(app!=null)Modifier else Modifier.clickable{open()}
        else->Modifier.clickable{when{
            p.kind=="output"&&device!=null->link.send("output",p.command){}
            p.kind=="preset"&&saved->link.send("preset",p.command){}
            else->open()
        }}
    }
    Column(Modifier.fillMaxSize().glass(selected,accent(p.tile.tone),true).then(action).padding(9.dp),
        horizontalAlignment=Alignment.CenterHorizontally,verticalArrangement=Arrangement.Center){
        when(p.kind){
            "dial"->Dial(link,Modifier)
            "meter"->Meters(link)
            "appVolume"->if(app!=null)Fader(link,app)else{
                Caption(p.command.ifBlank{"앱 선택 필요"});Caption("오디오 대기",color=ink.copy(.55f),size=12)
            }
            "output"->{
                Icon(if(selected)Icons.Rounded.CheckCircle else Icons.Rounded.Speaker,"출력 전환",tint=if(selected)green else blue)
                Caption(device?.optString("name")?:p.tile.name)
                Caption(if(selected)"사용 중" else if(device==null)"연결 끊김" else "전환",color=if(selected)green else ink.copy(.63f),size=12)
            }
            "preset"->{
                Icon(Icons.Rounded.Tune,null,tint=if(saved)blue else ink.copy(.4f))
                Caption(p.command)
                Caption(if(saved)"적용" else "저장 필요",size=11,color=ink.copy(.6f))
            }
            else->{
                Icon(Icons.Rounded.Tune,"오디오 패널",Modifier.size(30.dp),tint=blue)
                Caption("오디오 · "+link.volume+"%")
                if(p.h>1){
                    Caption(output?.optString("name")?:"출력 대기",size=12)
                    Spacer(Modifier.height(10.dp));Meters(link)
                }
            }
        }
    }
}
@Composable private fun PanelBlock(mod:Modifier,content:@Composable ColumnScope.()->Unit){
    Column(mod.fillMaxHeight().fillMaxWidth().clip(RoundedCornerShape(21.dp)).background(blockColor).verticalScroll(rememberScrollState()).padding(16.dp),content=content)
}
@Composable fun AudioPanel(link:Link,close:()->Unit){
    var save by remember{mutableStateOf<String?>(null)}
    val outputs=link.audioItems("outputs")
    val items=link.audioItems("mixer")
    Dialog(onDismissRequest=close,properties=DialogProperties(usePlatformDefaultWidth=false)){
        Column(Modifier.fillMaxWidth(.94f).fillMaxHeight(.91f).clip(RoundedCornerShape(28.dp)).background(panelColor).padding(18.dp)){
            Row(Modifier.fillMaxWidth(),verticalAlignment=Alignment.CenterVertically){
                Caption("오디오 컨트롤",Modifier.weight(1f),size=22)
                Caption(if(link.online)"PC 연결됨" else "재연결 중",color=if(link.online)green else coral)
                IconButton(close){Icon(Icons.Rounded.Close,"닫기",tint=ink)}
            }
            Spacer(Modifier.height(10.dp))
            Row(Modifier.weight(1f),horizontalArrangement=Arrangement.spacedBy(12.dp)){
                PanelBlock(Modifier.weight(.90f)){
                    Caption("전체 볼륨",size=17)
                    Dial(link,Modifier.widthIn(max=190.dp).fillMaxWidth().align(Alignment.CenterHorizontally))
                    Meters(link)
                    Spacer(Modifier.height(12.dp))
                    items.find{it.optInt("id")==-2}?.let{Fader(link,it)}
                }
                Column(Modifier.weight(1f),verticalArrangement=Arrangement.spacedBy(12.dp)){
                    PanelBlock(Modifier.weight(1f)){
                        Caption("앱별 볼륨",size=17)
                        Spacer(Modifier.height(14.dp))
                        if(items.none{it.optInt("id")>0})Caption("오디오 앱 대기 중",color=ink.copy(.55f))
                        items.filter{it.optInt("id")>0}.forEach{m->key(m.optInt("id")){
                            Fader(link,m);Spacer(Modifier.height(10.dp))
                        }}
                    }
                    PanelBlock(Modifier.weight(.94f)){
                        Caption("오디오 프리셋",size=17)
                        Spacer(Modifier.height(9.dp))
                        link.audioItems("presets").chunked(2).forEach{pair->
                            Row(Modifier.fillMaxWidth(),horizontalArrangement=Arrangement.spacedBy(7.dp)){
                                pair.forEach{item->
                                    val name=item.getString("name")
                                    val ready=item.optBoolean("saved")
                                    Row(Modifier.weight(1f).clip(RoundedCornerShape(12.dp))
                                        .background(blue.copy(if(ready).13f else .055f))
                                        .clickable{if(ready)link.send("preset",name){} else save=name}
                                        .padding(start=10.dp),verticalAlignment=Alignment.CenterVertically){
                                        Caption(name,Modifier.weight(1f),if(ready)blue else ink,13)
                                        IconButton({save=name},Modifier.size(39.dp)){
                                            Icon(if(ready)Icons.Rounded.Save else Icons.Rounded.Add,"$name 저장",Modifier.size(18.dp),tint=blue)
                                        }
                                    }
                                }
                            }
                            Spacer(Modifier.height(7.dp))
                        }
                    }
                }
                PanelBlock(Modifier.weight(1.22f)){
                    Caption("출력 장치",size=17)
                    Spacer(Modifier.height(8.dp))
                    if(outputs.isEmpty())Caption("사용 가능한 장치 없음")
                    outputs.forEach{d->
                        val selected=d.optBoolean("selected")
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(11.dp)).background(if(selected)blue.copy(.12f) else Color.Transparent)
                            .clickable{link.send("output",d.getString("id")){} }.padding(9.dp),verticalAlignment=Alignment.CenterVertically){
                            Icon(if(selected)Icons.Rounded.CheckCircle else Icons.Rounded.Speaker,null,Modifier.size(19.dp),tint=if(selected)blue else ink.copy(.44f))
                            Text(d.optString("name"),Modifier.weight(1f).padding(start=7.dp),color=if(selected)blue else ink,fontSize=12.sp,maxLines=2,overflow=TextOverflow.Ellipsis)
                        }
                    }
                }
            }
        }
        save?.let{name->AlertDialog(onDismissRequest={save=null},title={Text("$name 프리셋 저장")},
            text={Text("현재 출력 장치와 전체 볼륨, 앱별 볼륨 및 음소거로 덮어씁니다. 마이크는 변경하지 않습니다.")},
            confirmButton={TextButton({save=null;link.send("savePreset",name){} }){Text("저장")}},
            dismissButton={TextButton({save=null}){Text("취소")}})}
    }
}
