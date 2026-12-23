package dev.flow.deck

import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.*
import org.json.JSONObject
import kotlinx.coroutines.delay
import android.media.*
import kotlin.math.abs

@Composable fun FolderSymbols(p:StudioPad,d:Dp){
    val list=p.dynamic.getJSONArray("folder")
    Column(Modifier.size(d)){
        repeat(2){r->Row{repeat(2){c->
            if(2*r+c<list.length())Glyph(list.getString(2*r+c),d*.47f) else Spacer(Modifier.size(d*.47f))
        }}}
    }
}
@Composable fun BadgeCount(link:Link,p:StudioPad,modifier:Modifier){
    val n=when(val key=p.dynamic.optString("badge")){
        "folder"->p.dynamic.optInt("count")
        "running"->link.state.optJSONArray("active")?.length()?:0
        "jobs","alerts"->link.state.optInt(key)
        else->0
    }
    if(n>0)Text(n.toString(),modifier.padding(8.dp).background(coral,CircleShape).padding(horizontal=7.dp,vertical=3.dp),color=Color.White,fontSize=12.sp)
}
@Composable fun CycleTile(link:Link,p:StudioPad,online:Boolean){
    val items=p.dynamic.optJSONArray("choices")
    val n=items?.length()?:0
    var index by remember(p.id,n){mutableIntStateOf(0)}
    val item=items?.optJSONObject(index)
    Column(Modifier.fillMaxSize().glass(false,accent(p.tile.tone),true).clickable(enabled=online&&item!=null){
        link.send("cycle",p.id+":"+item!!.getString("id")){}
    }.pointerInput(n){
        if(n>1){
            var drag=0f
            detectHorizontalDragGestures(onDragStart={drag=0f},onDragEnd={
                if(abs(drag)>18.dp.toPx())index=(index+if(drag>0)-1 else 1).mod(n)
            }){c,dx->c.consume();drag+=dx}
        }
    },verticalArrangement=Arrangement.Center,horizontalAlignment=Alignment.CenterHorizontally){
        Glyph(item?.optString("icon")?:"star",28.dp)
        Text(item?.optString("name")?:"PC에서 버튼 지정",fontSize=14.sp,maxLines=1,overflow=TextOverflow.Ellipsis)
        Row{repeat(n){Box(Modifier.padding(3.dp).size(6.dp).background(if(it==index)blue else ink.copy(.2f),CircleShape))}}
    }
}
@Composable fun BrightnessTile(link:Link,p:StudioPad){
    val window=(androidx.compose.ui.platform.LocalContext.current as? android.app.Activity)?.window
    Column(Modifier.fillMaxSize().glass(false,accent(p.tile.tone),true).padding(horizontal=12.dp),verticalArrangement=Arrangement.Center){
        Text("화면 밝기  "+if(link.brightness<0)"자동" else (link.brightness*100).toInt().toString()+"%",Modifier.clickable{
            link.brightness=-1f;window?.let{it.attributes=it.attributes.apply{screenBrightness=-1f}}
        },fontSize=13.sp)
        Slider(if(link.brightness<0).5f else link.brightness,{v->
            link.brightness=v;window?.let{it.attributes=it.attributes.apply{screenBrightness=v}}
        },valueRange=.08f..1f)
    }
}
private fun JSONObject.jobs():List<JSONObject>{
    val a=optJSONArray("tasks")?:return emptyList()
    return List(a.length()){a.getJSONObject(it)}
}
@Composable fun Completion(link:Link,frame:JSONObject?):Boolean{
    val ctx=androidx.compose.ui.platform.LocalContext.current
    var prior by remember{mutableStateOf(emptyMap<String,String>())}
    var pulse by remember{mutableStateOf(false)}
    LaunchedEffect(frame){
        pulse=false
        val next=frame?.jobs().orEmpty().associate{it.optString("key") to it.optString("state")}
        val done=frame?.jobs()?.firstOrNull{val k=it.optString("key");val v=it.optString("state");v in listOf("완료","승인 대기","오류","응답 지연")&&prior[k]!=null&&prior[k]!=v}
        prior=next
        if(done!=null&&link.online){
            val tone=alertTone(ctx,done.optString("agent"))
            val sound=runCatching{ToneGenerator(AudioManager.STREAM_NOTIFICATION,45)}.getOrNull()
            try{if(tone>=0)sound?.startTone(tone,220);repeat(2){pulse=true;delay(180);pulse=false;delay(160)}}
            finally{sound?.release();pulse=false}
        }
    }
    return pulse
}
@Composable fun AgentList(frame:JSONObject,p:StudioPad,link:Link){
    val jobs=frame.jobs()
    val now=System.currentTimeMillis()/1000
    Column(Modifier.fillMaxSize().verticalScroll(rememberScrollState())){
        val forecast=frame.optJSONArray("forecast")
        val active=jobs.filter{it.optString("state") in listOf("작업 중","승인 대기")}
        if(active.isNotEmpty())Text("진행 프로젝트 "+active.map{it.optString("project")}.distinct().size+"개   ·   작업 "+active.size+"건   ·   승인 대기 "+active.count{it.optString("state")=="승인 대기"}+"건",color=blue,fontWeight=FontWeight.Bold)
        repeat(forecast?.length()?:0){Text(forecast!!.getString(it),color=blue,fontSize=14.sp)}
        if(forecast?.length()==0)Text("사용량 변화가 충분하고 초기화 전에 소진될 때 예상 시간이 표시됩니다.",fontSize=13.sp,color=ink.copy(.6f))
        for(agent in listOf("Codex","Claude Code","OpenCode")){
            val rows=jobs.filter{it.optString("agent")==agent}
            val limit=maxOf(1,rows.count{it.optString("state") in listOf("작업 중","승인 대기")})
            var expanded by remember(agent){mutableStateOf(false)}
            Row(verticalAlignment=Alignment.CenterVertically){
                Text(agent,Modifier.weight(1f),fontSize=18.sp,fontWeight=FontWeight.Bold)
                if(rows.size>limit)TextButton({expanded=!expanded}){Text(if(expanded)"접기" else "최근 "+rows.size+"개")}
                TextButton({link.send("focusAgent",p.id+"|"+agent){}}){Text("PC 창 열기")}
            }
            if(rows.isEmpty())Text("로컬 작업 기록 없음",fontSize=13.sp)
            (if(expanded)rows else rows.take(limit)).forEach{j->
                val state=j.optString("state")
                val start=j.optLong("since")
                val end=if(state=="작업 중"||state=="승인 대기")now else j.optLong("at")
                val sec=(end-start).coerceAtLeast(0)
                val eta=frame.optJSONObject("history")?.optJSONObject("estimates")?.optLong(j.optString("key"))?:0L
                val tokens=j.optLong("tokens")
                Row(Modifier.fillMaxWidth().padding(vertical=6.dp),verticalAlignment=Alignment.CenterVertically){
                    Text(j.optString("project"),Modifier.weight(1f).clickable{link.send("focusAgent",p.id+"|"+agent+"|"+j.optString("project")){}},maxLines=1,overflow=TextOverflow.Ellipsis)
                    Text(java.text.SimpleDateFormat("MM/dd HH:mm",java.util.Locale.KOREA).format(java.util.Date(j.optLong("at")*1000)),Modifier.width(114.dp),fontSize=13.sp)
                    Text(state,Modifier.width(90.dp),color=when(state){"오류","승인 대기","응답 지연"->coral;"작업 중"->green;else->blue},fontSize=14.sp)
                    Text(if(start>0)"%d:%02d".format(sec/60,sec%60) else "—",Modifier.width(82.dp),fontSize=13.sp)
                    Text(if(tokens>0)j.optString("unit")+" %,d 토큰".format(tokens) else "토큰 정보 없음",Modifier.width(175.dp),fontSize=13.sp)
                }
                if(eta>now&&state=="작업 중")Text("완료 예상 "+java.text.SimpleDateFormat("MM/dd HH:mm",java.util.Locale.KOREA).format(java.util.Date(eta*1000))+" · 같은 프로젝트의 이전 작업 기준",fontSize=13.sp,color=blue)
                HorizontalDivider(color=ink.copy(.09f))
            }
        }
    }
}
