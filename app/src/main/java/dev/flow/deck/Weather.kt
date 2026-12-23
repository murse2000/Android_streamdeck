package dev.flow.deck

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*
import java.time.LocalDate
import java.time.LocalTime
import java.time.format.DateTimeFormatter
import java.util.Locale
import java.util.concurrent.TimeUnit
import kotlinx.coroutines.*
import okhttp3.*
import org.json.JSONObject
import kotlin.math.roundToInt

data class Place(val name:String="연수구",val lat:Double=37.41,val lon:Double=126.68)
private val weatherClient=OkHttpClient.Builder().callTimeout(12,TimeUnit.SECONDS).build()
private suspend fun requestWeather(url:String)=withContext(Dispatchers.IO) {
    weatherClient.newCall(Request.Builder().url(url).build()).execute().use {
        check(it.isSuccessful)
        JSONObject(it.body!!.string())
    }
}
private data class Reading(val temperature:Int,val code:Int,val day:Boolean)
private val dateFormat=DateTimeFormatter.ofPattern("M월 d일 (E)",Locale.KOREAN)
private val timeFormat=DateTimeFormatter.ofPattern("HH:mm")

@Composable fun LocalInfo(place:Place,open:()->Unit){
    var today by remember {mutableStateOf(LocalDate.now())}
    var time by remember {mutableStateOf(LocalTime.now())}
    var reading by remember(place){mutableStateOf<Reading?>(null)}
    var failed by remember(place){mutableStateOf(false)}
    LaunchedEffect(Unit){while(true){today=LocalDate.now();time=LocalTime.now();delay(1000)}}
    LaunchedEffect(place){
        while(isActive){
            try {
                val v=requestWeather("https://api.open-meteo.com/v1/forecast?latitude=${place.lat}&longitude=${place.lon}&current=temperature_2m,weather_code,is_day").getJSONObject("current")
                reading=Reading(v.getDouble("temperature_2m").roundToInt(),v.getInt("weather_code"),v.getInt("is_day")==1)
                failed=false
            }catch(e:CancellationException){throw e}
            catch(e:Exception){failed=true;reading=null}
            delay(if(failed) 120000L else 900000L)
        }
    }
    Column(Modifier.clickable(onClick=open).padding(horizontal=8.dp),verticalArrangement=Arrangement.Center){
        Row(verticalAlignment=Alignment.CenterVertically,horizontalArrangement=Arrangement.spacedBy(8.dp)){
            Text(today.format(dateFormat),fontSize=18.sp,fontWeight=FontWeight.Bold)
            Text(time.format(timeFormat),fontSize=17.sp,fontWeight=FontWeight.SemiBold,color=blue)
        }
        Row(verticalAlignment=Alignment.CenterVertically,horizontalArrangement=Arrangement.spacedBy(5.dp)){
            Text(place.name,fontSize=14.sp,color=ink)
            val w=reading
            if(w==null) Text(if(failed)"날씨 확인 불가" else "조회 중",fontSize=14.sp)
            else {
                val (icon,desc)=when(w.code){
                    0,1->(if(w.day) Icons.Rounded.WbSunny else Icons.Rounded.DarkMode) to "맑음"
                    2->Icons.Rounded.Cloud to "구름 조금"
                    3->Icons.Rounded.Cloud to "흐림"
                    45,48->Icons.Rounded.Waves to "안개"
                    in 51..67,in 80..82->Icons.Rounded.Umbrella to "비"
                    in 71..77,85,86->Icons.Rounded.AcUnit to "눈"
                    95,96,99->Icons.Rounded.Thunderstorm to "뇌우"
                    else->Icons.Rounded.Cloud to "기타"
                }
                Icon(icon,null,Modifier.size(18.dp),tint=if(w.day&&w.code<=1) Color(0xffe79600) else blue)
                Text("$desc  ${w.temperature}°C",fontSize=14.sp,fontWeight=FontWeight.Medium)
            }
        }
    }
}

@Composable fun PlaceDialog(old:Place,close:()->Unit,apply:(Place)->Unit){
    var name by remember {mutableStateOf(old.name)}
    var lat by remember {mutableStateOf(old.lat.toString())}
    var lon by remember {mutableStateOf(old.lon.toString())}
    var query by remember {mutableStateOf("")}
    var results by remember {mutableStateOf(emptyList<Place>())}
    var message by remember {mutableStateOf("")}
    val scope=rememberCoroutineScope()
    val y=lat.toDoubleOrNull()
    val x=lon.toDoubleOrNull()
    var forecast by remember{mutableStateOf<List<String>>(emptyList())}
    LaunchedEffect(old){
        try{
            val d=requestWeather("https://api.open-meteo.com/v1/forecast?latitude=${old.lat}&longitude=${old.lon}&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=7").getJSONObject("daily")
            forecast=List(7){i->
                val date=LocalDate.parse(d.getJSONArray("time").getString(i)).format(DateTimeFormatter.ofPattern("M/d (E)",Locale.KOREAN))
                val code=d.getJSONArray("weather_code").getInt(i)
                val desc=when(code){0,1->"맑음";2,3->"구름";45,48->"안개";in 71..77,85,86->"눈";in 95..99->"뇌우";else->"비"}
                date+"    "+desc+"    "+d.getJSONArray("temperature_2m_min").getDouble(i).roundToInt()+"° / "+d.getJSONArray("temperature_2m_max").getDouble(i).roundToInt()+"°"
            }
        }catch(e:CancellationException){throw e}catch(_:Exception){forecast=listOf("주간 예보를 가져오지 못했습니다.")}
    }
    AlertDialog(onDismissRequest=close,title={Text(old.name+" · 주간 예보")},text={
        Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(6.dp)){
            if(forecast.isEmpty())Text("예보 조회 중") else forecast.forEach{Text(it,fontSize=14.sp)}
            HorizontalDivider()
            Text("지역 설정",fontWeight=FontWeight.Bold)
            Text("기본 지역은 인천 연수구입니다. 날씨는 Open-Meteo에서 15분마다 갱신합니다.",fontSize=14.sp)
            Row(verticalAlignment=Alignment.CenterVertically){
                OutlinedTextField(query,{query=it},Modifier.weight(1f),label={Text("국내 도시 검색")},singleLine=true)
                TextButton(enabled=query.isNotBlank()&&message!="검색 중",onClick={
                    message="검색 중";results=emptyList()
                    val term=android.net.Uri.encode(query.trim())
                    scope.launch {
                        try{
                            val list=requestWeather("https://geocoding-api.open-meteo.com/v1/search?name=$term&count=5&countryCode=KR&language=ko").optJSONArray("results")
                            results=List(list?.length()?:0){i->list!!.getJSONObject(i).run{
                                Place(getString("name").take(8),getDouble("latitude"),getDouble("longitude"))
                            }}
                            message=if(results.isEmpty()) "다른 도시명으로 검색하거나 좌표를 입력하세요." else ""
                        }catch(e:CancellationException){throw e}
                        catch(e:Exception){message="검색할 수 없습니다. 연결을 확인하세요."}
                    }
                }){Text("검색")}
            }
            if(message.isNotEmpty()) Text(message,fontSize=14.sp)
            fun choose(p:Place){name=p.name;lat=p.lat.toString();lon=p.lon.toString();results=emptyList();message=""}
            results.forEach {p->TextButton({choose(p)}){Text("${p.name}  ${p.lat}, ${p.lon}")}}
            OutlinedTextField(name,{name=it.take(8)},label={Text("지역 표시 이름")},singleLine=true)
            Row(horizontalArrangement=Arrangement.spacedBy(8.dp)){
                OutlinedTextField(lat,{lat=it},Modifier.weight(1f),label={Text("위도")},singleLine=true)
                OutlinedTextField(lon,{lon=it},Modifier.weight(1f),label={Text("경도")},singleLine=true)
            }
            TextButton({choose(Place())}){Text("인천 연수구로 복원")}
        }
    },confirmButton={Button({apply(Place(name.trim(),y!!,x!!))},enabled=name.isNotBlank()&&y!=null&&x!=null&&y in -90.0..90.0&&x in -180.0..180.0){Text("저장")}},
    dismissButton={TextButton(close){Text("취소")}})
}
