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
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*
import org.json.JSONArray
import android.os.SystemClock
import androidx.compose.runtime.CompositionLocalProvider
import androidx.lifecycle.lifecycleScope
import androidx.lifecycle.repeatOnLifecycle
import androidx.lifecycle.Lifecycle
import kotlinx.coroutines.*
import java.time.LocalTime
import java.time.format.DateTimeFormatter

class MainActivity:ComponentActivity(){
    private val pref by lazy { getSharedPreferences("deck",MODE_PRIVATE) }
    private var toast:Toast?=null
    private fun tell(s:String){toast?.cancel();toast=Toast.makeText(this,s,Toast.LENGTH_SHORT);toast?.show()}
    private val link=Link(::tell)
    private var endpoint by mutableStateOf(Endpoint())
    private var proposal by mutableStateOf<Endpoint?>(null)
    private var options by mutableStateOf(Options())
    private var preview by mutableStateOf<Options?>(null)
    private var active by mutableStateOf(false)
    private var lastInput=0L
    private var dim=false
    private val updates by lazy { Updates(packageManager.getPackageInfo(packageName,0).versionName!!,pref) }

    private fun finishPreview(){
        preview=null
        // The wallpaper is the only persistent document permission used by Flow Deck.
        contentResolver.persistedUriPermissions.filter { it.uri.toString()!=options.wallpaper }.forEach {
            runCatching { contentResolver.releasePersistableUriPermission(it.uri,Intent.FLAG_GRANT_READ_URI_PERMISSION) }
        }
    }
    private fun brightness(reduce:Boolean){
        if(dim==reduce) return
        dim=reduce
        window.attributes=window.attributes.apply {screenBrightness=if(reduce) .06f else if(active)link.brightness else -1f}
    }
    override fun onUserInteraction(){
        super.onUserInteraction()
        lastInput=SystemClock.elapsedRealtime()
        brightness(false)
    }
    private fun receive(intent:Intent?){
        if(intent?.data==null) return
        val candidate=parseQrPayload(intent.dataString)
        intent.data=null
        if(candidate==null) tell("유효한 연결 정보가 아닙니다")
        else proposal=candidate
    }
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
        options=Options.read(pref)
        if(savedInstanceState==null) receive(intent)
        lifecycleScope.launch {
            repeatOnLifecycle(Lifecycle.State.RESUMED){
                launch { while(isActive){updates.check();delay(3600000)} }
                while(isActive){
                    val minutes=options.minutes
                    brightness((minutes>0 && SystemClock.elapsedRealtime()-lastInput>=minutes*60000L) || (options.standby && endpoint.valid() && (!link.online || link.state.optBoolean("locked")) && SystemClock.elapsedRealtime()-lastInput>15000L))
                    delay(1000)
                }
            }
        }
        setContent {
            val style=preview?:link.board?.style?.glass?.takeIf{it>=0}?.let{options.copy(transparency=it)}?:options
            var hour by remember { mutableIntStateOf(LocalTime.now().hour) }
            LaunchedEffect(active){while(active){hour=LocalTime.now().hour;delay(15000)}}
            val dark=style.dark(isSystemInDarkTheme(),hour)
            CompositionLocalProvider(LocalDark provides dark,LocalStyle provides style){
                val colors=if(dark) darkColorScheme(primary=Color(0xff90c5ff),onSurface=ink,
                    surfaceContainerHigh=Color(0xff1e2b41),secondaryContainer=Color(0xff304d72))
                else lightColorScheme(primary=blue,onSurface=ink,surfaceContainerHigh=Color(0xfff5f8ff),secondaryContainer=Color(0xffd8eaff))
                MaterialTheme(colorScheme=colors){
                    CompositionLocalProvider(LocalContentColor provides ink){ Deck() }
                }
            }
        }
    }
    override fun onNewIntent(intent:Intent){super.onNewIntent(intent);receive(intent)}
    override fun onResume(){super.onResume();active=true;onUserInteraction()}
    override fun onPause(){active=false;brightness(false);super.onPause()}
    override fun onWindowFocusChanged(hasFocus:Boolean){ super.onWindowFocusChanged(hasFocus);if(hasFocus) bars() }
    override fun onStart(){super.onStart();link.start(endpoint)}
    override fun onStop(){link.stop();super.onStop()}

    private fun action(kind:String,value:String,result:(Boolean)->Unit) {
        if(!active || proposal!=null){result(false);return}
        if(endpoint.valid()){ link.send(kind,value,result);return }
        result(true)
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
        var edit by remember(link.board!=null) {mutableStateOf(false)}
        var selected by remember {mutableIntStateOf(-1)}
        var move by remember {mutableIntStateOf(-1)}
        var seconds by remember {mutableIntStateOf(pref.getInt("seconds",5))}
        LaunchedEffect(link.online,profile,tiles){link.publish(profile,tiles)}
        val demo=remember {sample()}
        var waiting by remember {mutableStateOf(false)}
        var dismissed by remember {mutableStateOf(false)}
        LaunchedEffect(link.online,endpoint,options.standby){
            dismissed=false
            waiting=false
            if(!link.online && endpoint.valid() && options.standby){
                delay(5000)
                waiting=true
            }
        }
        val locked=link.online && link.state.optBoolean("locked")
        LaunchedEffect(locked){dismissed=false;if(!locked)onUserInteraction()}
        DashboardAlerts(link)
        val standby=preview==null && ((waiting && !link.online)||locked) && !dismissed && !edit && !settings && !scanning &&
            !weatherSettings && proposal==null && endpoint.valid() && options.standby
        LaunchedEffect(link.online){if(link.online) onUserInteraction()}
        if(link.online&&link.board!=null&&link.state.optBoolean("preview")&&!settings&&!scanning&&!weatherSettings&&proposal==null&&preview==null&&active)
            DeckPreview(window,link)
        val grid=rememberLazyGridState()
        LaunchedEffect(profile){grid.scrollToItem(0)}
        fun save(list:List<Tile>){
            tiles=list
            pref.edit().putString("tiles$profile",JSONArray(list.map{it.localJson()}).toString()).apply()
        }
        BackHandler(edit){move=-1;edit=false}
        BoxWithConstraints(Modifier.fillMaxSize()){
            Backdrop()
            val wall=link.board?.wall.orEmpty()
            CanvasBackground(if(preview==null)link.board?.style else null,if(preview==null)wall else "")
            val h=maxHeight
            val gap=h*.021f
            Column(Modifier.fillMaxSize().padding(horizontal=maxWidth*.03f)){
                Box(Modifier.fillMaxWidth().height(h*.143f)){
                    Row(Modifier.align(Alignment.CenterStart).padding(vertical=6.dp),verticalAlignment=Alignment.CenterVertically){
                        IconButton({edit=!edit;move=-1}){Icon(if(edit) Icons.Rounded.Done else Icons.Rounded.GridView,if(edit)"편집 완료" else "배치 편집",Modifier.size(28.dp),tint=blue)}
                        LocalInfo(place){weatherSettings=true}

                    }
                    if(link.board!=null) StudioNav(link,edit,Modifier.align(Alignment.Center))
                    else if(edit) Row(Modifier.align(Alignment.Center),verticalAlignment=Alignment.CenterVertically){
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
                            Box(Modifier.width(94.dp).height(36.dp).background(if(profile==i) (if(LocalDark.current) Color(0xff405779) else Color.White) else Color.Transparent,CircleShape)
                                .clickable { profile=i;pref.edit().putInt("profile",i).apply() },contentAlignment=Alignment.Center){
                                Text(n,fontSize=17.sp,fontWeight=if(i==profile) FontWeight.Bold else FontWeight.Normal)
                            }
                        }
                    }
                    Row(Modifier.align(Alignment.CenterEnd),verticalAlignment=Alignment.CenterVertically){
                        IconButton({preview=options},Modifier.size(44.dp).glass()){
                            Icon(Icons.Rounded.Palette,"화면 디자인")
                        }
                        Spacer(Modifier.width(12.dp))
                        Row(Modifier.clickable{settings=true},verticalAlignment=Alignment.CenterVertically){
                        Box(Modifier.size(9.dp).background(if(link.online) green else Color(0xffffa127),CircleShape))
                        Text(link.status,Modifier.padding(horizontal=9.dp),fontSize=16.sp,fontWeight=FontWeight.Medium)
                        Icon(if(endpoint.address.startsWith("127.0.0.1")) Icons.Rounded.Usb else Icons.Rounded.Wifi,null)
                        Spacer(Modifier.width(14.dp))
                        Box(Modifier.size(44.dp).glass(),contentAlignment=Alignment.Center){
                            Icon(Icons.Rounded.Tune,"연결 설정")
                            if(updates.available!=null) Box(Modifier.align(Alignment.TopEnd).padding(5.dp).size(9.dp).background(blue,CircleShape))
                        }
                    }
                }
                }
                val area=h*.737f
                val cell=(area-gap*4)/3
                if(link.board!=null) StudioBoard(link,edit,active && proposal==null && !standby && !locked && !settings && !scanning && !weatherSettings && preview==null,Modifier.fillMaxWidth().height(area),gap)
                else LazyVerticalGrid(GridCells.Fixed(6),state=grid,modifier=Modifier.height(area).fillMaxWidth(),
                    contentPadding=PaddingValues(vertical=gap),verticalArrangement=Arrangement.spacedBy(gap),
                    horizontalArrangement=Arrangement.spacedBy(gap)){
                    items(tiles.size,span={ GridItemSpan(tiles[it].span) }) { i ->
                        val t=tiles[i]
                        key(profile,i,t,edit,endpoint){
                            Box(Modifier.height(cell)){
                                DeckButton(t,link,edit,move==i,active && !standby && proposal==null && (link.online || !endpoint.valid()),{
                                    if(move>=0){
                                        save(tiles.toMutableList().apply { this[i]=this[move];this[move]=t })
                                        move=-1
                                    } else selected=i
                                },::action)
                            }
                        }
                    }
                }
                Usage(if(endpoint.valid()) link.usage else demo,seconds,link.state.optInt("quotaLimit",10))
            }
        }
        if(standby) Standby(if(locked)"잠금" else link.status,{dismissed=true},{settings=true},{link.start(endpoint)})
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
        link.offer?.takeIf { !edit && !settings && !weatherSettings && !scanning && proposal==null && preview==null }?.let { proposed ->
            fun decline(){ link.offer=null; link.publish(profile,tiles) }
            AlertDialog(onDismissRequest={decline()},title={Text("PC 배치 적용")},
                text={Text("${profiles[proposed.profile]} 프로필을 PC에서 보낸 버튼 ${proposed.tiles.size}개로 교체할까요?")},
                confirmButton={Button({
                    val accepted=preserveRepeat(load(pref,proposed.profile),proposed.tiles)
                    pref.edit().putString("tiles${proposed.profile}",JSONArray(accepted.map{it.localJson()}).toString())
                        .putInt("profile",proposed.profile).apply()
                    if(profile==proposed.profile) tiles=accepted else profile=proposed.profile
                    link.offer=null
                    link.publish(proposed.profile,proposed.tiles)
                }){Text("적용")}},dismissButton={TextButton({decline()}){Text("취소")}})
        }
        if(settings) Settings(endpoint,seconds,options,updates,{settings=false},{save(defaults(profile));move=-1;settings=false},{ settings=false; scanning=true },{
            pref.edit().remove("address").remove("token").remove("pin").apply()
            endpoint=Endpoint()
            link.start(Endpoint())
            settings=false
        }){ s,newOptions ->
            options=newOptions
            options.save(pref)
            onUserInteraction()
            seconds=s
            pref.edit().putInt("seconds",s).apply()
            settings=false
        }
        if(scanning) QrScannerScreen({scanning=false}){ raw ->
            scanning=false
            val parsed=parseQrPayload(raw)
            if(parsed==null) tell("Flow Deck 연결 QR이 아닙니다")
            else proposal=parsed
        }

        preview?.let { draft ->
            Appearance(draft,{preview=it},::finishPreview){
                options=draft
                draft.save(pref)
                finishPreview()
                onUserInteraction()
            }
        }
        proposal?.let { pc ->
            AlertDialog(onDismissRequest={proposal=null},title={Text("PC 연결 승인")},
                text={Column(verticalArrangement=Arrangement.spacedBy(10.dp)){
                    if(endpoint.valid()) Text("기존 PC  ${endpoint.address}")
                    Text("연결할 PC  ${pc.address}",fontWeight=FontWeight.Bold)
                    Text("PC에 표시된 인증서 지문과 일치하는지 확인하세요.")
                    Text(pc.pin.chunked(16).joinToString("\n"),fontFamily=androidx.compose.ui.text.font.FontFamily.Monospace)
                }},
                confirmButton={Button({proposal=null;settings=false;scanning=false;applyEndpoint(pc)}){Text("연결 승인")}},
                dismissButton={TextButton({proposal=null}){Text("취소")}})
        }
    }
}

@Composable private fun Standby(status:String,wake:()->Unit,settings:()->Unit,retry:()->Unit){
    var time by remember {mutableStateOf("")}
    LaunchedEffect(Unit){
        val fmt=DateTimeFormatter.ofPattern("HH:mm")
        while(true){time=LocalTime.now().format(fmt);delay(1000)}
    }
    Box(Modifier.fillMaxSize().background(Color(0xff080f20)).clickable{wake()},contentAlignment=Alignment.Center){
        Column(horizontalAlignment=Alignment.CenterHorizontally,verticalArrangement=Arrangement.spacedBy(12.dp)){
            FlipClock(time)
            Text(if(status=="잠금")"PC 잠금" else "PC 연결 대기 중 · $status",color=Color(0xffb4cbed))
            Row(horizontalArrangement=Arrangement.spacedBy(12.dp)){
                Button(retry){ Text("다시 연결") }
                TextButton(settings){ Text("연결 설정",color=Color.White) }
            }
            Text("화면을 누르면 데스크로 돌아갑니다",fontSize=14.sp,color=Color(0xff9badc6))
        }
    }
}
