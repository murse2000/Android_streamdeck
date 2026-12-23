package dev.flow.deck

import android.graphics.Bitmap
import android.os.Handler
import android.os.Looper
import android.view.PixelCopy
import android.view.Window
import androidx.compose.runtime.*
import kotlinx.coroutines.*
import java.io.ByteArrayOutputStream
import java.util.Base64

// Only copy this activity's deck surface. Dialog windows and other apps are excluded.
@Composable fun DeckPreview(window:Window,link:Link){
    LaunchedEffect(window,link){
        val handler=Handler(Looper.getMainLooper())
        while(isActive){
            val view=window.decorView
            if(view.hasWindowFocus()&&view.width>0&&view.height>0){
                val image=Bitmap.createBitmap(900,(900*view.height/view.width).coerceIn(1,900),Bitmap.Config.ARGB_8888)
                val copy=CompletableDeferred<Int>()
                try{
                    PixelCopy.request(window,image,{copy.complete(it)},handler)
                    if(copy.await()==PixelCopy.SUCCESS && view.hasWindowFocus()){
                        val encoded=withContext(Dispatchers.Default){
                            val bytes=ByteArrayOutputStream()
                            image.compress(Bitmap.CompressFormat.JPEG,80,bytes)
                            Base64.getEncoder().encodeToString(bytes.toByteArray())
                        }
                        link.previewFrame(encoded)
                    }
                }catch(_:IllegalArgumentException){}finally{if(copy.isCompleted)image.recycle()}
            }
            delay(500)
        }
    }
}
