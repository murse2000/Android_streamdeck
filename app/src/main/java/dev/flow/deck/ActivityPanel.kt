package dev.flow.deck

import android.content.Context
import android.media.ToneGenerator
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*
import org.json.JSONObject
import java.time.LocalDate
import java.time.DayOfWeek
import java.time.format.DateTimeFormatter
import java.util.Date
import java.util.Locale

private val agents=listOf("Codex","Claude Code","OpenCode")
fun alertTone(ctx:Context,agent:String):Int{
    val n=ctx.getSharedPreferences("agentAlerts",Context.MODE_PRIVATE).getInt(agent,1)
    return listOf(-1,ToneGenerator.TONE_PROP_ACK,ToneGenerator.TONE_PROP_BEEP2,ToneGenerator.TONE_PROP_PROMPT).getOrElse(n){-1}
}
@Composable fun ActivityPanel(frame:JSONObject,p:StudioPad,link:Link){
    var tab by remember{mutableIntStateOf(0)}
    val journal=frame.optJSONObject("history")
    val ctx=LocalContext.current
    val prefs=remember{ctx.getSharedPreferences("agentAlerts",Context.MODE_PRIVATE)}
    val entries=journal?.optJSONArray("events")
    val counts=journal?.optJSONArray("counts")
    Column(Modifier.fillMaxSize()){
        Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(8.dp)){
            listOf("프로젝트","타임라인","완료 기록","토큰 그래프","잔여량 초기화","알림음","리포트").forEachIndexed{i,name->
                FilterChip(tab==i,{tab=i},{Text(name)})
            }
        }
        if(tab==0){AgentList(frame,p,link);return@Column}
        Column(Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(8.dp),verticalArrangement=Arrangement.spacedBy(9.dp)){
            when(tab){
                1,2->{
                    val rows=List(entries?.length()?:0){entries!!.getJSONObject(it)}.filter{tab==1||it.optString("state")=="완료"}
                    if(rows.isEmpty())Text("기록 대기 중")
                    rows.forEach{j->
                        val s=j.getString("state")
                        Row(Modifier.fillMaxWidth()){
                            Text(java.text.SimpleDateFormat("MM/dd HH:mm:ss",Locale.KOREA).format(Date(j.getLong("at")*1000)),Modifier.width(150.dp))
                            Text(j.getString("agent"),Modifier.width(140.dp),fontWeight=FontWeight.Bold)
                            Text(j.getString("project"),Modifier.weight(1f),maxLines=1)
                            if(s=="완료")Text("PC 창 열기",Modifier.width(108.dp).clickable{link.send("focusAgent",p.id+"|"+j.getString("agent")+"|"+j.getString("project")){}},color=blue)
                            Text(s,Modifier.width(108.dp),color=when(s){"승인 대기","응답 지연","오류"->coral;"완료"->green;else->blue})
                        }
                        HorizontalDivider(color=ink.copy(.1f))
                    }
                }
                3->{
                    var weekly by remember{mutableStateOf(false)}
                    var agent by remember{mutableStateOf("전체")}
                    Row(horizontalArrangement=Arrangement.spacedBy(6.dp)){
                        FilterChip(!weekly,{weekly=false},{Text("일별")})
                        FilterChip(weekly,{weekly=true},{Text("주별")})
                        (listOf("전체")+agents).forEach{a->FilterChip(agent==a,{agent=a},{Text(a)})}
                    }
                    fun bucket(day:LocalDate)=if(weekly)day.with(DayOfWeek.MONDAY) else day
                    val totals=mutableMapOf<LocalDate,Long>()
                    repeat(counts?.length()?:0){
                        val row=counts!!.getJSONObject(it)
                        if(agent=="전체"||row.getString("agent")==agent){
                            val d=bucket(LocalDate.parse(row.getString("day")))
                            totals[d]=(totals[d]?:0)+row.optLong("tokens")
                        }
                    }
                    val labels=List(7){bucket(LocalDate.now().minusDays((if(weekly)7L else 1L)*it))}
                    val peak=labels.maxOf{totals[it]?:0L}.coerceAtLeast(1L)
                    Text("연결 중 관측된 토큰 증가량 · 첫 관측 이전 수치는 제외",fontSize=13.sp,color=ink.copy(.7f))
                    labels.forEach{d->
                        val n=totals[d]?:0
                        Row(verticalAlignment=Alignment.CenterVertically){
                            Text(d.format(DateTimeFormatter.ofPattern("MM/dd")),Modifier.width(85.dp))
                            Box(Modifier.weight(1f).height(14.dp).background(ink.copy(.08f),RoundedCornerShape(8.dp))){
                                Box(Modifier.fillMaxHeight().fillMaxWidth(n.toFloat()/peak).background(blue,RoundedCornerShape(8.dp)))
                            }
                            Text("   %,d".format(n),Modifier.width(150.dp))
                        }
                    }
                }
                4->{
                    var now by remember{mutableLongStateOf(System.currentTimeMillis()/1000)}
                    LaunchedEffect(Unit){while(true){now=System.currentTimeMillis()/1000;kotlinx.coroutines.delay(1000)}}
                    if(link.usage.isEmpty())Text("사용량 데이터 대기 중")
                    link.usage.forEach{service->
                        Text(service.name,fontWeight=FontWeight.Bold)
                        service.quotas.forEach{q->
                            val left=((q.reset?:0)-now).coerceAtLeast(0)
                            Row{Text(q.period,Modifier.width(65.dp));Text(q.left?.let{"$it%"}?:"—",Modifier.width(78.dp))
                                Text(if(q.reset==null)"시간 정보 없음" else if(left==0L)"갱신 대기" else "%d일 %02d:%02d:%02d".format(left/86400,left/3600%24,left/60%60,left%60))}
                        }
                    }
                }
                6->{
                    var week by remember{mutableStateOf(false)}
                    val today=LocalDate.now()
                    val first=if(week)today.with(DayOfWeek.MONDAY) else today
                    val start=first.atStartOfDay(java.time.ZoneId.systemDefault()).toEpochSecond()
                    val rows=List(entries?.length()?:0){entries!!.getJSONObject(it)}.filter{it.optLong("at")>=start}
                    Row(horizontalArrangement=Arrangement.spacedBy(10.dp)){
                        FilterChip(!week,{week=false},{Text("오늘")})
                        FilterChip(week,{week=true},{Text("이번 주")})
                        Text("$first  ~  $today",Modifier.align(Alignment.CenterVertically),color=blue)
                    }
                    agents.forEach{a->
                        val tasks=rows.filter{it.optString("agent")==a}
                        val done=tasks.filter{it.optString("state")=="완료"}
                        val timed=done.filter{it.optLong("since") in 1..it.optLong("at")}
                        val secs=timed.sumOf{it.optLong("at")-maxOf(start,it.optLong("since"))}
                        val tokens=List(counts?.length()?:0){counts!!.getJSONObject(it)}.filter{it.optString("agent")==a&&it.optString("day")>=first.toString()}.sumOf{it.optLong("tokens")}
                        val errors=tasks.count{it.optString("state")=="오류"}
                        Row(Modifier.fillMaxWidth().clip(RoundedCornerShape(14.dp)).background(blue.copy(.06f)).padding(16.dp)){
                            Text(a,Modifier.weight(1f),fontWeight=FontWeight.Bold)
                            Text("완료 "+done.size+"건",Modifier.weight(1f),color=green)
                            Text("오류 "+errors+"건",Modifier.weight(1f),color=if(errors>0)coral else ink)
                            Text(if(timed.isEmpty())"시간 미확인" else "%d시간 %02d분 %02d초".format(secs/3600,secs/60%60,secs%60),Modifier.weight(1.6f))
                            Text("%,d 토큰".format(tokens),Modifier.weight(1.45f))
                        }
                    }
                    Text("최근 상태 300건 기준 · 완료 작업의 기록된 경과 시간 합계로 동시 작업은 각각 계산합니다.",fontSize=13.sp,color=ink.copy(.68f))
                    Text("토큰은 연결 후 관측한 증가량입니다. 시작 시각이 없는 작업은 시간 합계에서 제외합니다.",fontSize=13.sp,color=ink.copy(.68f))
                }
                5->{
                    Text("작업 완료 · 승인 대기 · 오류 · 15분 이상 응답 지연")
                    agents.forEach{a->
                        var tone by remember(a){mutableIntStateOf(prefs.getInt(a,1))}
                        Row(verticalAlignment=Alignment.CenterVertically,horizontalArrangement=Arrangement.spacedBy(8.dp)){
                            Text(a,Modifier.width(145.dp),fontWeight=FontWeight.Bold)
                            listOf("무음","확인음","두 번","알림").forEachIndexed{i,t->
                                FilterChip(tone==i,{tone=i;prefs.edit().putInt(a,i).apply()},{Text(t)})
                            }
                        }
                    }
                }
            }
        }
    }
}
