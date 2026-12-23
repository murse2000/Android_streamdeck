package dev.flow.deck

import android.content.Intent
import android.os.Bundle
import android.view.WindowManager
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.activity.compose.BackHandler
import androidx.core.view.*
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.lazy.grid.*
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*
import org.json.JSONArray

class MainActivity:ComponentActivity(){
    private val pref by lazy { getSharedPreferences("deck",MODE_PRIVATE) }
    private var toast:Toast?=null
    private fun tell(s:String){toast?.cancel();toast=Toast.makeText(this,s,Toast.LENGTH_SHORT);toast?.show()}
    private val link=Link(::tell)
    private var endpoint by mutableStateOf(Endpoint())
    private fun applyEndpoint(e:Endpoint){
        pref.edit().putString("address",e.address).putString("token",e.token).putString("pin",e.pin).apply()
        endpoint=e
        link.start(e)
    }
    private fun bars(){
        WindowCompat.setDecorFitsSystemWindows(window,false)
        WindowCompat.getInsetsController(window,window.decorView).apply {
            systemBarsBehavior=WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            hide(WindowInsetsCompat.Type.systemBars())
        }
    }
    override fun onCreate(savedInstanceState:Bundle?){
        super.onCreate(savedInstanceState)
        bars()
        window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        fun read(k:String)=pref.getString(k,"").orEmpty()
        endpoint=Endpoint(read("address"),read("pin"),read("token"))
        parseQrPayload(intent?.dataString)?.let { e ->
            pref.edit().putString("address",e.address).putString("token",e.token).putString("pin",e.pin).apply()
            endpoint=e
        }
        setContent { MaterialTheme(colorScheme=lightColorScheme(primary=blue,onSurface=ink,surfaceContainerHigh=Color(0xfff5f8ff),secondaryContainer=Color(0xffd8eaff))){ Deck() } }
    }
    override fun onNewIntent(intent:Intent){ super.onNewIntent(intent); parseQrPayload(intent.dataString)?.let { applyEndpoint(it) } }
    override fun onWindowFocusChanged(hasFocus:Boolean){ super.onWindowFocusChanged(hasFocus);if(hasFocus) bars() }
    override fun onStart(){super.onStart();link.start(endpoint)}
    override fun onStop(){link.stop();super.onStop()}

    private fun action(kind:String,value:String) {
        if(endpoint.valid()){ link.send(kind,value);return }
        when(kind) {
            "mic"->link.muted=!link.muted
            "focus"->link.focus=!link.focus
            "volume"->link.volume=value.toInt()
            "transport"->when(value){
                "toggle"->link.playing=!link.playing
                "up"->link.volume=minOf(100,link.volume+5)
                "down"->link.volume=maxOf(0,link.volume-5)
                "mute"->link.volume=if(link.volume==0) 65 else 0
                else->tell("체험 · ${commands[value]}")
            }
            else->tell("체험 · $value")
        }
    }

    @Composable private fun Deck(){
        var profile by remember { mutableIntStateOf(pref.getInt("profile",0)) }
        var tiles by remember(profile){mutableStateOf(load(pref,profile))}
        var weatherSettings by remember {mutableStateOf(false)}
        var menu by remember {mutableStateOf(false)}
        var place by remember {mutableStateOf(Place(pref.getString("region",null)?:"연수구",
            pref.getString("lat",null)?.toDoubleOrNull()?:37.41,pref.getString("lon",null)?.toDoubleOrNull()?:126.68))}
        var settings by remember {mutableStateOf(false)}
        var scanning by remember {mutableStateOf(false)}
        var edit by remember {mutableStateOf(false)}
        var selected by remember {mutableIntStateOf(-1)}
        var move by remember {mutableIntStateOf(-1)}
        var seconds by remember {mutableIntStateOf(pref.getInt("seconds",5))}
        LaunchedEffect(link.online,profile,tiles){link.publish(profile,tiles)}
        val demo=remember {sample()}
        val haptic=LocalHapticFeedback.current
        val grid=rememberLazyGridState()
        LaunchedEffect(profile){grid.scrollToItem(0)}
        fun save(list:List<Tile>){
            tiles=list
            pref.edit().putString("tiles$profile",JSONArray(list.map{it.json()}).toString()).apply()
        }
        BackHandler(edit){move=-1;edit=false}
        BoxWithConstraints(Modifier.fillMaxSize()){
            Backdrop()
            val h=maxHeight
            val gap=h*.021f
            Column(Modifier.fillMaxSize().padding(horizontal=maxWidth*.03f)){
                Box(Modifier.fillMaxWidth().height(h*.143f)){
                    Row(Modifier.align(Alignment.CenterStart).padding(vertical=6.dp),verticalAlignment=Alignment.CenterVertically){
                        IconButton({edit=!edit;move=-1}){Icon(if(edit) Icons.Rounded.Done else Icons.Rounded.GridView,if(edit)"편집 완료" else "배치 편집",Modifier.size(28.dp),tint=blue)}
                        LocalInfo(place){weatherSettings=true}

                    }
                    if(edit) Row(Modifier.align(Alignment.Center),verticalAlignment=Alignment.CenterVertically){
                        if(move>=0) Text("교환할 버튼을 선택하세요") else {
                            Box {
                                IconButton({menu=true}){ Icon(Icons.Rounded.MoreHoriz,"편집 메뉴") }
                                DropdownMenu(expanded=menu,onDismissRequest={menu=false}){
                                    DropdownMenuItem(text={Text("새 버튼 만들기")},enabled=tiles.size<60,onClick={menu=false;selected=tiles.size})
                                    DropdownMenuItem(text={Text("편집 완료")},onClick={menu=false;edit=false})
                                }
                            }
                            Text("버튼을 눌러 수정하거나 이동하세요",fontSize=14.sp)
                        }
                    } else Row(Modifier.align(Alignment.Center).glass().padding(4.dp)){
                        profiles.forEachIndexed { i,n ->
                            Box(Modifier.width(94.dp).height(36.dp).background(if(profile==i) Color.White else Color.Transparent,CircleShape)
                                .clickable { profile=i;pref.edit().putInt("profile",i).apply() },contentAlignment=Alignment.Center){
                                Text(n,fontSize=17.sp,fontWeight=if(i==profile) FontWeight.Bold else FontWeight.Normal)
                            }
                        }
                    }
                    Row(Modifier.align(Alignment.CenterEnd).clickable{settings=true},verticalAlignment=Alignment.CenterVertically){
                        Box(Modifier.size(9.dp).background(if(link.online) green else Color(0xffffa127),CircleShape))
                        Text(link.status,Modifier.padding(horizontal=9.dp),fontSize=16.sp,fontWeight=FontWeight.Medium)
                        Icon(if(endpoint.address.startsWith("127.0.0.1")) Icons.Rounded.Usb else Icons.Rounded.Wifi,null)
                        Spacer(Modifier.width(14.dp))
                        Box(Modifier.size(44.dp).glass(),contentAlignment=Alignment.Center){Icon(Icons.Rounded.Tune,"연결 설정")}
                    }
                }
                val area=h*.737f
                val cell=(area-gap*4)/3
                LazyVerticalGrid(GridCells.Fixed(6),state=grid,modifier=Modifier.height(area).fillMaxWidth(),
                    contentPadding=PaddingValues(vertical=gap),verticalArrangement=Arrangement.spacedBy(gap),
                    horizontalArrangement=Arrangement.spacedBy(gap)){
                    items(tiles.size,span={ GridItemSpan(tiles[it].span) }) { i ->
                        val t=tiles[i]
                        val color=when {
                            t.kind=="mic" && link.muted->Color(0xffffeff3)
                            t.kind=="focus" && link.focus->Color(0xffd5c8ff)
                            else->Color.White
                        }
                        val widget=t.kind in listOf("volume","media")
                        val input=if(widget && !edit) Modifier else Modifier.clickable {
                            haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
                            when {
                                move>=0->{save(tiles.toMutableList().apply { this[i]=this[move];this[move]=t });move=-1}
                                edit->selected=i
                                else->action(t.kind,t.value)
                            }
                        }
                        Box(Modifier.height(cell).glass(move==i,color).then(input)){
                            Controls(t,link,edit,::action)
                            if(edit) Icon(Icons.Rounded.Edit,null,Modifier.align(Alignment.TopEnd).padding(10.dp).size(16.dp),tint=blue)
                        }
                    }
                }
                Usage(if(endpoint.valid()) link.usage else demo,seconds)
            }
        }
        if(edit && selected>=0) Editor(tiles.getOrNull(selected),{selected=-1},{move=selected;selected=-1}){ t ->
            val result=tiles.toMutableList()
            when {
                t==null->result.removeAt(selected)
                selected==tiles.size->result.add(t)
                else->result[selected]=t
            }
            save(result);selected=-1
        }
        if(weatherSettings) PlaceDialog(place,{weatherSettings=false}){
            place=it
            pref.edit().putString("region",it.name).putString("lat",it.lat.toString()).putString("lon",it.lon.toString()).apply()
            weatherSettings=false
        }
        link.offer?.takeIf { !edit && !settings && !weatherSettings }?.let { proposed ->
            fun decline(){ link.offer=null; link.publish(profile,tiles) }
            AlertDialog(onDismissRequest={decline()},title={Text("PC 배치 적용")},
                text={Text("${profiles[proposed.profile]} 프로필을 PC에서 보낸 버튼 ${proposed.tiles.size}개로 교체할까요?")},
                confirmButton={Button({
                    pref.edit().putString("tiles${proposed.profile}",JSONArray(proposed.tiles.map{it.json()}).toString())
                        .putInt("profile",proposed.profile).apply()
                    if(profile==proposed.profile) tiles=proposed.tiles else profile=proposed.profile
                    link.offer=null
                    link.publish(proposed.profile,proposed.tiles)
                }){Text("적용")}},dismissButton={TextButton({decline()}){Text("취소")}})
        }
        if(settings) Settings(endpoint,seconds,{settings=false},{save(defaults(profile));move=-1;settings=false},{ settings=false; scanning=true },{
            pref.edit().remove("address").remove("token").remove("pin").apply()
            endpoint=Endpoint()
            link.start(Endpoint())
            settings=false
        }){ s ->
            seconds=s
            pref.edit().putInt("seconds",s).apply()
            settings=false
        }
        if(scanning) QrScannerScreen({scanning=false}){ raw ->
            scanning=false
            val parsed=parseQrPayload(raw)
            if(parsed==null) tell("Flow Deck 연결 QR이 아닙니다")
            else { tell("연결 정보를 불러왔습니다"); applyEndpoint(parsed) }
        }
    }
}
