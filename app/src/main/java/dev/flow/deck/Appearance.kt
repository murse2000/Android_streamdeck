package dev.flow.deck

import android.content.Intent
import android.graphics.BitmapFactory
import android.net.Uri
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.*
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.draw.clip
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.semantics.*
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*
import androidx.compose.ui.window.*
import kotlinx.coroutines.*
import kotlin.math.roundToInt

val LocalStyle=compositionLocalOf { Options() }
private val tones=listOf(Color.Transparent,Color(0xff3284ff),Color(0xff00ad91),
    Color(0xff9762ff),Color(0xffff8b31),Color(0xffe6507c))
private val toneLabels=listOf("기본","블루","민트","보라","주황","로즈")

@Composable fun accent(index:Int):Color{
    val dark=LocalDark.current
    return if(index in 1..tones.lastIndex) lerp(glassTint,tones[index],if(dark) .36f else .25f) else glassTint
}

@Composable fun Accents(current:Int,pick:(Int)->Unit){
    Row(horizontalArrangement=Arrangement.spacedBy(5.dp),verticalAlignment=Alignment.CenterVertically){
        Text("버튼 색상",fontSize=14.sp)
        tones.forEachIndexed { i,c ->
            Box(Modifier.size(40.dp).semantics { contentDescription=toneLabels[i] }
                .clip(CircleShape).clickable{pick(i)}.padding(5.dp)
                .border(if(current==i) 2.dp else 1.dp,if(current==i) ink else ink.copy(.18f),CircleShape)
                .padding(4.dp).background(c,CircleShape),contentAlignment=Alignment.Center){
                if(i==0) Icon(Icons.Rounded.Block,null,Modifier.size(18.dp))
            }
        }
    }
}

@Composable fun Wallpaper(uri:String){
    if(uri.isEmpty()) return
    val context=LocalContext.current
    val resolver=context.contentResolver
    val picture by produceState<ImageBitmap?>(null,uri){
        value=null
        value=withContext(Dispatchers.IO){
            runCatching {
                val u=Uri.parse(uri)
                val opt=BitmapFactory.Options().apply { inJustDecodeBounds=true;inSampleSize=1 }
                resolver.openInputStream(u)?.use { BitmapFactory.decodeStream(it,null,opt) }
                require(opt.outWidth>0 && opt.outHeight>0)
                while(maxOf(opt.outWidth,opt.outHeight)/opt.inSampleSize>2048) opt.inSampleSize*=2
                opt.inJustDecodeBounds=false
                resolver.openInputStream(u)?.use { BitmapFactory.decodeStream(it,null,opt)?.asImageBitmap() }
            }.getOrNull()
        }
        if(value==null) android.widget.Toast.makeText(context,"배경 사진을 읽을 수 없어 기본 배경을 사용합니다.",android.widget.Toast.LENGTH_SHORT).show()
    }
    picture?.let {
        Image(it,null,Modifier.fillMaxSize(),contentScale=ContentScale.Crop)
        val shade=if(LocalDark.current) Color(0xff071126) else Color(0xfff9fbff)
        Box(Modifier.fillMaxSize().background(Brush.verticalGradient(listOf(
            shade.copy(.86f),shade.copy(.28f),shade.copy(.25f),shade.copy(.85f)))))
    }
}

@Composable private fun Adjust(label:String,value:Int,range:IntRange,unit:String,change:(Int)->Unit){
    Row(verticalAlignment=Alignment.CenterVertically){
        Text(label,Modifier.weight(1f),fontSize=14.sp)
        Text("$value$unit",fontWeight=FontWeight.SemiBold,color=MaterialTheme.colorScheme.primary)
    }
    Slider(value.toFloat(),{change(it.roundToInt())},Modifier.height(38.dp).semantics{contentDescription=label},
        valueRange=range.first.toFloat()..range.last.toFloat())
}

@Composable fun Appearance(p:Options,change:(Options)->Unit,close:()->Unit,save:()->Unit){
    val context=LocalContext.current
    val picker=rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()){ uri->
        if(uri!=null){
            runCatching {
                context.contentResolver.takePersistableUriPermission(uri,Intent.FLAG_GRANT_READ_URI_PERMISSION)
                change(p.copy(wallpaper=uri.toString()))
            }.onFailure { android.widget.Toast.makeText(context,"사진을 불러올 수 없습니다",android.widget.Toast.LENGTH_SHORT).show() }
        }
    }
    Dialog(onDismissRequest=close,properties=DialogProperties(usePlatformDefaultWidth=false,decorFitsSystemWindows=false)){
        // Keep the deck at normal brightness while previewing.
        val window=(androidx.compose.ui.platform.LocalView.current.parent as? DialogWindowProvider)?.window
        SideEffect {window?.setDimAmount(0f)}
        Box(Modifier.fillMaxSize()){
            Box(Modifier.fillMaxSize().clickable(interactionSource=remember{androidx.compose.foundation.interaction.MutableInteractionSource()},indication=null,onClick=close))
            Surface(Modifier.align(Alignment.CenterEnd).padding(12.dp).width(365.dp).fillMaxHeight(),
                shape=RoundedCornerShape(26.dp),shadowElevation=14.dp,color=MaterialTheme.colorScheme.surfaceContainerHigh){
                Column(Modifier.padding(horizontal=20.dp,vertical=12.dp)){
                    Row(verticalAlignment=Alignment.CenterVertically){
                        Text("화면 디자인",Modifier.weight(1f),fontSize=21.sp,fontWeight=FontWeight.Bold)
                        TextButton({change(Options(minutes=p.minutes,standby=p.standby))}){Text("초기화")}
                    }
                    Column(Modifier.weight(1f).verticalScroll(rememberScrollState())){
                        Choices(mapOf("light" to "밝게","dark" to "어둡게","auto" to "기기","time" to "시간대"),p.theme){
                            change(p.copy(theme=it))
                        }
                        if(p.theme=="time"){
                            Adjust("다크 모드 시작",p.night,0..23,"시"){change(p.copy(night=it))}
                            Adjust("라이트 모드 시작",p.day,0..23,"시"){change(p.copy(day=it))}
                            if(p.day==p.night) Text("시작 시간을 다르게 선택하세요.",color=coral)
                        }
                        Row(verticalAlignment=Alignment.CenterVertically){
                            FilledTonalButton({picker.launch(arrayOf("image/*"))}){
                                Icon(Icons.Rounded.Photo,null,Modifier.size(18.dp));Spacer(Modifier.width(6.dp));Text("배경 사진")
                            }
                            TextButton({change(p.copy(wallpaper=""))},enabled=p.wallpaper.isNotEmpty()){Text("기본 배경")}
                        }
                        Spacer(Modifier.height(10.dp))
                        Adjust("유리 투명도",p.transparency,0..65,"%"){change(p.copy(transparency=it))}
                        Adjust("버튼 모서리",p.radius,6..38," dp"){change(p.copy(radius=it))}
                        Adjust("아이콘 크기",p.iconScale,70..120,"%"){change(p.copy(iconScale=it))}
                        Adjust("글자 크기",p.fontScale,80..120,"%"){change(p.copy(fontScale=it))}
                        Text("버튼별 색상은 배치 편집에서 지정합니다.",fontSize=13.sp)
                    }
                    Row(Modifier.fillMaxWidth(),horizontalArrangement=Arrangement.End){
                        TextButton(close){Text("취소")}
                        Button(save,enabled=p.theme!="time"||p.day!=p.night){Text("적용")}
                    }
                }
            }
        }
    }
}
