package dev.flow.deck

import android.content.Intent
import android.content.IntentFilter
import android.os.BatteryManager
import android.graphics.BitmapFactory
import androidx.compose.foundation.*
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.*
import androidx.compose.ui.geometry.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.*
import java.util.Base64
import kotlinx.coroutines.*
import org.json.*

private val folders=setOf("windows","recent","projects","usb","android")
private val meters=setOf("stats","gpu","disk","network","uptime","battery")
val dashboardKinds=folders+meters+setOf("repo","remote","local","models","build","divider")
@Composable fun Modifier.tileEffects(p:StudioPad):Modifier{
    val shape=RoundedCornerShape(LocalStyle.current.radius.dp)
    val radius=LocalStyle.current.radius
    val color=listOf(ink,blue,green,Color(0xff8c57ed),coral,Color(0xffed9c18)).getOrElse(p.tile.tone){blue}
    var m=this
    if(p.glow)m=m.shadow(10.dp,shape,false,color,color).border(2.dp,color,shape)
    if(p.gradient)m=m.drawWithContent{
        drawContent()
        drawRoundRect(Brush.linearGradient(listOf(Color.Transparent,color.copy(.19f))),cornerRadius=CornerRadius(radius.dp.toPx()))
    }
    return m
}


@Composable fun ProfilePicture(data:String){
    val image by produceState<ImageBitmap?>(null,data){
        value=withContext(Dispatchers.Default){runCatching{
            require(data.length<=1200000)
            val bytes=Base64.getDecoder().decode(data)
            val bounds=BitmapFactory.Options().apply{inJustDecodeBounds=true}
            BitmapFactory.decodeByteArray(bytes,0,bytes.size,bounds)
            require(bounds.outWidth in 1..1200&&bounds.outHeight in 1..1200)
            BitmapFactory.decodeByteArray(bytes,0,bytes.size)?.asImageBitmap()
        }.getOrNull()}
    }
    image?.let{
        Image(it,null,Modifier.fillMaxSize(),contentScale=ContentScale.Crop)
        Box(Modifier.fillMaxSize().background(glassTint.copy(.28f)))
    }
}

@Composable fun DashboardAlerts(link:Link){
    val context=LocalContext.current
    LaunchedEffect(link.online,link.board!=null){
        if(!link.online||link.board==null)return@LaunchedEffect
        var hot=false
        var ports=""
        val last=mutableMapOf<String,Quota>()
        var batteryAt=0L
        while(isActive){
            val now=System.currentTimeMillis()/1000
            if(now>=batteryAt){
                val b=context.registerReceiver(null,IntentFilter(Intent.ACTION_BATTERY_CHANGED))
                if(b!=null){
                    val level=b.getIntExtra(BatteryManager.EXTRA_LEVEL,0)*100/b.getIntExtra(BatteryManager.EXTRA_SCALE,100).coerceAtLeast(1)
                    val temp=b.getIntExtra(BatteryManager.EXTRA_TEMPERATURE,0)/10.0
                    val state=if(b.getIntExtra(BatteryManager.EXTRA_PLUGGED,0)>0)"충전 중" else "배터리"
                    link.battery="$level% · $state · ${temp}°C"
                    if(link.state.has("quotaLimit"))link.send("battery",link.battery){}
                }
                batteryAt=now+30
            }
            val metrics=link.state.optJSONObject("metrics")
            val port=metrics?.optString("ports").orEmpty()
            if(port!=""&&ports!=""&&ports!=port)link.notice("COM 변경 · $port")
            if(port!="")ports=port
            val limit=link.state.optInt("tempLimit")
            val high=limit>0&&(metrics?.optDouble("maxTemp",0.0)?:0.0)>=limit
            if(high&&!hot)link.notice("PC 온도 경고 · ${limit}°C 이상")
            hot=high
            val threshold=link.state.optInt("quotaLimit",10)
            for(service in link.usage)for(q in service.quotas){
                val key=service.name+" "+q.period
                val old=last[key]
                if(threshold>0&&q.left!=null&&q.left<=threshold&&(old?.left?:101)>threshold)
                    link.notice("$key 잔여량 ${q.left}%")
                if(old?.reset!=null&&old.reset<=now&&q.reset!=null&&q.reset>old.reset)link.notice("$key 한도 초기화")
                if(q.left!=null)last[key]=q
            }
            delay(1200)
        }
    }
}
@Composable private fun Spark(series:JSONArray?,color:Color,percent:Boolean){
    val numbers=List(series?.length()?:0){series!!.optInt(it).toFloat()}
    Canvas(Modifier.fillMaxWidth().height(23.dp)){
        val peak=if(percent)100f else (numbers.maxOrNull()?:1f).coerceAtLeast(1f)
        val step=size.width/44
        val line=Path()
        numbers.forEachIndexed{i,v->
            val x=(44-numbers.lastIndex+i)*step
            val y=size.height*(1-v/peak)
            if(i==0)line.moveTo(x,y)else line.lineTo(x,y)
        }
        drawPath(line,color,style=Stroke(2.dp.toPx(),cap=StrokeCap.Round))
        line.lineTo(size.width,size.height);line.lineTo(step*(45-numbers.size),size.height);line.close()
        drawPath(line,Brush.verticalGradient(listOf(color.copy(.34f),Color.Transparent)))
    }
}
@Composable private fun Metric(link:Link,p:StudioPad){
    val m=link.state.optJSONObject("metrics")
    val series=m?.optJSONObject("chart")?.optJSONArray(p.kind)
    val label=when(p.kind){
        "battery"->link.battery.replace(" · ","\n")
        "stats"->m?.optString("stats").orEmpty()+"\n"+m?.optString("temperature").orEmpty()
        else->m?.optString(p.kind).orEmpty()
    }
    val percent=p.kind=="stats"||p.kind=="gpu"
    val color=if(p.kind=="gpu")Color(0xff8660ea)else if(p.kind=="network")green else blue
    Row(verticalAlignment=Alignment.CenterVertically){
        if(percent&&series!=null){
            val n=series.optInt(series.length()-1).coerceIn(0,100)
            Box(Modifier.size(if(p.h==1)38.dp else 64.dp),contentAlignment=Alignment.Center){
                CircularProgressIndicator(progress={n/100f},modifier=Modifier.fillMaxSize(),color=color,trackColor=color.copy(.12f),strokeWidth=4.dp)
                Text("$n%",fontSize=11.sp,fontWeight=FontWeight.Bold)
            }
            Spacer(Modifier.width(8.dp))
        }
        Column(Modifier.weight(1f)){
            Text(p.tile.name,fontWeight=FontWeight.Bold,fontSize=13.sp)
            Text(label.ifBlank{"측정 중"},fontSize=11.sp,lineHeight=14.sp,maxLines=if(p.h>1)6 else if(series==null)3 else 2,overflow=TextOverflow.Ellipsis)
        }
    }
    if(series!=null)Spark(series,color,percent)
    if(p.kind=="stats"&&p.h>1)Spark(m?.optJSONObject("chart")?.optJSONArray("ram"),green,true)
}
@Composable fun DashboardTile(link:Link,p:StudioPad,online:Boolean){
    var dialog by remember{mutableStateOf(false)}
    var confirm by remember{mutableStateOf(false)}
    val tool=link.audioItems("tools").find{it.optString("id")==p.id}
    val m=link.state.optJSONObject("metrics")
    val text=when(p.kind){
        "battery"->link.battery
        "stats"->m?.optString("stats").orEmpty()+"\n"+m?.optString("temperature").orEmpty()
        in meters->m?.optString(p.kind).orEmpty()
        else->tool?.optString("text").orEmpty()
    }
    val owned=tool?.optBoolean("owned")==true
    if(p.kind=="divider"){
        Row(Modifier.fillMaxSize(),verticalAlignment=Alignment.CenterVertically){
            HorizontalDivider(Modifier.weight(1f));Text(p.tile.name,Modifier.padding(6.dp),fontWeight=FontWeight.Bold);HorizontalDivider(Modifier.weight(1f))
        }
        return
    }
    fun launch(){
        if(owned&&p.kind=="local")link.send("stopServer",JSONObject().put("id",p.id).toString()){}
        else link.send("run",p.id){}
    }
    val color=when{ text=="완료"->green;text.startsWith("실패")->coral;else->blue }
    Column(Modifier.fillMaxSize().glass(false,accent(p.tile.tone),true)
        .clickable(enabled=online){
            when(p.kind){
                "local","build"->confirm=true
                else->dialog=true
            }
        }.padding(8.dp),verticalArrangement=Arrangement.Center,horizontalAlignment=Alignment.CenterHorizontally){
        if(p.kind in meters)Metric(link,p)
        else{
            Icon(when(p.kind){
                "windows"->Icons.Rounded.Window;"recent"->Icons.Rounded.History;"usb"->Icons.Rounded.Usb
                "android"->Icons.Rounded.Android;"build"->Icons.Rounded.Build;"projects"->Icons.Rounded.Folder
                "local"->Icons.Rounded.Dns;"models"->Icons.Rounded.Memory;else->Icons.Rounded.Terminal
            },null,Modifier.size(if(text=="")28.dp else 20.dp),tint=color)
            Text(p.tile.name,fontWeight=FontWeight.Bold,fontSize=14.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
            val percent=tool?.optInt("progress",-1)?:-1
            if(percent>=0&&owned)LinearProgressIndicator(progress={percent/100f},modifier=Modifier.fillMaxWidth(.85f))
            if(text!="")Text(text+if(percent>=0&&owned)"  $percent%" else "",fontSize=11.sp,lineHeight=14.sp,maxLines=2,overflow=TextOverflow.Ellipsis)
        }
    }
    if(dialog&&online){
        if(p.kind in folders)SmartPanel(link,p){dialog=false}
        else AlertDialog(onDismissRequest={dialog=false},title={Text(p.tile.name)},text={
            Column(Modifier.verticalScroll(rememberScrollState())){
                SelectionContainer {Text(text.ifBlank{"PC에서 대상을 지정하세요."})}
                val chart=m?.optJSONObject("chart")
                chart?.optJSONArray(p.kind)?.let{Spark(it,blue,p.kind=="stats"||p.kind=="gpu")}
                if(p.kind=="stats"){Text("RAM");Spark(chart?.optJSONArray("ram"),green,true)}
            }
        },confirmButton={TextButton({dialog=false}){Text("닫기")}},dismissButton={
            if(p.kind=="remote")TextButton({dialog=false;launch()}){Text("SSH 열기")}
        })
    }
    if(confirm)AlertDialog(onDismissRequest={confirm=false},title={Text(if(owned&&p.kind=="local")"서버를 중지할까요?" else p.tile.name+" 실행")},confirmButton={
        Button({confirm=false;launch()}){Text("확인")}
    },dismissButton={TextButton({confirm=false}){Text("취소")}})
}

@Composable private fun SmartPanel(link:Link,p:StudioPad,close:()->Unit){
    var ask by remember{mutableStateOf<Pair<String,String>?>(null)}
    var failed by remember{mutableStateOf(false)}
    val panel=link.panel.takeIf{it.optString("id")==p.id}
    val items=panel?.optJSONArray("rows")
    val apk=panel?.optString("apk").orEmpty()
    fun request(op:String="",key:String=""){
        link.send(if(op=="")"panel" else "pick",JSONObject().put("id",p.id).put("op",op).put("key",key).toString()){
            failed=!it
            if(it&&op=="open")close()
        }
    }
    LaunchedEffect(p.id){
        link.panel=JSONObject()
        while(isActive){
            if(ask==null)request()
            delay(if(p.kind=="windows")2300 else 8000)
        }
    }
    Dialog(onDismissRequest=close,properties=DialogProperties(usePlatformDefaultWidth=false)){
        Column(Modifier.fillMaxWidth(.82f).fillMaxHeight(.84f).clip(RoundedCornerShape(26.dp)).background(glassTint).padding(18.dp)){
            Row(verticalAlignment=Alignment.CenterVertically){
                Text(p.tile.name,Modifier.weight(1f),fontSize=21.sp,fontWeight=FontWeight.Bold)
                IconButton({request()}){Icon(Icons.Rounded.Refresh,"새로고침")}
                IconButton(close){Icon(Icons.Rounded.Close,"닫기")}
            }
            Column(Modifier.verticalScroll(rememberScrollState())){
                if(items==null||items.length()==0)Text(if(failed)"연결과 PC 설정을 확인하세요." else if(panel==null)"목록 조회 중" else "표시할 항목 없음",Modifier.padding(12.dp))
                for(i in 0 until (items?.length()?:0)){
                    val row=items!!.getJSONObject(i);val id=row.getString("key");val title=row.getString("name")
                    Row(Modifier.fillMaxWidth().padding(vertical=3.dp).clip(RoundedCornerShape(12.dp)).background(blue.copy(.06f)).padding(9.dp),
                        verticalAlignment=Alignment.CenterVertically){
                        if(row.optString("icon")!="")TileIcon(Tile(title,"star","run",image=row.getString("icon")),32.dp)
                        Column(Modifier.weight(1f).clickable(enabled=p.kind!="usb"&&p.kind!="android"){request("open",id)}.padding(9.dp)){
                            Text(title,maxLines=1,overflow=TextOverflow.Ellipsis,fontWeight=FontWeight.SemiBold)
                            if(row.optString("hint")!="")Text(row.getString("hint"),fontSize=12.sp)
                        }
                        if(p.kind=="windows")for((op,label) in listOf("min" to "최소화","max" to "확대/복원","next" to "다음 화면","close" to "닫기")){
                            TextButton({if(op=="close")ask=id to title else request(op,id)}){Text(label)}
                        }
                        if(p.kind=="android"){
                            TextButton({request("shot",id)}){Text("화면 캡처")}
                            if(apk!="")TextButton({ask=id to title}){Text("APK 설치")}
                        }
                    }
                }
            }
        }
    }
    ask?.let{(id,name)->AlertDialog(onDismissRequest={ask=null},title={Text(if(p.kind=="android")"$apk 설치" else "창 닫기")},
        text={Text(name)},confirmButton={Button({ask=null;request(if(p.kind=="android")"install" else "close",id)}){Text("확인")}},
        dismissButton={TextButton({ask=null}){Text("취소")}})}
}
