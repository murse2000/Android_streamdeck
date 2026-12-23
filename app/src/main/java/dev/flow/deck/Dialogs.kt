package dev.flow.deck

import androidx.compose.foundation.*
import androidx.compose.foundation.layout.*
import androidx.compose.material3.*
import androidx.compose.runtime.*
import androidx.compose.ui.Modifier
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp

@Composable private fun Choices(items:Map<String,String>,current:String,pick:(String)->Unit){
    Row(Modifier.horizontalScroll(rememberScrollState()),horizontalArrangement=Arrangement.spacedBy(6.dp)){
        items.forEach { (id,n)->FilterChip(id==current,{pick(id)},{Text(n)}) }
    }
}
@Composable fun Editor(old:Tile?,close:()->Unit,move:()->Unit,save:(Tile?)->Unit){
    var t by remember {mutableStateOf(old?:Tile("","key","key"))}
    var deleting by remember {mutableStateOf(false)}
    val min=if(t.kind in listOf("media","volume")) 2 else 1
    val valid=t.name.isNotBlank() && when(t.kind){
        "key"->t.value.matches(Regex("[a-zA-Z0-9]+([+][a-zA-Z0-9]+)*"))
        "launch"->t.value.matches(Regex("[a-zA-Z0-9_.-]+"))
        else->true
    }
    AlertDialog(onDismissRequest=close,title={Text(if(old==null)"버튼 추가" else "버튼 편집")},
        text={ Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(6.dp)){
            OutlinedTextField(t.name,{t=t.copy(name=it.take(16))},singleLine=true,label={Text("이름")})
            Choices(kinds,t.kind){ k ->
                val w=if(k in listOf("media","volume")) 2 else 1
                t=t.copy(kind=k,value=if(k=="transport") "toggle" else "",span=maxOf(w,t.span),icon=if(k in icons) k else "star")
            }
            when(t.kind){
                "key","launch"->OutlinedTextField(t.value,{t=t.copy(value=it.trim().take(64))},singleLine=true,
                    label={Text(if(t.kind=="key")"단축키 예시  Ctrl+Shift+S" else "PC에 등록된 ID 예시  chrome")})
                "transport"->Choices(commands,t.value){t=t.copy(value=it)}
            }
            if(t.image.isNotEmpty()) Text("PC에서 보낸 이미지 아이콘을 사용 중입니다. 기본 아이콘을 고르면 이미지가 해제됩니다.",fontSize=13.sp)
            if(t.kind !in listOf("media","volume")) Row(Modifier.horizontalScroll(rememberScrollState())){
                icons.keys.forEach { k-> IconToggleButton(k==t.icon && t.image.isEmpty(),{t=t.copy(icon=k,image="")},Modifier.border(if(k==t.icon && t.image.isEmpty())2.dp else 0.dp,if(k==t.icon && t.image.isEmpty()) blue else androidx.compose.ui.graphics.Color.Transparent)){
                    Glyph(k,26.dp)
                } }
            }
            Text("너비")
            Choices((min..6).associate{it.toString() to "${it}칸"},t.span.toString()){t=t.copy(span=it.toInt())}
            if(old!=null) Row {
                TextButton(move){Text("위치 교환")}
                TextButton({if(deleting) save(null) else deleting=true}){Text(if(deleting)"삭제 확인" else "삭제",color=coral)}
            }
        }},confirmButton={Button({save(t)},enabled=valid){Text("저장")}},dismissButton={TextButton(close){Text("취소")}})
}

@Composable fun Settings(old:Endpoint,seconds:Int,close:()->Unit,reset:()->Unit,onScanQr:()->Unit,onClear:()->Unit,save:(Int)->Unit){
    var s by remember {mutableIntStateOf(seconds)}
    var confirm by remember {mutableStateOf(false)}
    AlertDialog(onDismissRequest=close,title={Text("연결 및 화면 설정")},text={
        Column(Modifier.verticalScroll(rememberScrollState()),verticalArrangement=Arrangement.spacedBy(8.dp)){
            Button({onScanQr()},Modifier.fillMaxWidth()){Text("PC QR 코드 촬영")}
            Text("PC Flow Deck 연결 설정 화면의 QR을 찍으면 주소·인증서 지문·토큰이 자동으로 저장되고 바로 연결됩니다.")
            Text(if(old.valid()) "현재 연결: ${old.address}" else "현재 연결 없음 · 체험 모드",fontWeight=FontWeight.Medium)
            Text("USB 디버깅 연결은 PC에서 먼저 adb reverse를 적용한 뒤 표시되는 127.0.0.1:8765 QR을 촬영하세요.")
            Text("AI 잔여량 전환 간격")
            Choices(listOf(3,5,10,15).associate{it.toString() to "${it}초"},s.toString()){s=it.toInt()}
            if(old!=Endpoint()) TextButton({onClear()}){Text("연결 해제 (체험 모드)",color=coral)}
            Text("왼쪽 위 격자 아이콘을 누르면 편집 모드가 열립니다. 새 버튼은 ··· 메뉴에서 만들 수 있습니다. 날짜를 누르면 날씨 지역을 바꿀 수 있습니다.")
            TextButton({if(confirm) reset() else confirm=true}){Text(if(confirm)"초기화 확인" else "현재 프로필 배치 초기화",color=coral)}
        }
    },confirmButton={Button({save(s)}){Text("저장")}},
        dismissButton={TextButton(close){Text("취소")}})
}
