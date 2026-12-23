package dev.flow.deck

import androidx.compose.animation.core.Animatable
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.*
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Text
import androidx.compose.runtime.*
import androidx.compose.ui.*
import androidx.compose.ui.graphics.*
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.*

@Composable fun FlipClock(time:String){
    Row(verticalAlignment=Alignment.CenterVertically,horizontalArrangement=Arrangement.spacedBy(12.dp)){
        time.forEachIndexed{i,c->key(i){
            if(c==':')Text(":",fontSize=80.sp,color=Color.White)
            else{
                var digit by remember{mutableStateOf(c)}
                val angle=remember{Animatable(0f)}
                LaunchedEffect(c){
                    if(c!=digit){
                        angle.animateTo(-90f,tween(140))
                        digit=c;angle.snapTo(90f);angle.animateTo(0f,tween(180))
                    }
                }
                Box(Modifier.size(104.dp,142.dp).graphicsLayer{rotationX=angle.value;cameraDistance=18*density}
                    .background(Brush.verticalGradient(listOf(Color(0xff283956),Color(0xff172139))),RoundedCornerShape(18.dp)),contentAlignment=Alignment.Center){
                    Text(digit.toString(),fontSize=94.sp,fontWeight=FontWeight.Bold,color=Color(0xffeef4ff))
                    Box(Modifier.fillMaxWidth().height(2.dp).background(Color(0xdd080f20)))
                }
            }
        }}
    }
}
