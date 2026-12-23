package dev.flow.deck

import androidx.compose.animation.core.animateFloatAsState
import androidx.compose.animation.core.tween
import androidx.compose.foundation.*
import androidx.compose.foundation.gestures.detectTapGestures
import androidx.compose.foundation.interaction.*
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.rounded.*
import androidx.compose.material3.Icon
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.hapticfeedback.HapticFeedbackType
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalHapticFeedback
import androidx.compose.ui.semantics.*
import androidx.compose.ui.unit.dp
import kotlinx.coroutines.*

@OptIn(ExperimentalFoundationApi::class)
@Composable fun DeckButton(
    tile:Tile, link:Link, edit:Boolean, moving:Boolean, enabled:Boolean,
    modify:()->Unit, send:(String,String,(Boolean)->Unit)->Unit,
    twice:Boolean=false,longTap:Boolean=false
) {
    val source=remember { MutableInteractionSource() }
    val pressed by source.collectIsPressedAsState()
    var holding by remember { mutableStateOf(false) }
    val scale by animateFloatAsState(if(pressed || holding) .954f else 1f,tween(90),label="터치")
    val haptic=LocalHapticFeedback.current
    var result by remember { mutableStateOf<Boolean?>(null) }
    var pulse by remember { mutableIntStateOf(0) }
    var sequence by remember { mutableLongStateOf(0) }
    var acknowledged by remember { mutableLongStateOf(0) }
    LaunchedEffect(pulse){ if(result!=null){delay(if(result==true) 320 else 950);result=null} }
    fun trigger(kind:String,value:String){
        val request=++sequence
        send(kind,value){ok->
            if(request>acknowledged){
                acknowledged=request
                result=ok
                pulse++
            }
        }
    }
    fun tap(){
        haptic.performHapticFeedback(HapticFeedbackType.TextHandleMove)
        if(edit) modify() else trigger(tile.kind,tile.value)
    }
    val repeat=tile.repeatable && tile.repeatMs>0 && !edit
    val widget=tile.kind=="volume" || tile.kind=="media"
    val input=when {
        widget && !edit -> Modifier
        !enabled && !edit -> Modifier
        !edit && !repeat && (twice || longTap) -> Modifier.combinedClickable(
            interactionSource=source,indication=LocalIndication.current,
            onDoubleClick=if(twice) {{trigger("double",tile.value)}} else null,
            onLongClick=if(longTap) {{haptic.performHapticFeedback(HapticFeedbackType.LongPress);trigger("hold",tile.value)}} else null,
            onClick={tap()})
        !repeat -> Modifier.clickable(source,LocalIndication.current){tap()}
        else -> Modifier.semantics { onClick { tap();true } }
            .pointerInput(tile,link.online,enabled){
                detectTapGestures(onPress={
                    holding=true
                    try {
                        coroutineScope {
                            var repeated=false
                            val job=launch {
                                delay(450)
                                while(isActive){
                                    repeated=true
                                    trigger(tile.kind,tile.value)
                                    delay(tile.repeatMs.toLong())
                                }
                            }
                            val released=tryAwaitRelease()
                            job.cancel()
                            if(released && !repeated) tap()
                        }
                    } finally { holding=false }
                })
            }
    }
    val dark=LocalDark.current
    val tint=when {
        tile.kind=="mic" && link.muted -> if(dark) Color(0xff50283b) else Color(0xffffeff3)
        tile.kind=="focus" && link.focus -> if(dark) Color(0xff443475) else Color(0xffd5c8ff)
        else->accent(tile.tone)
    }
    Box(Modifier.fillMaxSize().graphicsLayer { scaleX=scale;scaleY=scale }.glass(moving,tint,true).then(input)){
        Controls(tile,link,edit,::trigger)
        if(edit || repeat) Icon(if(edit) Icons.Rounded.Edit else Icons.Rounded.Repeat,
            if(edit)"편집" else "자동 반복",Modifier.align(Alignment.TopEnd).padding(10.dp).size(16.dp),tint=blue)
        if(!edit && result!=null){
            val color=if(result==true) Color(0xff0cbd85) else Color(0xffff5366)
            Box(Modifier.matchParentSize().border(3.dp,color,RoundedCornerShape(LocalStyle.current.radius.dp)))
            Icon(if(result==true) Icons.Rounded.CheckCircle else Icons.Rounded.Error,null,Modifier.align(Alignment.BottomEnd).padding(9.dp).size(20.dp),tint=color)
        }
    }
}
